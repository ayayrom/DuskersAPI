using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public static partial class Maps
    {
        private static readonly Type[] states = { typeof(GalaxyMapState), typeof(bool) };
        private static readonly MethodInfo setMap = AccessTools.Method(typeof(GalaxyMapManager), "SetMapState", states);
        private static readonly MethodInfo show = AccessTools.Method(typeof(GalaxyMapManager), "ShowStarSystemView");
        private static GalaxyMapManager Map => GameThread.IsCurrent && Cargo.Available && !World.IsLoaded
            ? GalaxyMapManager.Instance : null;
        public static GalaxyMapState View => Map == null ? GalaxyMapState.None : Map.CurrentMapState;
        public static UniverseMapManager Universe => Map == null ? null : GalaxyProcessor.universeMapManager;
        public static UniverseNode Galaxy => Universe?.CurrentUniverseNode;
        public static UniverseNode[] Galaxies => Universe?.GetPlacedNodes()?.ToArray() ?? new UniverseNode[0];
        public static StarSystemInfo[] Systems => Map == null ? new StarSystemInfo[0] : GlobalSettings.GameState.StarSystems.ToArray();
        public static StarSystemInfo CurrentSystem => Cargo.Player?.CurrentStarSystem;
        public static StarSystemInfo SelectedSystem => Map == null ? null : Map.SelectedStarSystem;
        public static DungeonInfo SelectedShip => Map == null ? null : Map.SelectedDungeon;
        public static DungeonInfo[] Locations => CurrentSystem?.Dungeons?.ToArray() ?? new DungeonInfo[0];
        public static string Note => Map == null ? null : GalaxySaveFile.Get("NOTE", "");
        public static int[] VisitHistory => Map == null ? new int[0] :
            GalaxySaveFile.GetListStarSystemPath()?.ToArray() ?? new int[0];

        public static GameEvent<GalaxyLayout> Building { get; } = new GameEvent<GalaxyLayout>("map.build");
        public static GameEvent<Change<GalaxyMapState>> ViewChanged { get; } =
            new GameEvent<Change<GalaxyMapState>>("map.view");
        public static GameEvent<MapCanvas> Drawing { get; } = new GameEvent<MapCanvas>("map.draw");

        public static UniverseNode[] Constellation(UniverseNode galaxy) => galaxy?.constellation == null
            ? new UniverseNode[0] : Array.FindAll(Galaxies, node => node.constellation == galaxy.constellation);

        public static UniverseNode.ConnectionEdge[] Links(UniverseNode galaxy)
        {
            var edges = new List<UniverseNode.ConnectionEdge>();
            if (galaxy != null && Array.IndexOf(Galaxies, galaxy) >= 0)
                foreach (var other in galaxy.GetAllConnectionNodes())
                {
                    var edge = galaxy.GetEdgeToOtherNode(other);
                    if (edge != null && !edges.Contains(edge)) edges.Add(edge);
                }
            return edges.ToArray();
        }

        public static UniverseNode GateDestination(StarSystemInfo system) =>
            system != null && system.HasStargate && Contains(system) && Galaxy != null
                ? system.StargateConnection?.GetOtherNode(Galaxy) : null;

        public static int? SystemSeed(StarSystemInfo system)
        {
            if (!Contains(system)) return null;
            int seed = GalaxySaveFile.GetSystemSeed(system.GroupKey, -1);
            return seed == -1 ? (int?)null : seed;
        }

        internal static bool Contains(StarSystemInfo system) => Map != null && system != null &&
            GlobalSettings.GameState.StarSystems.Contains(system);
        internal static bool Contains(DungeonInfo ship) => ship != null && Contains(ship.Parent) &&
            ship.Parent.Dungeons != null && ship.Parent.Dungeons.Contains(ship);

        public static ActionResult SetNote(string text) => GameActions.Run("map.note", text, () =>
        {
            if (Map == null) return World.Blocked("Open the map.");
            if (text == null || text.Length > 4096) return ActionResult.Reject("Supply up to 4096 characters.");
            GalaxySaveFile.Save("NOTE", text);
            return ActionResult.Success;
        });

        public static ActionResult SwitchTo(GalaxyMapState view) => GameActions.Run("map.view", view, () =>
        {
            if (Map == null || Universe == null || Travel.Resolving || Travel.IsMoving || Universe.IsInTravelMode)
                return World.Blocked("Wait for travel to finish.");
            if (view != GalaxyMapState.Universe && view != GalaxyMapState.StarSystems && view != GalaxyMapState.Dungeons)
                return ActionResult.Reject("Select a map level.");
            if (View != view)
            {
                var result = NativeActions.Invoke(NavigationAction.SetMapState, () => setMap.Invoke(Map, new object[] { view, true }));
                if (!result.Succeeded) return result;
            }
            return View == view ? ActionResult.Success : World.Blocked("View unavailable.");
        });

        public static ActionResult Select(StarSystemInfo system) => GameActions.Run("map.select-system", system, () =>
        {
            if (!Contains(system) || system.galaxyNode == null) return World.Stale();
            if (View != GalaxyMapState.StarSystems || Travel.IsMoving) return World.Blocked("Open the galaxy map.");
            return SelectTarget(Map, null, system);
        });

        public static ActionResult Select(DungeonInfo ship) => GameActions.Run("map.select-ship", ship, () =>
        {
            if (!Contains(ship)) return World.Stale();
            if (View != GalaxyMapState.Dungeons || Travel.IsMoving || ship.Parent != SelectedShip?.Parent)
                return World.Blocked("Open this system first.");
            return SelectTarget(Map, ship, null);
        });

        internal static ActionResult SelectTarget(GalaxyMapManager map, DungeonInfo ship, StarSystemInfo system)
        {
            if (Travel.Resolving) return World.Blocked("Travel is already in progress.");
            var view = map.CurrentMapState;
            var result = ship != null ?
                NativeActions.Invoke(NavigationAction.SelectShip, () => map.SetSelectedDungeon(ship, true)) :
                NativeActions.Invoke(NavigationAction.SelectSystem, () => map.SetSelectedStarSystem(system, true));
            if (!result.Succeeded) return result;
            if (map != Map || view != map.CurrentMapState || Travel.IsMoving ||
                (ship != null ? map.SelectedDungeon != ship : map.SelectedStarSystem != system))
                return World.Blocked("Selection rejected.");
            return ActionResult.Success;
        }

        public static ActionResult Preview(StarSystemInfo system) => GameActions.Run("map.preview", system, () =>
        {
            if (!Contains(system) || system.galaxyNode == null) return World.Stale();
            if (View != GalaxyMapState.StarSystems || Travel.IsMoving) return World.Blocked("Open the galaxy map.");
            var map = Map;
            var selected = SelectTarget(map, null, system);
            if (!selected.Succeeded) return selected;
            var player = Cargo.Player;
            var docked = player.CurrentDockedDungeon;
            try
            {
                var result = NativeActions.Invoke(NavigationAction.ShowSystem,
                    () => show.Invoke(map, new object[] { system, system != CurrentSystem, true }));
                if (!result.Succeeded) return result;
            }
            finally
            {
                // The preview calls SetPlayerShipDungeon even for a remote system.
                if (map != null) map.StopTransitioning();
                player.CurrentDockedDungeon = docked;
            }
            return SelectedShip?.Parent == system ? ActionResult.Success : World.Blocked("Preview unavailable.");
        });
    }

    [HarmonyPatch(typeof(GalaxyMapManager), "set_CurrentMapState")]
    internal static class MapViewPatch
    {
        private static void Prefix(GalaxyMapManager __instance, out GalaxyMapState __state) =>
            __state = __instance.CurrentMapState;
        private static void Postfix(GalaxyMapManager __instance, GalaxyMapState __state)
        {
            if (Maps.ViewChanged.Count > 0 && __state != __instance.CurrentMapState)
                Maps.ViewChanged.Raise(new Change<GalaxyMapState>(__state, __instance.CurrentMapState));
        }
    }
}
