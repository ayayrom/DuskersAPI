using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed class TravelPlan : Cancellable
    {
        public DungeonInfo FromShip { get; }
        public StarSystemInfo FromSystem { get; }
        public DungeonInfo Destination { get; }
        public StarSystemInfo System { get; }
        public bool IsSystemJump => Destination == null;
        public bool IsGateLink { get; }
        public int Distance { get; }
        public int Days { get; set; }
        public int Fuel => IsGateLink || GlobalSettings.cheatMode ? 0 :
            IsSystemJump ? (int)Math.Ceiling(Days / 15.0) : Days;
        public int ElapsedDays => IsGateLink ? 0 : Days;
        public bool Reachable
        {
            get
            {
                var cargo = Cargo.Native;
                return cargo != null && Days > 0 && Days <= 3650 &&
                    Fuel <= (IsSystemJump ? cargo.JumpFuel : cargo.TotalPropulsionFuel);
            }
        }
        public int DaysSpent { get; internal set; }
        public int FuelSpent { get; internal set; }
        internal int StartDay, InitialFuel, OriginalDistance;
        internal int[] Participants;
        internal GalaxyMapManager Map;

        internal TravelPlan(LocalPlayer player, DungeonInfo ship, StarSystemInfo system)
        {
            FromShip = player.CurrentDockedDungeon;
            FromSystem = player.CurrentStarSystem;
            Destination = ship;
            System = system;
            IsGateLink = IsSystemJump && FromSystem.IsStargateVisited && system.IsStargateVisited;
            Days = Distance = IsSystemJump ?
                GalaxyMapManager.CalculateStarSystemDistanceInDays(FromSystem.Coordinates, system.Coordinates) :
                GalaxyMapManager.CalculateDungeonDistanceInDays(FromShip.Coordinates, ship.Coordinates);
        }
    }

    public sealed class FleetRepair : Cancellable
    {
        public int Days { get; set; }
        internal FleetRepair(int days) { Days = days; }
    }

    public static partial class Travel
    {
        private static readonly Type mapType = typeof(GalaxyMapManager);
        private static readonly MethodInfo visit = AccessTools.Method(mapType, "TravelToDungeon", new[] { typeof(bool) });
        private static readonly MethodInfo jump = AccessTools.Method(mapType, "TravelToStarSystem");
        private static readonly FieldInfo movingShip = AccessTools.Field(mapType, "isPlayerShipOnDungeonTransitioning");
        private static readonly FieldInfo movingSystem = AccessTools.Field(mapType, "isPlayerShipOnSystemTransitioning");
        private static readonly FieldInfo distance = AccessTools.Field(mapType, "_distanceInDaysToTarget");

        public static GameEvent<TravelPlan> Departing { get; } = new GameEvent<TravelPlan>("travel.departing");
        public static GameEvent<TravelPlan> Departed { get; } = new GameEvent<TravelPlan>("travel.departed");
        public static GameEvent<TravelPlan> Arrived { get; } = new GameEvent<TravelPlan>("travel.arrived");
        public static GameEvent<TravelPlan> Interrupted { get; } = new GameEvent<TravelPlan>("travel.interrupted");
        public static GameEvent<FleetRepair> Repairing { get; } = new GameEvent<FleetRepair>("travel.repairing");
        public static TravelPlan InTransit { get; private set; }
        public static bool IsMoving
        {
            get
            {
                var map = GalaxyMapManager.Instance;
                return map != null && ((bool)movingShip.GetValue(map) || (bool)movingSystem.GetValue(map));
            }
        }

        public static TravelPlan[] Routes(bool systems, bool reachableOnly = false)
        {
            var routes = new List<TravelPlan>();
            var player = Cargo.Player;
            if (GalaxyMapManager.Instance == null || player?.CurrentStarSystem == null) return routes.ToArray();
            if (systems)
            {
                foreach (var system in GlobalSettings.GameState.StarSystems)
                    if (system != null && system != player.CurrentStarSystem) routes.Add(new TravelPlan(player, null, system));
            }
            else if (player.CurrentDockedDungeon != null && player.CurrentStarSystem.Dungeons != null)
            {
                foreach (var ship in player.CurrentStarSystem.Dungeons)
                    if (ship != null && ship != player.CurrentDockedDungeon)
                        routes.Add(new TravelPlan(player, ship, player.CurrentStarSystem));
            }
            if (reachableOnly) routes.RemoveAll(r => !r.Reachable || r.IsSystemJump && r.System.galaxyNode == null);
            return routes.ToArray();
        }

        public static ActionResult Visit(DungeonInfo ship) => Begin(ship, null);
        public static ActionResult Jump(StarSystemInfo system) => Begin(null, system);

        private static ActionResult Begin(DungeonInfo ship, StarSystemInfo system) => GameActions.Run("travel.begin",
            (object)ship ?? system, () =>
            {
                var map = GalaxyMapManager.Instance;
                if (ship == null && system == null) return ActionResult.Reject("Select a destination.");
                if (map == null || IsMoving || InTransit != null || processing || destination != null || GalaxyMapManager.PreparingToBoard ||
                    map.isViewOnlyStarSystemView || map.CurrentMapState != (ship != null ? GalaxyMapState.Dungeons : GalaxyMapState.StarSystems))
                    return World.Blocked("Open the corresponding active map while stationary.");
                var route = Array.Find(Routes(ship == null), r => ship != null ? r.Destination == ship : r.System == system);
                if (route == null) return World.Stale();
                if (ship != null && map.SelectedStarSystem != route.FromSystem) return World.Blocked("Open the current system.");
                if (system != null && system.galaxyNode == null) return World.Blocked("System has no map node.");
                var selection = Maps.SelectTarget(map, ship, system);
                if (!selection.Succeeded) return selection;
                destination = (object)ship ?? system;
                lastResult = null;
                try
                {
                    var result = ship != null ?
                        NativeActions.Invoke(NavigationAction.TravelToShip, () => visit.Invoke(map, new object[] { false })) :
                        NativeActions.Invoke(NavigationAction.TravelToSystem, () => jump.Invoke(map, null));
                    if (!result.Succeeded) return result;
                    return lastResult ?? World.Blocked("The native travel action did not run.");
                }
                finally { destination = null; }
            });

        /// <summary>Open the native gate flow. The game asks the player to choose and confirm a destination.</summary>
        public static ActionResult RequestGate() => GameActions.Run("travel.gate", null, () =>
        {
            var map = GalaxyMapManager.Instance;
            var ship = Cargo.Player?.CurrentDockedDungeon;
            if (map == null || ship == null || ship.DungeonType != DungeonTypeEnum.Stargate ||
                map.CurrentMapState != GalaxyMapState.Dungeons || IsMoving || map.isViewOnlyStarSystemView ||
                map.SelectedStarSystem != ship.Parent || GalaxyMapManager.PreparingToBoard ||
                processing || destination != null || InTransit != null)
                return World.Blocked("Dock at a stargate on the active system map.");
            var selected = Maps.SelectTarget(map, ship, null);
            if (!selected.Succeeded) return selected;
            var from = Maps.Galaxy;
            var to = Maps.GateDestination(ship.Parent);
            if (GlobalSettings.gameMode != GameModeEnum.Normal || from == null || to == null)
                return World.Blocked("This stargate has no destination.");
            bool wasFrom = from.IsVisitedConditional, wasTo = to.IsVisitedConditional;
            destination = ship;
            try
            {
                var result = NativeActions.Invoke(NavigationAction.BoardOrTravel,
                    () => AccessTools.Method(mapType, "BoardOrTravelButtonPressed").Invoke(map, null));
                if (!result.Succeeded) return result;
                return Maps.Universe?.IsInTravelMode == true && Maps.View == GalaxyMapState.Universe ?
                    ActionResult.Success : World.Blocked("Gate travel did not open.");
            }
            finally
            {
                destination = null;
                if (map == GalaxyMapManager.Instance && Maps.Universe?.IsInTravelMode == false)
                {
                    // The game marks both ends before asking to switch views.
                    from.IsVisitedConditional = wasFrom;
                    to.IsVisitedConditional = wasTo;
                    if (Maps.View == GalaxyMapState.Universe) Maps.SwitchTo(GalaxyMapState.Dungeons);
                }
            }
        });

        public static ActionResult Recharge() => GameActions.Run("travel.recharge", null, () =>
        {
            if (GalaxyMapManager.Instance == null || !Cargo.Available) return World.Blocked("Load the campaign map.");
            Cargo.Native.RechargePropulsionFuel();
            return ActionResult.Success;
        });

        public static ActionResult Repair(int days) => GameActions.Run("travel.repair", null, () =>
        {
            if (repairing) return World.Blocked("Repairs are already in progress.");
            var map = GalaxyMapManager.Instance;
            if (map == null || Cargo.Player == null) return World.Blocked("Load the campaign map.");
            if (days < 1 || days > 3650) return ActionResult.Reject("Supply 1 to 3650 days.");
            lastRepair = null;
            AccessTools.Method(mapType, "RepairDronesWithThePassageOfTime").Invoke(map, new object[] { days });
            return lastRepair ?? World.Blocked("Repair hook unavailable.");
        });
    }
}
