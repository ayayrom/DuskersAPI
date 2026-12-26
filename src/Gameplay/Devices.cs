using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    [Flags]
    public enum TerminalFeatures { None = 0, Survey = 1, ShipScan = 2, Defense = 4 }

    public sealed class RoomScan
    {
        public RoomHandle Room { get; }
        public bool Scanned { get; }
        public string Reading { get; }
        internal RoomScan(Room room)
        {
            Room = World.Wrap(room);
            Scanned = room.scan(true, out string result);
            Reading = Scanned ? result : "Scanner unavailable.";
        }
    }

    public static class Devices
    {
        public static DeviceHandle[] Terminals => Find<DungeonTerminal>();
        public static DeviceHandle[] Defenses => Find<DungeonDefense>();
        public static DeviceHandle[] Receivers => Find<TransporterReceiver>();
        public static GameEvent<DeviceHandle> Changed { get; } = new GameEvent<DeviceHandle>("device.changed");

        private static DeviceHandle[] Find<T>() where T : RoomItem
        {
            var result = new List<DeviceHandle>();
            if (World.IsLoaded)
                foreach (var room in DungeonManager.Instance.rooms)
                    if (room != null && room.roomItems != null)
                        foreach (var item in room.roomItems)
                            if (item != null && item is T) result.Add(new DeviceHandle(item));
            return result.ToArray();
        }

        internal static TerminalFeatures FeaturesOf(DungeonTerminal terminal) =>
            (terminal.supportsSurveyCommand ? TerminalFeatures.Survey : 0) |
            (terminal.supportsShipScanCommand ? TerminalFeatures.ShipScan : 0) |
            (terminal.supportsDefenseCommand ? TerminalFeatures.Defense : 0);

        private static class TerminalFields
        {
            internal static readonly FieldInfo Defense = StateFields.Field(typeof(TerminalManager), "hasDefenses");
            internal static readonly FieldInfo Survey = StateFields.Field(typeof(TerminalManager), "hasSurvey");
            internal static readonly FieldInfo Scan = StateFields.Field(typeof(TerminalManager), "hasShipScan");
            internal static readonly FieldInfo Filtered = StateFields.Field(typeof(TerminalManager), "haveFilteredCommandList");
            internal static readonly FieldInfo Commands = StateFields.Field(typeof(TerminalManager), "filteredCommandDefinitionList");
        }

        internal static void RefreshFeatures()
        {
            var manager = TerminalManager.Instance;
            if (manager == null) return;
            TerminalFeatures flags = TerminalFeatures.None;
            foreach (var room in DungeonManager.Instance.rooms)
                if (room != null && room.roomItems != null)
                    foreach (var item in room.roomItems)
                        if (item is DungeonTerminal terminal && terminal != null) flags |= FeaturesOf(terminal);
            TerminalFields.Defense.SetValue(manager, (flags & TerminalFeatures.Defense) != 0);
            TerminalFields.Survey.SetValue(manager, (flags & TerminalFeatures.Survey) != 0);
            TerminalFields.Scan.SetValue(manager, (flags & TerminalFeatures.ShipScan) != 0);
            TerminalFields.Filtered.SetValue(manager, false);
            ((List<CommandDefinition>)TerminalFields.Commands.GetValue(manager)).Clear();
        }

        internal static void Survey()
        {
            foreach (var room in DungeonManager.Instance.rooms)
                if (room != null && !room.isExplored) room.ExternallyMarkAsOnSchematic();
        }
    }

    public sealed partial class RoomHandle
    {
        public DeviceHandle[] Devices
        {
            get
            {
                var devices = new List<DeviceHandle>();
                foreach (var item in Items)
                    if (item != null && !(item is LootItem) && !(item is UpgradePickupItem))
                        devices.Add(new DeviceHandle(item));
                return devices.ToArray();
            }
        }
    }

    public sealed class DeviceHandle : MissionObject<RoomItem>
    {
        internal DeviceHandle(RoomItem item) : base(item) { }
        internal override bool Contains(RoomItem item) => item.roomLocation != null &&
            item.roomLocation.roomItems != null && item.roomLocation.roomItems.Contains(item);
        public RoomHandle Room => World.Wrap(Native.roomLocation);
        public bool Powered => Native.Powered;
        public bool IsKnown => Native.HasBeenSeen();
        public bool WasScanned => Native.WasScanned;
        public bool IsStunned => Native is ICombatTarget target && target.IsStunned;
        public float StunRemaining => Native is ICombatTarget target && target.IsStunned ? Math.Max(0, target.TimeStunned) : 0;
        public bool Destroyed => Native.IsDead;
        public bool CanRepair => Native is IBreakable;
        public float? Health => (Native as IDamagableObject)?.CurrentHitPoints;
        public bool Connected => Native is DungeonTerminal t && t.isActivated();
        public bool Armed => Native is DungeonDefense d && d.armed;
        public bool Responding => Native is TransporterReceiver r && !r.IsOffline && r.IsResponding;
        public TerminalFeatures Features => Native is DungeonTerminal t ? Devices.FeaturesOf(t) : TerminalFeatures.None;

        public ActionResult Damage(float amount, DamageType type = DamageType.Physical) => Act("device.damage", item =>
            item is IDamagableObject target ? Combat.Hit(target, amount, type) : World.Blocked("Device cannot take damage."));

        /// <summary>Apply a stun to a live combat device. Zero clears an existing stun.</summary>
        public ActionResult Stun(float seconds) => Act("device.stun", item =>
            !item.IsDead && item is ICombatTarget target ? Combat.Stun(target, seconds) : World.Blocked("Device cannot be stunned."));

        public ActionResult Repair() => Act("device.repair", item =>
        {
            if (!(item is IBreakable device)) return World.Blocked("Device cannot be repaired.");
            if (!device.Fix(out string message)) return World.Blocked(string.IsNullOrEmpty(message) ? "Repair unavailable." : message);
            item.UpdateCameraView();
            Devices.Changed.Raise(this);
            return ActionResult.Success;
        });

        public ActionResult Configure(TerminalFeatures features) => Act("terminal.configure", item =>
        {
            if (!(item is DungeonTerminal t) || ((int)features & ~7) != 0)
                return ActionResult.Reject("Select a terminal and valid features.");
            if (Devices.FeaturesOf(t) == features) return ActionResult.Success;
            t.supportsSurveyCommand = (features & TerminalFeatures.Survey) != 0;
            t.supportsShipScanCommand = (features & TerminalFeatures.ShipScan) != 0;
            t.supportsDefenseCommand = (features & TerminalFeatures.Defense) != 0;
            Devices.RefreshFeatures();
            Devices.Changed.Raise(this);
            return ActionResult.Success;
        });

        /// <summary>Script a remote connection. Use a drone interface upgrade for normal proximity checks.</summary>
        public ActionResult Connect(bool connected = true) => Act("terminal.connect", item =>
        {
            if (!(item is DungeonTerminal t)) return ActionResult.Reject("Select a terminal.");
            if (Connected == connected) return ActionResult.Success;
            if (connected)
            {
                if (t.IsDead || t.IsStunned || !t.roomLocation.isPowered) return World.Blocked("Terminal offline.");
                t.PowerUp(null);
                if (TerminalManager.Instance != null) TerminalManager.Instance.TerminalAccessed = true;
            }
            else t.PowerDown(null);
            return Connected == connected ? ActionResult.Success : World.Blocked("Connection unchanged.");
        });

        private bool Supports(TerminalFeatures feature) => Connected && !Destroyed && Powered &&
            (Features & feature) != 0 && !((DungeonTerminal)Native).IsStunned;

        public ActionResult Survey() => Act("terminal.survey", item =>
        {
            if (!Supports(TerminalFeatures.Survey)) return World.Blocked("Connect to a survey terminal.");
            Devices.Survey();
            return ActionResult.Success;
        });

        public ActionResult Scan(out RoomScan[] results, RoomHandle target = null)
        {
            var readings = new List<RoomScan>();
            var status = Act("terminal.scan", item =>
            {
                if (!Supports(TerminalFeatures.ShipScan)) return World.Blocked("Connect to a scanner terminal.");
                if (target != null && !target.IsCurrent) return World.Stale();
                if (target != null) readings.Add(new RoomScan(target.Native));
                else
                    foreach (var room in DungeonManager.Instance.rooms)
                        if (room != null && !room.boardingVessel) readings.Add(new RoomScan(room));
                return ActionResult.Success;
            });
            results = readings.ToArray();
            return status;
        }

        public ActionResult SetArmed(bool armed) => Act("defense.arm", item =>
        {
            if (!(item is DungeonDefense d)) return ActionResult.Reject("Select an automated defense.");
            if (d.armed == armed) return ActionResult.Success;
            if (armed && (!d.Powered || d.IsDead || d.IsStunned)) return World.Blocked("Defense offline.");
            d.toggleArmed();
            return d.armed == armed ? ActionResult.Success : World.Blocked("Defense unchanged.");
        });

        public ActionResult ControlDefense(DeviceHandle defense, bool armed) => Act("terminal.defense", item =>
        {
            if (!Supports(TerminalFeatures.Defense)) return World.Blocked("Connect to a defense terminal.");
            return defense == null ? ActionResult.Reject("Select a defense.") : defense.SetArmed(armed);
        });

        public ActionResult SetReceiver(bool online) => Act("receiver.power", item =>
        {
            if (!(item is TransporterReceiver receiver)) return ActionResult.Reject("Select a receiver.");
            if (online && item.IsDead) return World.Blocked("Receiver destroyed.");
            if (receiver.IsResponding == online && receiver.IsOffline != online) return ActionResult.Success;
            if (online) receiver.BringOnline(); else receiver.TakeOffline();
            receiver.RefreshIcon();
            return Responding == online ? ActionResult.Success : World.Blocked("Receiver unchanged.");
        });
    }

    [HarmonyPatch]
    internal static class DevicePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(DungeonTerminal), "PowerUp");
            yield return AccessTools.Method(typeof(DungeonTerminal), "PowerDown");
            yield return AccessTools.Method(typeof(DungeonDefense), "toggleArmed");
            yield return AccessTools.Method(typeof(TransporterReceiver), "BringOnline");
            yield return AccessTools.Method(typeof(TransporterReceiver), "TakeOffline");
        }
        private static void Postfix(RoomItem __instance)
        {
            if (!World.IsLoaded || MissionCheckpoint.Restoring || Devices.Changed.Count == 0) return;
            var handle = new DeviceHandle(__instance);
            if (handle.IsCurrent) Devices.Changed.Raise(handle);
        }
    }
}
