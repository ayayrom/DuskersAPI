using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    public enum NavigationAction
    {
        BoardOrTravel, ExecuteBoardOrTravel, Ready, Launch, Board, ConfirmBoard,
        TravelToShip, TravelToSystem, Jump, ConfirmJump, ExternalJump, Cancel,
        PreviousPreset, NextPreset, Reset, FullReset, JumpToGalaxy, BeginTravel,
        JumpToNode, ViewGalaxy, StartMission, LeaveMission, BeginExit,
        SelectShip, SelectSystem, SetMapState, ShowSystem, DroneUpgrades, ShipUpgrades,
        Modifications, SelectViewNode, SelectTravelNode, MoveToNode
    }

    /// <summary>Native menu, command or API navigation. One input can cross several cancellable boundaries.
    /// Ready precedes boarding checks. Launch runs after approval and before scenario selection.</summary>
    public sealed class NavigationRequest : Cancellable
    {
        public NavigationAction Action { get; }
        public bool IsSelection => Action >= NavigationAction.SelectShip;
        public object Source { get; }
        public object[] Arguments { get; }
        internal Action Deferred { get; private set; }

        /// <summary>Accept an approved launch but hold the native transition for a synchronization barrier.
        /// The callback runs only if every listener agrees. Call Boarding.Ready again when the crew is ready.</summary>
        public void DeferLaunch(Action accepted)
        {
            if (Action != NavigationAction.Launch || Deferred != null)
                throw new InvalidOperationException("Only one controller can defer an approved launch.");
            Deferred = accepted ?? throw new ArgumentNullException(nameof(accepted));
        }

        internal NavigationRequest(NavigationAction action, object source, object[] arguments)
        {
            Action = action;
            Source = source;
            Arguments = (object[])arguments.Clone();
        }
    }

    public enum FleetOperation
    {
        Visibility, Swap, Rename, Equip, Unequip, InstallShipUpgrade, RemoveShipUpgrade, ExecuteQueue
    }

    /// <summary>Native fleet edit before it mutates the campaign. Drone slots are one-based. Zero means no slot.</summary>
    public sealed class FleetEditRequest : Cancellable
    {
        public FleetOperation Operation { get; }
        public int Slot { get; internal set; }
        public int OtherSlot { get; internal set; }
        public object Item { get; internal set; }
        public bool Visible { get; internal set; }
        public string Name { get; internal set; }
        public bool Confirmed { get; internal set; }
        public UIModItem[] Queue { get; internal set; }
        public bool Accepted { get; private set; }
        internal FleetEditRequest(FleetOperation operation) { Operation = operation; }

        /// <summary>Replace execution of the native modification queue and supply its return value.</summary>
        public void HandleQueue(bool success)
        {
            if (Operation != FleetOperation.ExecuteQueue) throw new InvalidOperationException("No queue to handle.");
            if (IsCancelled) return;
            Accepted = success;
            Cancel("Handled by plugin.");
        }
    }

    public static class NativeActions
    {
        public static GameEvent<NavigationRequest> Navigating { get; } =
            new GameEvent<NavigationRequest>("native.navigation");
        public static GameEvent<FleetEditRequest> EditingFleet { get; } =
            new GameEvent<FleetEditRequest>("native.fleet");

        // Native map calls return void. Reading back the selection alone misses a
        // veto when the requested destination was already highlighted.
        private static NavigationAction? watching;
        private static ActionResult rejection;

        internal static ActionResult Invoke(NavigationAction action, Action invoke)
        {
            var previous = watching;
            var priorResult = rejection;
            watching = action;
            rejection = null;
            try
            {
                invoke();
                return rejection ?? ActionResult.Success;
            }
            finally
            {
                watching = previous;
                rejection = priorResult;
            }
        }

        internal static bool Allow(NavigationAction action, object source, object[] arguments)
        {
            if ((action == NavigationAction.SelectShip || action == NavigationAction.SelectSystem) &&
                !Travel.CanSelect(arguments != null && arguments.Length != 0 ? arguments[0] : null))
            {
                if (watching == action) rejection = World.Blocked("Travel is already in progress.");
                return false;
            }
            // ExecuteBoardOrTravel continues into BeginTravelMode even if a
            // listener vetoed the preceding SetMapState call.
            bool gateStep = watching == NavigationAction.BoardOrTravel &&
                (action == NavigationAction.ExecuteBoardOrTravel || action == NavigationAction.SetMapState ||
                 action == NavigationAction.BeginTravel);
            if (gateStep && rejection != null) return false;
            if (Navigating.Count == 0) return true;
            var request = new NavigationRequest(action, source, arguments ?? new object[0]);
            if (Navigating.RaiseGuarded(request) && !request.IsCancelled)
            {
                if (request.Deferred == null) return true;
                request.Deferred();
                return false;
            }
            if (action == NavigationAction.Ready || action == NavigationAction.Launch)
                Boarding.Rejected(request.Reason);
            if (watching == action || gateStep) rejection = ActionResult.Reject(request.Reason, ActionStatus.Cancelled);
            return false;
        }

        internal static bool Allow(FleetEditRequest request) =>
            EditingFleet.RaiseGuarded(request) && !request.IsCancelled;
    }

    [HarmonyPatch]
    internal static class NativeNavigationPatch
    {
        private static readonly Dictionary<MethodBase, NavigationAction> calls = new Dictionary<MethodBase, NavigationAction>();

        private static void Add(Type type, string name, NavigationAction action)
        {
            bool found = false;
            foreach (var method in AccessTools.GetDeclaredMethods(type))
                if (method.Name == name)
                {
                    found = true;
                    calls[method] = action;
                }
            if (!found) throw new MissingMethodException(type.Name, name);
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var map = typeof(GalaxyMapManager);
            var universe = typeof(UniverseMapManager);
            Add(map, "BoardOrTravelButtonPressed", NavigationAction.BoardOrTravel);
            Add(map, "ExecuteBoardOrTravel", NavigationAction.ExecuteBoardOrTravel);
            Add(map, "ReadyButtonPressed", NavigationAction.Ready);
            Add(map, "BoardCurrentDungeon", NavigationAction.Board);
            Add(typeof(BoardingConfigUi), "BoardShip", NavigationAction.ConfirmBoard);
            Add(map, "TravelToDungeon", NavigationAction.TravelToShip);
            Add(map, "TravelToStarSystem", NavigationAction.TravelToSystem);
            Add(map, "JumpButtonPressed", NavigationAction.Jump);
            Add(map, "StarGateJumpResult", NavigationAction.ConfirmJump);
            Add(map, "ExternalConfirmJump", NavigationAction.ExternalJump);
            Add(map, "CancelButtonPressed", NavigationAction.Cancel);
            Add(map, "ChoosePrevPreset", NavigationAction.PreviousPreset);
            Add(map, "ChooseNextPreset", NavigationAction.NextPreset);
            Add(map, "PauseMenuReset", NavigationAction.Reset);
            Add(map, "PauseMenuFullReset", NavigationAction.FullReset);
            Add(universe, "BeginJumpToGalaxy", NavigationAction.JumpToGalaxy);
            Add(universe, "BeginTravelMode", NavigationAction.BeginTravel);
            Add(universe, "JumpToHighlightedNode", NavigationAction.JumpToNode);
            Add(universe, "AttemptViewGalaxy", NavigationAction.ViewGalaxy);
            Add(typeof(DungeonManager), "StartMission", NavigationAction.StartMission);
            Add(typeof(DungeonManager), "ProcessCommandToLeaveDungeon", NavigationAction.LeaveMission);
            Add(typeof(DungeonManager), "BeginExit", NavigationAction.BeginExit);
            Add(map, "SetSelectedDungeon", NavigationAction.SelectShip);
            Add(map, "SetSelectedStarSystem", NavigationAction.SelectSystem);
            Add(map, "SetMapState", NavigationAction.SetMapState);
            Add(map, "ShowStarSystemView", NavigationAction.ShowSystem);
            Add(map, "UpgradesButtonPressed", NavigationAction.DroneUpgrades);
            Add(map, "ShipUpgradesButtonPressed", NavigationAction.ShipUpgrades);
            Add(map, "ModificationsButtonPressed", NavigationAction.Modifications);
            Add(universe, "set_selectedViewNode", NavigationAction.SelectViewNode);
            Add(universe, "set_selectedTravelNode", NavigationAction.SelectTravelNode);
            Add(universe, "MoveToNodeTravelMode", NavigationAction.MoveToNode);
            return calls.Keys;
        }

        [HarmonyPriority(Priority.First)]
        private static bool Prefix(MethodBase __originalMethod, object __instance, object[] __args, bool __runOriginal) =>
            __runOriginal && NativeActions.Allow(calls[__originalMethod], __instance, __args);
    }
}
