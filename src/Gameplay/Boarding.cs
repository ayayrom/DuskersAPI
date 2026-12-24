using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed class BoardingCheck : Cancellable
    {
        private readonly List<string> warnings = new List<string>();
        public ShipReport Target { get; }
        public IDrone[] Roster { get; } = Boarding.Roster;
        public string[] Warnings => warnings.ToArray();
        public bool Acknowledged { get; }

        internal BoardingCheck(ShipReport target, bool acknowledged)
        { Target = target; Acknowledged = acknowledged; }

        public void Warn(string message)
        {
            if (!string.IsNullOrEmpty(message) && !warnings.Contains(message)) warnings.Add(message);
        }
    }

    public static class Boarding
    {
        public static GameEvent<BoardingCheck> Checking { get; } = new GameEvent<BoardingCheck>("boarding.check");
        public static GameEvent<Deployment> Deploying { get; } = new GameEvent<Deployment>("boarding.deploy");
        public static bool Preparing => GalaxyMapManager.Instance != null && GalaxyMapManager.PreparingToBoard;
        public static DungeonInfo Target => Maps.View == GalaxyMapState.Dungeons && !Travel.IsMoving &&
            !GalaxyMapManager.Instance.isViewOnlyStarSystemView && Maps.SelectedShip == Cargo.Player?.CurrentDockedDungeon &&
            Derelicts.Target(Maps.SelectedShip) ? Maps.SelectedShip : null;

        public static IDrone[] Roster
        {
            get
            {
                var selected = Array.FindAll(Fleet.Members, drone => drone != null && drone.DroneNumber >= 1 && drone.DroneNumber <= 4);
                Array.Sort(selected, (a, b) => a.DroneNumber.CompareTo(b.DroneNumber));
                return selected;
            }
        }

        /// <summary>Slots 1 to 4 board. Slots 5 to 7 stay on the ship. Occupied slots swap.</summary>
        public static ActionResult Assign(IDrone member, int slot) => GameActions.Run("boarding.assign", member, () =>
        {
            if (GalaxyMapManager.Instance == null || World.IsLoaded || member == null ||
                Cargo.Player?.Drones.Contains(member) != true) return World.Stale();
            if (slot < 1 || slot > 7) return ActionResult.Reject("Choose a slot from 1 to 7.");
            if (member.DroneNumber == slot) return ActionResult.Success;
            var prior = Cargo.Player.Drones.Find(d => d.DroneNumber == slot);
            int oldSlot = member.DroneNumber;
            UniverseSaveFile.BeginBatch();
            try
            {
                member.DroneNumber = slot;
                if (prior != null) prior.DroneNumber = oldSlot;
            }
            finally { UniverseSaveFile.EndBatch(); }
            if (Preparing) GalaxyMapManager.Instance.BoardingConfigUiObject?.GetComponent<BoardingConfigUi>()?.SetLatestData(true);
            return ActionResult.Success;
        });

        private static ActionResult Validate(ShipReport target)
        {
            if (target == null || target.Ship != Target) return World.Blocked("Select the ship you are docked with.");
            if (target.Ship.HaveVisited) return World.Blocked("This ship has already been boarded.");
            if (target.Quarantined && !ShipSystems.CanBypass(target.Ship)) return World.Blocked("Install a quarantine bypass.");
            return target.HasEquipment ? ActionResult.Success : World.Blocked("A transporter and compatible ship are required.");
        }

        public static ActionResult Open() => GameActions.Run("boarding.open", Target, () =>
        {
            var result = Validate(Derelicts.Inspect(Target));
            if (!result.Succeeded || Preparing) return result;
            AccessTools.Method(typeof(GalaxyMapManager), "BoardOrTravelButtonPressed").Invoke(GalaxyMapManager.Instance, null);
            return Preparing ? ActionResult.Success : World.Blocked("Boarding configuration did not open.");
        });

        private static bool approved, checking;
        private static ActionResult rejected;

        internal static void Rejected(string reason)
        {
            if (approved) rejected = ActionResult.Reject(reason, ActionStatus.Cancelled);
        }

        private static ActionResult Check(bool acknowledge, out bool warning)
        {
            warning = false;
            if (checking) return World.Blocked("Already checking boarding.");
            if (!Preparing) return World.Blocked("Open the boarding configuration first.");
            var report = Derelicts.Inspect(Target);
            var result = Validate(report);
            if (!result.Succeeded) return result;
            var request = new BoardingCheck(report, acknowledge);
            checking = true;
            try { Checking.Raise(request); }
            finally { checking = false; }
            if (request.IsCancelled) return ActionResult.Reject(request.Reason, ActionStatus.Cancelled);
            if (Target != report.Ship || !Preparing) return World.Stale();
            if (!Array.Exists(Roster, drone => !drone.IsDead && drone.CurrentHitPoints > 0))
                return World.Blocked("Choose at least one working drone for slots 1 to 4.");
            warning = !acknowledge && request.Warnings.Length != 0;
            if (warning)
                return ActionResult.Reject(string.Join("\n", request.Warnings), ActionStatus.Cancelled);
            return Validate(Derelicts.Inspect(Target));
        }

        public static ActionResult Ready(bool acknowledgeWarnings = false) => GameActions.Run("boarding.ready", Target, () =>
        {
            var result = Check(acknowledgeWarnings, out _);
            if (!result.Succeeded) return result;
            rejected = null;
            approved = true;
            try { AccessTools.Method(typeof(GalaxyMapManager), "ReadyButtonPressed").Invoke(GalaxyMapManager.Instance, null); }
            finally { approved = false; }
            return rejected ?? ActionResult.Success;
        });

        internal static bool Allow()
        {
            if (checking) return false;
            if (!approved && Checking.Count > 0 && Preparing && !GlobalSettings.IsTutorial)
            {
                var result = Check(false, out bool warning);
                if (!result.Succeeded)
                {
                    var target = Target;
                    DialogUI.Instance.ShowDialog("Boarding check", result.Reason, warning ? ModalWindowType.YesNo : ModalWindowType.OK, (answer, input) =>
                    {
                        DialogUI.Instance.CloseDialog();
                        if (warning && answer == ModalWindowResult.Yes && target != null && target == Target) Ready(true);
                    });
                    return false;
                }
            }
            // The game dereferences this list even for systems with no visual nodes.
            if (GalaxyMapManager.Instance != null && GlobalSettings.GameState?.StarSystems != null &&
                Array.Exists(Roster, drone => !drone.IsDead && drone.CurrentHitPoints > 0))
                foreach (var system in GlobalSettings.GameState.StarSystems)
                    if (system?.galaxyNode != null && system.galaxyNode.DungeonNodes == null)
                        system.galaxyNode.DungeonNodes = new List<DungeonNode>();
            return true;
        }
    }
}
