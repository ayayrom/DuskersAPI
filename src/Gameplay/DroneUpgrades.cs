using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    /// <summary>A native upgrade notification, with the owner and zero-based slot at dispatch time.</summary>
    public sealed class DroneUpgradeChange
    {
        public DroneHandle Drone { get; }
        public int Slot { get; }
        public BaseDroneUpgrade Upgrade { get; }
        public DroneUpgradeEventType Kind { get; }

        internal DroneUpgradeChange(DroneHandle drone, int slot, BaseDroneUpgrade upgrade, DroneUpgradeEventType kind)
        { Drone = drone; Slot = slot; Upgrade = upgrade; Kind = kind; }
    }

    /// <summary>One native install or removal. A swap removes both items before installing either.</summary>
    public sealed class DroneSlotChange
    {
        public DroneHandle Drone { get; }
        public int Slot { get; }
        public BaseDroneUpgrade Before { get; }
        public BaseDroneUpgrade After { get; }

        internal DroneSlotChange(DroneHandle drone, int slot, BaseDroneUpgrade before, BaseDroneUpgrade after)
        { Drone = drone; Slot = slot; Before = before; After = after; }
    }

    public static partial class World
    {
        public static GameEvent<DroneUpgradeChange> DroneUpgradeChanged { get; } =
            new GameEvent<DroneUpgradeChange>("drone.upgrade");
        public static GameEvent<DroneSlotChange> DroneSlotChanged { get; } =
            new GameEvent<DroneSlotChange>("drone.slot");
    }

    public sealed partial class DroneHandle
    {
        private static bool UpgradeInUse(Drone drone) => drone.isPumpingFuel || drone.isGatheringLoot ||
            drone.ItemBeingTowed != null || drone.brain != null && PendingCommand(drone) != null;

        /// <summary>Exchange zero-based native upgrade slots on reachable drones in a mission.
        /// An empty slot transfers the other item. The game powers down removed upgrades.</summary>
        public ActionResult SwapUpgrade(int slot, DroneHandle other, int otherSlot) => Act("drone.swap-upgrade", drone =>
        {
            if (other == null || !other.IsCurrent) return World.Stale();
            var target = other.Native;
            if (drone == target) return ActionResult.Reject("Choose two different drones.");
            if (slot < 0 || slot >= drone.NumberOfUpgradeSlots || slot >= drone.Upgrades.Count ||
                otherSlot < 0 || otherSlot >= target.NumberOfUpgradeSlots || otherSlot >= target.Upgrades.Count)
                return ActionResult.Reject("Choose enabled upgrade slots.");
            var issue = CanDrive(drone);
            if (issue != null) return issue;
            if (IsSalvage || target.IsInSpace || target.isBeingPulledOut || drone.IsBeingSwapped || target.IsBeingSwapped ||
                !drone.IsDroneReachable(target)) return World.Blocked("Choose a reachable drone outside the swap panel.");
            if (UpgradeInUse(drone) || UpgradeInUse(target))
                return World.Blocked("Finish gathering, towing or approaching the target before swapping.");
            if (drone.Upgrades[slot] == null && target.Upgrades[otherSlot] == null)
                return ActionResult.Reject("Both upgrade slots are empty.");

            var first = drone.PullUpgrade(slot);
            var second = target.PullUpgrade(otherSlot);
            if (first != null) target.AddDroneUpgrade(otherSlot, first);
            if (second != null) drone.AddDroneUpgrade(slot, second);
            var canvas = SchematicViewCanvas.Instance;
            if (canvas != null)
            {
                canvas.RefreshDrone(drone.DroneNumber);
                canvas.RefreshDrone(target.DroneNumber);
            }
            var manager = DroneManager.Instance;
            if (manager.currentDronePanel != null && (manager.CurrentDrone == drone || manager.CurrentDrone == target))
                manager.currentDronePanel.UpgradesChanged = true;
            return drone.Upgrades[slot] == second && target.Upgrades[otherSlot] == first ?
                ActionResult.Success : World.Blocked("The native upgrade swap was interrupted.");
        });
    }

    [HarmonyPatch(typeof(Drone), "OnDroneUpgradeEvent")]
    internal static class DroneUpgradePatch
    {
        private static void Postfix(Drone __instance, DroneUpgradeEventType __0, BaseDroneUpgrade __1)
        {
            if (World.DroneUpgradeChanged.Count == 0 || !World.IsLoaded || __1 == null || MissionCheckpoint.Restoring) return;
            int slot = __instance.Upgrades.IndexOf(__1);
            if (slot < 0) return;
            var owner = World.Wrap(__instance);
            if (owner.IsCurrent) World.DroneUpgradeChanged.Raise(new DroneUpgradeChange(owner, slot, __1, __0));
        }
    }

    [HarmonyPatch]
    internal static class DroneSlotPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Drone), "AddDroneUpgrade", new[] { typeof(int), typeof(BaseDroneUpgrade) });
            yield return AccessTools.Method(typeof(Drone), "RemoveDroneUpgrade", new[] { typeof(int), typeof(bool) });
        }

        private static void Prefix(Drone __instance, int __0, out BaseDroneUpgrade __state)
        {
            __state = World.DroneSlotChanged.Count > 0 && World.IsLoaded && __0 >= 0 && __0 < __instance.Upgrades.Count
                ? __instance.Upgrades[__0] : null;
        }

        private static void Postfix(Drone __instance, int __0, BaseDroneUpgrade __state)
        {
            if (World.DroneSlotChanged.Count == 0 || !World.IsLoaded || MissionCheckpoint.Restoring ||
                __0 < 0 || __0 >= __instance.Upgrades.Count) return;
            var after = __instance.Upgrades[__0];
            if (after == __state) return;
            var owner = World.Wrap(__instance);
            if (owner.IsCurrent) World.DroneSlotChanged.Raise(new DroneSlotChange(owner, __0, __state, after));
        }
    }
}
