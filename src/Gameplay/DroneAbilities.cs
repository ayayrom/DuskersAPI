using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DuskersAPI
{
    public enum MotionReading { Inactive, Inconclusive, Clear, Detected }

    public sealed partial class RoomHandle
    {
        public MotionReading Motion
        {
            get
            {
                var display = Native.AreaSensorVisual;
                if (display == null || !display.IsEnabled) return MotionReading.Inactive;
                if (display.IsSetAsInconcolusive) return MotionReading.Inconclusive;
                return display.EnemiesDetected ? MotionReading.Detected : MotionReading.Clear;
            }
        }
    }

    public static class DroneAbilities
    {
        public static bool Available(DroneUpgradeType type) => GameThread.IsCurrent &&
            DroneUpgradeFactory.UpgradeDefinitions.Exists(d => d.Type == type);

        internal static readonly List<IDisposable> boosts = new List<IDisposable>();
        internal static void Clear()
        {
            while (boosts.Count != 0) boosts[boosts.Count - 1].Dispose();
        }

        public static ActionResult Grant(DroneUpgradeType type, out BaseDroneUpgrade item)
        {
            BaseDroneUpgrade created = null;
            var result = GameActions.Run("drone.grant", type, () =>
            {
                if (GalaxyMapManager.Instance == null || !Cargo.Available || World.IsLoaded)
                    return World.Blocked("Open the campaign map.");
                if (type <= DroneUpgradeType.Undefined || type >= DroneUpgradeType.NumberOfUpgrades)
                    return ActionResult.Reject("Unknown drone upgrade.");
                if (!Available(type)) return World.Blocked("No native definition for " + type + " in this build.");
                if (Cargo.Count(InventoryTypeEnum.DroneUpgrade) >= Cargo.Capacity) return World.Blocked("No cargo space.");
                var upgrade = DroneUpgradeFactory.CreateUpgradeInstance(type);
                if (upgrade == null || !Cargo.Player.AddToInventory(upgrade)) return World.Blocked("Upgrade rejected.");
                created = upgrade;
                return ActionResult.Success;
            });
            item = created;
            return result;
        }
    }

    public sealed partial class DroneHandle
    {
        public BaseDroneUpgrade Upgrade(DroneUpgradeType type) => Native.GetUpgrade(type);
        public bool Hidden => Native.IsHidden;
        public bool Shielded => Native.HasActivatedShields();
        public bool ProtectedFromRadiation => Shielded && Upgrade(DroneUpgradeType.Shield) is ShieldUpgrade shield && shield.HasRadiationMod;
        public bool SonicActive => Native.IsSonicPulseActive();
        public float ShieldHealth => (Upgrade(DroneUpgradeType.Shield) as ShieldUpgrade)?.CurrentHitPoints ?? 0;

        private ActionResult Use(DroneUpgradeType type, string name, Func<BaseDroneUpgrade, ActionResult> run) =>
            OrderAction(name, drone =>
            {
                if (drone.IsDead || drone.IsStunned || drone.IsInSpace || IsSalvage)
                    return World.Blocked("Choose an operational fleet drone.");
                var item = drone.GetUpgrade(type);
                if (item == null || item.IsBroken || !item.PoweredUp)
                    return World.Blocked("A working, powered " + type + " upgrade is required.");
                return run(item);
            });

        internal static ExecutedCommand CommandFor(BaseDroneUpgrade item, params string[] arguments)
        {
            string name = item.CommandValue;
            // This order is already addressed to one drone. A second selector
            // makes Drone.ExecuteCommand ignore it after a native approach.
            return new ExecutedCommand(new CommandDefinition(name, ""), new List<string>(arguments),
                new List<int>(), name + (arguments.Length == 0 ? "" : " " + string.Join(" ", arguments)));
        }

        private static void Execute(BaseDroneUpgrade item, params string[] arguments) =>
            item.ExecuteCommand(CommandFor(item, arguments), false);

        public ActionResult Restock(DroneUpgradeType type, int count) => Act("drone.restock", drone =>
        {
            if (!(drone.GetUpgrade(type) is IStorageUpgrade item)) return World.Blocked("This upgrade has no ammunition or charges.");
            if (count < 0 || count > item.Capacity) return ActionResult.Reject("Count outside capacity.");
            item.OverrideQuantity(count);
            return item.Quantity == count ? ActionResult.Success : World.Blocked("Count unchanged.");
        });

        public ActionResult Charge(DroneUpgradeType type, float power) => Act("drone.charge", drone =>
        {
            if (!(drone.GetUpgrade(type) is IPoweredObject item)) return World.Blocked("This upgrade has no power cell.");
            if (!ItemSpec.Valid(power) || power > item.TotalPower) return ActionResult.Reject("Power outside capacity.");
            item.OverridePower(power);
            return ActionResult.Success;
        });

        public ActionResult ScanSalvage() => Use(DroneUpgradeType.Scanner, "drone.scan", item =>
        {
            var room = Native.CurrentRoom;
            if (room == null || item.CooldownTimer > 0) return World.Blocked("Enter a room and wait for the scanner.");
            Execute(item);
            return room.isScanned ? ActionResult.Success : World.Blocked("Scan did not complete.");
        });

        private ActionResult Toggle(DroneUpgradeType type, string name, bool enabled) => Use(type, name, item =>
        {
            if (item.IsActivated == enabled) return ActionResult.Success;
            if (enabled && (item.CooldownTimer > 0 || item is IStorageUpgrade storage && storage.Quantity <= 0 ||
                item is IPoweredObject battery && battery.CurrentPower <= 0 || item is ShieldUpgrade shield && shield.IsDead))
                return World.Blocked("The upgrade is depleted or cooling down.");
            if (type == DroneUpgradeType.AreaSensor || type == DroneUpgradeType.Sonic)
                Execute(item, enabled ? "on" : "off");
            else Execute(item);
            return item.IsActivated == enabled ? ActionResult.Success : World.Blocked("Upgrade did not change state.");
        });

        public ActionResult Motion(bool enabled) => Toggle(DroneUpgradeType.AreaSensor, "drone.motion", enabled);
        public ActionResult Stealth(bool enabled) => Toggle(DroneUpgradeType.StealthField, "drone.stealth", enabled);
        public ActionResult Shield(bool enabled) => Toggle(DroneUpgradeType.Shield, "drone.shield", enabled);
        public ActionResult Sonic(bool enabled) => Toggle(DroneUpgradeType.Sonic, "drone.sonic", enabled);

        public ActionResult RadiationProtection(bool enabled) => Act("drone.radiation-shield", drone =>
        {
            if (!(drone.GetUpgrade(DroneUpgradeType.Shield) is ShieldUpgrade shield)) return World.Blocked("Install a shield.");
            if (enabled) shield.AppliedModifications |= ModificationStorageIdEnum.ShieldRadiation;
            else shield.AppliedModifications &= ~ModificationStorageIdEnum.ShieldRadiation;
            return ActionResult.Success;
        });

        private static readonly System.Reflection.FieldInfo canJump = StateFields.Field(typeof(TeleporterUpgrade), "canJump");

        /// <summary>Whether the installed teleporter is powered, working and off cooldown.</summary>
        public bool TeleportReady => Upgrade(DroneUpgradeType.Teleporter) is TeleporterUpgrade unit &&
            unit.PoweredUp && !unit.IsBroken && (bool)canJump.GetValue(unit);

        private ActionResult CheckTeleport(RoomHandle target)
        {
            var issue = World.CheckRoomLabel(target);
            if (issue != null) return issue;
            if (target.Native.Label[0] != 'r' || target.Native.Label != target.Native.Label.ToLowerInvariant())
                return World.Blocked("Choose a room with a native teleport label.");
            if (!target.IsOnSchematic && !target.IsExplored && !target.IsScanned) return World.Blocked("Reveal the destination first.");
            if (Native.CurrentRoom == target.Native) return ActionResult.Reject("Drone already there.");
            if (Native.IsBeingTowed || Native.isPumpingFuel || Native.isBeingPulledOut || Native.IsUnderShipControl || !TeleportReady)
                return World.Blocked("The drone or teleporter is busy.");
            return null;
        }

        public ActionResult Teleport(RoomHandle target) => Use(DroneUpgradeType.Teleporter, "drone.teleport", item =>
        {
            var issue = CheckTeleport(target);
            if (issue != null) return issue;
            if (Native.ItemBeingTowed != null) return World.Blocked("Release the tow before teleporting.");
            Execute(item, target.Native.Label);
            return Native.CurrentRoom == target.Native ? ActionResult.Success : World.Blocked("Teleport rejected.");
        });

        public IBreakable[] RepairTargets
        {
            get
            {
                var room = Native.CurrentRoom;
                if (room == null) return new IBreakable[0];
                if (Upgrade(DroneUpgradeType.Repair) is RepairUpgrade item)
                {
                    var method = AccessTools.Method(typeof(RepairUpgrade), "GetItemsNeedingRepairsInRange");
                    return ((List<IBreakable>)method.Invoke(item, null))?.ToArray() ?? new IBreakable[0];
                }
                var list = new List<IBreakable>();
                foreach (var device in room.roomItems)
                    if (device != null && device is IBreakable part && part.BrokenState != BrokenStateEnum.OK) list.Add(part);
                foreach (var other in World.Wrap(room).Occupants)
                {
                    if ((Position - other.Position).sqrMagnitude > 4) continue;
                    if (other.Native.BrokenState != BrokenStateEnum.OK) list.Add(other.Native);
                    foreach (var upgrade in other.Native.Upgrades)
                        if (upgrade != null && upgrade.BrokenState == BrokenStateEnum.ErrorsDetected) list.Add(upgrade);
                }
                return list.ToArray();
            }
        }

        public ActionResult FieldRepair(IBreakable target, bool useKit = true) => Act("drone.field-repair", drone =>
        {
            if (drone.IsDead || drone.IsStunned || IsSalvage) return World.Blocked("Choose an operational fleet drone.");
            if (target == null || Array.IndexOf(RepairTargets, target) < 0) return World.Blocked("No matching damaged target in range.");
            if (!useKit)
            {
                if (!target.Fix(out string message)) return World.Blocked(message ?? "Repair failed.");
                if (target is RoomItem device) device.UpdateCameraView();
                return ActionResult.Success;
            }
            if (!(drone.GetUpgrade(DroneUpgradeType.Repair) is RepairUpgrade kit) || kit.IsBroken || !kit.PoweredUp)
                return World.Blocked("No working repair kit.");
            int prior = kit.Quantity;
            if (prior <= 0) return World.Blocked("Repair kit empty.");
            Execute(kit, target.RepairId);
            return kit.Quantity < prior ? ActionResult.Success : World.Blocked("No repair performed.");
        });

        public ActionResult Boost(ModContext owner, float multiplier, out IDisposable effect)
        {
            IDisposable lease = null;
            var result = Act("drone.boost", drone =>
            {
                if (owner == null || !World.Positive(multiplier) || !World.Positive(Speed * multiplier))
                    return ActionResult.Reject("Supply a mod and a positive speed multiplier.");
                owner.Check();
                string key = owner.Id + ":" + Guid.NewGuid().ToString("N");
                drone.AddSpeedModifier(key, multiplier);
                lease = owner.OnDispose(() =>
                {
                    DroneAbilities.boosts.Remove(lease);
                    if (IsCurrent) drone.RemoveSpeedModifier(key);
                });
                DroneAbilities.boosts.Add(lease);
                return ActionResult.Success;
            });
            effect = lease;
            return result;
        }
    }
}
