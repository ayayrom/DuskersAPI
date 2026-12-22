using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed class DeployableHandle : MissionObject<DropableItem>
    {
        internal DeployableHandle(DropableItem item) : base(item) { }
        internal override bool Contains(DropableItem item) => !item.Destroyed && DroneItemDropper.DroppedItemDict != null &&
            DroneItemDropper.DroppedItemDict.TryGetValue(item.DropType, out var list) && list.Contains(item);
        public DropItemType Kind => Native.DropType;
        public bool Connected => Native.IsConnectedToBoardingShip;
        public bool Active => Native.IsActive && !Native.Deactivated;
        public bool InSpace => Native.IsInSpace;
        public Vector3 Position => Native.transform.position;
        public RoomHandle Room
        {
            get
            {
                var item = Native;
                if (item is ICombatTarget target) return World.Wrap(target.CurrentRoom);
                if (item is ProximityMineItem mine) return World.Wrap(mine.CurrentRoom);
                if (item is TrapItem trap) return World.Wrap(trap.CurrentRoom);
                if (item is StunItem stun) return World.Wrap(stun.CurrentRoom);
                return World.RoomAt(Position);
            }
        }
        public float? Health => (Native as IDamagableObject)?.CurrentHitPoints;

        public MotionReading Motion
        {
            get
            {
                if (!(Native is SensorItem sensor) || sensor.IsDead || sensor.Deactivated) return MotionReading.Inactive;
                if (!Connected || sensor.IsStunned) return MotionReading.Inconclusive;
                return (bool)Deployables.detected.GetValue(sensor) ? MotionReading.Detected : MotionReading.Clear;
            }
        }

        public ActionResult SetConnection(bool connected) => Act("deployable.connection", item =>
        {
            if (item.IsInSpace || item.Deactivated) return World.Blocked("Device is no longer in service.");
            if (item.IsConnectedToBoardingShip == connected) return ActionResult.Success;
            item.IsConnectedToBoardingShip = connected;
            if (item is ProbeItem probe)
            {
                if (connected) probe.ReconnectSvVisuals(); else probe.DisconnectSvVisuals();
            }
            item.UpdateCameraView();
            return ActionResult.Success;
        });

        public ActionResult Detonate() => Act("deployable.detonate", item =>
        {
            if (item.Deactivated || item.IsInSpace) return World.Blocked("Device is not active.");
            if (item is TrapItem trap) trap.Detonate();
            else if (item is ProximityMineItem mine) mine.Detonate();
            else if (item is StunItem stun) stun.Detonate();
            else return ActionResult.Reject("Select a trap, proximity mine or stun device.");
            return ActionResult.Success;
        });

        public ActionResult Deactivate() => Act("deployable.deactivate", item =>
        {
            item.SetDeactivated();
            return ActionResult.Success;
        });
    }

    public static class Deployables
    {
        internal static readonly System.Reflection.FieldInfo detected = AccessTools.Field(typeof(SensorItem), "enemiesDetected");
        public static GameEvent<DeployableHandle> Placed { get; } = new GameEvent<DeployableHandle>("deployable.placed");
        public static GameEvent<DeployableHandle> ConnectionChanged { get; } =
            new GameEvent<DeployableHandle>("deployable.connection");
        public static DeployableHandle[] All
        {
            get
            {
                var items = new List<DeployableHandle>();
                if (World.IsLoaded && DroneItemDropper.DroppedItemDict != null)
                    foreach (var list in DroneItemDropper.DroppedItemDict.Values)
                        if (list != null)
                            foreach (var item in list)
                                if (item != null && !item.Destroyed) items.Add(new DeployableHandle(item));
                return items.ToArray();
            }
        }
    }

    public sealed partial class DroneHandle
    {
        /// <summary>Deploy with the native upgrade and consume its normal charge.</summary>
        public ActionResult Deploy(DroneUpgradeType type, out DeployableHandle item)
        {
            DeployableHandle placed = null;
            var result = Use(type, "drone.deploy", upgrade =>
            {
                if (!(upgrade is IDropperUpgrade dropper) || Native.CurrentRoom == null)
                    return World.Blocked("Use a deployable upgrade in a room.");
                if (upgrade is IStorageUpgrade storage && storage.Quantity <= 0) return World.Blocked("No charges.");
                var before = Deployables.All;
                dropper.Drop();
                foreach (var handle in Deployables.All)
                {
                    if (handle.Native.DroppingUpgrade != dropper || Array.Exists(before, old => old.InstanceId == handle.InstanceId)) continue;
                    placed = handle;
                    return ActionResult.Success;
                }
                return World.Blocked("No device placed.");
            });
            item = placed;
            return result;
        }

        public ActionResult Retrieve(DroneUpgradeType type, out int count)
        {
            int collected = 0;
            var result = Use(type, "drone.retrieve", upgrade =>
            {
                if (!(upgrade is IDropperUpgrade dropper)) return ActionResult.Reject("Select a deployable upgrade.");
                collected = dropper.Pickup();
                return collected > 0 ? ActionResult.Success : World.Blocked("Nothing retrievable in range or storage full.");
            });
            count = collected;
            return result;
        }
    }

    [HarmonyPatch(typeof(DroneItemDropper), "Drop")]
    internal static class DropPatch
    {
        private static void Postfix(DropableItem __result)
        {
            if (__result != null && World.IsLoaded && Deployables.Placed.Count > 0)
                Deployables.Placed.Raise(new DeployableHandle(__result));
        }
    }

    [HarmonyPatch(typeof(DropableItem), "set_IsConnectedToBoardingShip")]
    internal static class DeviceLinkPatch
    {
        private static void Prefix(DropableItem __instance, out bool __state) => __state = __instance.IsConnectedToBoardingShip;
        private static void Postfix(DropableItem __instance, bool __state)
        {
            if (Deployables.ConnectionChanged.Count == 0 || !World.IsLoaded || __instance.IsConnectedToBoardingShip == __state) return;
            var handle = new DeployableHandle(__instance);
            if (handle.IsCurrent) Deployables.ConnectionChanged.Raise(handle);
        }
    }
}
