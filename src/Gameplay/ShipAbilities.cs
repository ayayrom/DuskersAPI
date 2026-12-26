using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    internal static class TransportState
    {
        internal static readonly FieldInfo Delayed = StateFields.Field(typeof(TransporterShipUpgrade), "isProcessingDelayedJump");
        internal static readonly FieldInfo Destination = StateFields.Field(typeof(TransporterShipUpgrade), "delayedTransportDestinationRoom");
        internal static readonly FieldInfo Passengers = StateFields.Field(typeof(TransporterShipUpgrade), "delayedTransportDroneList");

        internal static Room Pending(TransporterShipUpgrade unit, Drone drone) =>
            unit != null && (bool)Delayed.GetValue(unit) && ((List<Drone>)Passengers.GetValue(unit)).Contains(drone)
                ? (Room)Destination.GetValue(unit) : null;
    }

    public sealed partial class DroneHandle
    {
        /// <summary>Destination of the scheduled second leg between two receivers, otherwise null.</summary>
        public RoomHandle PendingTransport => World.Wrap(TransportState.Pending(
            ShipSystems.Get(ShipUpgradeType.Transporter) as TransporterShipUpgrade, Native));
    }

    public static partial class ShipSystems
    {
        private static readonly FieldInfo ready = AccessTools.Field(typeof(TransporterShipUpgrade), "canJump");

        public static bool TransportReady
        {
            get
            {
                var unit = Get(ShipUpgradeType.Transporter) as TransporterShipUpgrade;
                return World.IsLoaded && unit != null && !unit.IsBroken && (bool)ready.GetValue(unit) &&
                    !(bool)TransportState.Delayed.GetValue(unit);
            }
        }
        public static RoomHandle[] Destinations
        {
            get
            {
                var rooms = new List<RoomHandle>();
                if (World.IsLoaded && Working(ShipUpgradeType.Transporter))
                {
                    rooms.Add(World.BoardingRoom);
                    foreach (var receiver in Devices.Receivers)
                        if (receiver.Responding && !receiver.Room.IsBoardingVessel) rooms.Add(receiver.Room);
                }
                return rooms.ToArray();
            }
        }

        private static ActionResult Use(ShipUpgradeType type, string action, object target, Func<BaseShipUpgrade, ActionResult> execute) =>
            GameActions.Run(action, target, () =>
            {
                if (!World.IsLoaded || DungeonManager.Instance.IsExiting || !GlobalSettings.MissionStarted)
                    return World.Blocked("Start a mission.");
                var unit = Get(type);
                if (unit == null || unit.IsBroken) return World.Blocked("A working " + type + " upgrade is required.");
                if (unit is IStorageUpgrade store && store.Quantity <= 0) return World.Blocked("No charges left.");
                return execute(unit);
            });

        private static void Execute(BaseShipUpgrade upgrade, string target) =>
            Execute(upgrade, new List<string> { target }, new List<int>());

        private static void Execute(BaseShipUpgrade upgrade, List<string> arguments, List<int> drones)
        {
            // 1.205 exposes an upgrade named Soder but its handler matches "solder".
            string name = upgrade is SoderPermUpgrade ? "solder" : upgrade.CommandValue;
            var command = new ExecutedCommand(new CommandDefinition(name, ""), arguments, drones,
                name + " " + string.Join(" ", arguments.ToArray()));
            upgrade.ExecuteCommand(command, false);
        }

        public static ActionResult RemotePower(RoomHandle target, bool on) =>
            Use(ShipUpgradeType.RemotePower, "ship.remote-power", target, unit =>
            {
                var issue = World.CheckRoomLabel(target);
                if (issue != null) return issue;
                var inlet = target.Inlet;
                if (inlet == null || !target.IsOnSchematic || inlet.Native.IsDead || inlet.Native.IsStunned)
                    return World.Blocked("Select a visible working inlet.");
                if (target.Native.GetRoomItem(typeof(DungeonPowerInlet), false) == null)
                    return World.Blocked("Scan or explore the room to locate its inlet.");
                if (inlet.IsPowered == on) return ActionResult.Success;
                Execute(unit, target.Native.Label.ToString());
                return inlet.IsPowered == on ? ActionResult.Success : World.Blocked("Remote power did not switch.");
            });

        public static ActionResult Transport(DroneHandle drone, RoomHandle destination) =>
            TransportGroup(destination, drone);

        /// <summary>Issue one native transport order for fleet drones or towable salvage.
        /// Travel between receivers completes via the boarding vessel.
        /// If a landing fails, drones already moved by the game remain at their new locations.</summary>
        public static ActionResult TransportGroup(RoomHandle destination, params DroneHandle[] drones) =>
            Use(ShipUpgradeType.Transporter, "ship.transport", destination, unit =>
            {
                var issue = World.CheckRoomLabel(destination);
                if (issue != null) return issue;
                if (drones == null || drones.Length == 0 || drones.Length > 4)
                    return ActionResult.Reject("Select between one and four drones.");
                if (!TransportReady) return World.Blocked("Transporter is not ready.");
                var rooms = Destinations;
                if (!Array.Exists(rooms, r => r.InstanceId == destination.InstanceId))
                    return World.Blocked("The destination needs a responding receiver or the boarding vessel.");
                var numbers = new List<int>();
                foreach (var drone in drones)
                {
                    if (drone == null || !drone.IsCurrent) return World.Stale();
                    if (numbers.Contains(drone.Number)) return ActionResult.Reject("Select each drone once.");
                    var start = drone.Room;
                    var actor = drone.Native;
                    // The game resolves numbers 1-4 in the fleet and higher
                    // numbers in salvage. A downed passenger must be towable.
                    bool salvage = drone.IsSalvage;
                    if (actor.brain == null || actor.DroneNumber < 1 || (actor.DroneNumber > 4) != salvage ||
                        (salvage || actor.IsDead) && !actor.CanBeTowed ||
                        actor.IsBeingTowed || actor.IsInSpace || actor.isBeingPulledOut || actor.isPumpingFuel ||
                        start == null || start.InstanceId == destination.InstanceId ||
                        !Array.Exists(rooms, r => r.InstanceId == start.InstanceId))
                        return World.Blocked("Choose a free drone at another responding receiver or the boarding vessel.");
                    numbers.Add(drone.Number);
                }
                string label = destination.IsBoardingVessel ? "home" : destination.Native.Label;
                if (!destination.IsBoardingVessel && (string.Equals(label, "r1", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(label, "home", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(label, "all", StringComparison.OrdinalIgnoreCase)))
                    return World.Blocked("The transporter reserves this label.");
                Execute(unit, new List<string> { label }, numbers);
                foreach (var drone in drones)
                    if (drone.Native.CurrentRoom != destination.Native &&
                        (drone.Native.CurrentRoom != DungeonManager.Instance.BoardingVessel ||
                         TransportState.Pending((TransporterShipUpgrade)unit, drone.Native) != destination.Native))
                        return World.Blocked("One or more drones could not be transported.");
                return ActionResult.Success;
            });

        /// <summary>Use the installed decontaminator and consume one charge when the native command accepts the room.</summary>
        public static ActionResult Decontaminate(RoomHandle target) =>
            Use(ShipUpgradeType.PermDecontaminate, "ship.decontaminate", target, unit =>
            {
                var issue = World.CheckRoomLabel(target);
                if (issue != null) return issue;
                if (!target.IsContaminated || (target.HazardsNow & RoomHazard.Decontaminating) != 0)
                    return World.Blocked("Choose an irradiated room awaiting treatment.");
                var store = (IStorageUpgrade)unit;
                int before = store.Quantity;
                Execute(unit, target.Native.Label);
                return store.Quantity == before - 1 ? ActionResult.Success : World.Blocked("Decontamination did not start.");
            });

        /// <summary>A successful shot consumes ammunition and can destroy a room and its occupants.</summary>
        public static ActionResult Cannon(RoomHandle target) => Fire(ShipUpgradeType.PermCannon, "ship.cannon", target);
        public static ActionResult Overload(RoomHandle target) => Fire(ShipUpgradeType.PermOverload, "ship.overload", target);

        private static ActionResult Fire(ShipUpgradeType type, string action, RoomHandle target) =>
            Use(type, action, target, unit =>
            {
                var issue = World.CheckRoomLabel(target);
                if (issue != null) return issue;
                if (target.IsBoardingVessel || !target.IsOnSchematic || target.IsPunctured)
                    return World.Blocked("Target a visible, intact derelict room.");
                if (type == ShipUpgradeType.PermOverload)
                {
                    if (!target.IsPowered) return World.Blocked("Room has no power.");
                    var electronics = target.Native.GetDamagableRoomItems(true);
                    if (electronics == null || electronics.Count == 0)
                        return World.Blocked("No known working electronics in this room.");
                }
                var store = (IStorageUpgrade)unit;
                int before = store.Quantity;
                Execute(unit, target.Native.Label.ToString());
                return store.Quantity < before ? ActionResult.Success : World.Blocked("The weapon did not fire.");
            });

        public static ActionResult Soder(DoorHandle door) => Use(ShipUpgradeType.PermSolder, "ship.soder", door, unit =>
        {
            if (door == null || !door.IsCurrent) return World.Stale();
            if (door.IsWelded) return ActionResult.Success;
            if (door.IsAirlock && door.IsDocked || door.Native.IsDead) return World.Blocked("Cannot weld this door.");
            if (!DoorHandle.HasUniqueLabel(door.Native, false)) return World.Blocked("Choose a door with a unique label.");
            Execute(unit, door.Native.Label);
            return door.IsWelded ? ActionResult.Success : World.Blocked("Door could not be welded.");
        });

        public static GameEvent<RecoveryRoll> Recovering { get; } = new GameEvent<RecoveryRoll>("ship.recovering");
        public static GameEvent<object> Collected { get; } = new GameEvent<object>("ship.collected");
        public static string CollectorStatus => World.IsLoaded && Working(ShipUpgradeType.PermCollector) ?
            CollectorPermUpgrade.Instance?.GetMissionStatusString() : null;
    }

    public sealed class RecoveryRoll
    {
        /// <summary>Leave null to use the native roll. Set 0–1 to change this attempt.</summary>
        public float? Chance { get; set; }
    }

    [HarmonyPatch(typeof(CollectorPermUpgrade), "CanCollect")]
    internal static class RecoveryRollPatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (!World.IsLoaded || ShipSystems.Recovering.Count == 0) return true;
            var roll = new RecoveryRoll();
            ShipSystems.Recovering.Raise(roll);
            if (!roll.Chance.HasValue || !ItemSpec.Valid(roll.Chance.Value) || roll.Chance.Value > 1) return true;
            __result = roll.Chance.Value == 1 || MissionRolls.Unit() < roll.Chance.Value;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class CollectorPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string method in new[] { "CollectProbe", "CollectScrap", "CollectLootableDrone", "CollectFleetDrone", "CollectDroppableItem" })
                yield return AccessTools.Method(typeof(CollectorPermUpgrade), method);
        }
        private static void Postfix(object __0, bool __result)
        {
            if (__result && World.IsLoaded) ShipSystems.Collected.Raise(__0);
        }
    }
}
