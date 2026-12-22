using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    public static partial class ShipSystems
    {
        private static readonly FieldInfo ready = AccessTools.Field(typeof(TransporterShipUpgrade), "canJump");
        private static readonly FieldInfo delayed = AccessTools.Field(typeof(TransporterShipUpgrade), "isProcessingDelayedJump");

        public static bool TransportReady
        {
            get
            {
                var unit = Get(ShipUpgradeType.Transporter) as TransporterShipUpgrade;
                return World.IsLoaded && unit != null && !unit.IsBroken && (bool)ready.GetValue(unit) && !(bool)delayed.GetValue(unit);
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

        private static void Execute(BaseShipUpgrade upgrade, string target, int? drone = null)
        {
            // 1.205 exposes an upgrade named Soder but its handler matches "solder".
            string name = upgrade is SoderPermUpgrade ? "solder" : upgrade.CommandValue;
            var command = new ExecutedCommand(new CommandDefinition(name, ""), new List<string> { target },
                drone.HasValue ? new List<int> { drone.Value } : new List<int>(), name + " " + target);
            upgrade.ExecuteCommand(command, false);
        }

        public static ActionResult RemotePower(RoomHandle target, bool on) =>
            Use(ShipUpgradeType.RemotePower, "ship.remote-power", target, unit =>
            {
                if (target == null || !target.IsCurrent) return World.Stale();
                var inlet = target.Inlet;
                if (inlet == null || !target.IsOnSchematic || inlet.Native.IsDead) return World.Blocked("Select a visible working inlet.");
                if (target.Native.GetRoomItem(typeof(DungeonPowerInlet), false) == null)
                    return World.Blocked("Scan or explore the room to locate its inlet.");
                if (inlet.IsPowered == on) return ActionResult.Success;
                Execute(unit, target.Native.Label.ToString());
                return inlet.IsPowered == on ? ActionResult.Success : World.Blocked("Remote power did not switch.");
            });

        public static ActionResult Transport(DroneHandle drone, RoomHandle destination) =>
            Use(ShipUpgradeType.Transporter, "ship.transport", destination, unit =>
            {
                if (drone == null || !drone.IsCurrent || destination == null || !destination.IsCurrent) return World.Stale();
                var start = drone.Room;
                if (drone.Native.IsDead || drone.IsSalvage || start == null || start.InstanceId == destination.InstanceId ||
                    !TransportReady) return World.Blocked("Transporter recharging or invalid drone.");
                var rooms = Destinations;
                if (!Array.Exists(rooms, r => r.InstanceId == start.InstanceId) ||
                    !Array.Exists(rooms, r => r.InstanceId == destination.InstanceId))
                    return World.Blocked("Both rooms need responding receivers or the boarding vessel.");
                Execute(unit, destination.Native.Label.ToString(), drone.Number);
                return drone.Native.CurrentRoom == destination.Native || (bool)delayed.GetValue(unit)
                    ? ActionResult.Success : World.Blocked("Transport rejected.");
            });

        /// <summary>A successful shot consumes ammunition and can destroy a room and its occupants.</summary>
        public static ActionResult Cannon(RoomHandle target) => Fire(ShipUpgradeType.PermCannon, "ship.cannon", target);
        public static ActionResult Overload(RoomHandle target) => Fire(ShipUpgradeType.PermOverload, "ship.overload", target);

        private static ActionResult Fire(ShipUpgradeType type, string action, RoomHandle target) =>
            Use(type, action, target, unit =>
            {
                if (target == null || !target.IsCurrent) return World.Stale();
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
            Execute(unit, door.Native.Label.ToString());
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
            __result = roll.Chance.Value == 1 || UnityEngine.Random.value < roll.Chance.Value;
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
