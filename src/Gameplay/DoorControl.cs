using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public static partial class World
    {
        public static DoorHandle[] Doors
        {
            get
            {
                var result = new List<DoorHandle>();
                if (IsLoaded && DungeonManager.Instance.doors != null)
                    foreach (var door in DungeonManager.Instance.doors)
                        if (door != null) result.Add(new DoorHandle(door));
                return result.ToArray();
            }
        }

        public static DoorHandle FindDoor(string label)
        {
            if (!IsLoaded || string.IsNullOrEmpty(label) || DungeonManager.Instance.doors == null) return null;
            foreach (var door in DungeonManager.Instance.doors)
                if (door != null && string.Equals(DoorHandle.ReadLabel(door), label, StringComparison.OrdinalIgnoreCase))
                    return new DoorHandle(door);
            return null;
        }

        public static GameEvent<DoorChange> DoorChanged { get; } = new GameEvent<DoorChange>("door.changed");
        public static GameEvent<DoorHandle> VacuumWarning { get; } = new GameEvent<DoorHandle>("door.vacuum");
    }

    public sealed partial class RoomHandle
    {
        public DoorHandle[] Doors
        {
            get
            {
                var result = new List<DoorHandle>();
                foreach (var passage in Corridors)
                    if (passage != null && passage.door != null) result.Add(new DoorHandle(passage.door));
                return result.ToArray();
            }
        }
    }

    public sealed partial class DoorHandle : MissionObject<Door>
    {
        private static readonly FieldInfo partlyClosed = AccessTools.Field(typeof(Door), "isPartiallyClosed");
        private static readonly FieldInfo partlyOpen = AccessTools.Field(typeof(Door), "isPartiallyOpen");
        private static readonly FieldInfo blinking = AccessTools.Field(typeof(Door), "isBlinkingAirlockSeal");
        private static readonly FieldInfo disconnecting = AccessTools.Field(typeof(Door), "isDisconnecting");
        private static readonly MethodInfo obstructed = AccessTools.Method(typeof(Door), "IsCorridorBlocked");

        internal DoorHandle(Door door) : base(door) { }
        internal override bool Contains(Door value) => DungeonManager.Instance.doors != null &&
            Array.IndexOf(DungeonManager.Instance.doors, value) >= 0;

        internal static string ReadLabel(Door value) => (value.LabelSimple ?? value.Label ?? "").Replace('\0', '0');
        internal static bool HasUniqueLabel(Door door, bool simple)
        {
            string label = simple ? door.LabelSimple : door.Label;
            if (string.IsNullOrEmpty(label)) return false;
            foreach (var other in DungeonManager.Instance.doors)
                if (other != null && other != door &&
                    string.Equals(simple ? other.LabelSimple : other.Label, label, StringComparison.OrdinalIgnoreCase))
                    return false;
            return true;
        }
        public string Label => ReadLabel(Native);
        public DoorState State => Native.state;
        public bool IsAirlock => Native.corridor.IsAirlock;
        public bool IsDocked => IsAirlock && BoardingShip.Instance != null &&
            BoardingShip.Instance.CurrentAirlock == Native.corridor;
        public bool IsPowered => Native.powered;
        public bool IsWelded => Native.corridor.isWelded;
        public bool IsDisconnected => Native.IsDisconnected;
        public bool IsStunned => Native.IsStunned;
        public bool IsPartial => Partial(Native);
        public bool IsObstructed => (bool)obstructed.Invoke(Native, null);
        public Vector3 Position => Native.transform.position;
        public float Health => Native.CurrentHitPoints;
        public float MaxHealth => Native.TotalHitpoints;
        public Corridor Corridor => Native.corridor;
        public RoomHandle[] Rooms
        {
            get
            {
                var list = new List<RoomHandle>();
                foreach (var room in Corridor.rooms)
                    if (room != null) list.Add(World.Wrap(room));
                return list.ToArray();
            }
        }

        internal static bool PartlyClosed(Door door) => (bool)partlyClosed.GetValue(door);
        internal static bool PartlyOpen(Door door) => (bool)partlyOpen.GetValue(door);
        internal static bool Partial(Door door) => PartlyClosed(door) || PartlyOpen(door);
        internal static bool SealFailing(Door door) => (bool)blinking.GetValue(door);

        public bool ExposesVacuum
        {
            get
            {
                if (IsAirlock && !IsDocked) return true;
                foreach (var room in Corridor.rooms)
                    if (room != null && (room.IsDepressurized || room.IsPendingDepressure || room.IsPunctured))
                        return true;
                return false;
            }
        }

        internal ActionResult CheckSafety(bool allowVacuum)
        {
            if (!ExposesVacuum) return null;
            World.VacuumWarning.Raise(this);
            return allowVacuum ? null : World.Blocked("Opening " + Label + " can vent a room to space.");
        }

        internal static ActionResult CanMove(Door door, bool needPower)
        {
            if (door.IsDead || door.corridor.isWelded) return World.Blocked("Door is broken or welded.");
            if (door.IsStunned || (bool)disconnecting.GetValue(door) || door.IsTryingToClose || door.IsTryingToOpen ||
                DoorTimers.IsMoving(door)) return World.Blocked("Door is busy or stunned.");
            if (needPower && (!door.powered || door.IsDisconnected)) return World.Blocked("Door has no control power.");
            return null;
        }

        public ActionResult Open(bool allowVacuum = false) => Act("door.open", door =>
        {
            if (door.state == DoorState.Open) return ActionResult.Success;
            var issue = CheckSafety(allowVacuum) ?? CanMove(door, true);
            if (issue != null) return issue;
            return door.open() && door.state == DoorState.Open ? ActionResult.Success : World.Blocked("Door refused to open.");
        });

        public ActionResult Close() => Act("door.close", door =>
        {
            if (door.state == DoorState.Closed) return ActionResult.Success;
            var issue = CanMove(door, true);
            if (issue != null) return issue;
            if (door.close() && door.state == DoorState.Closed) return ActionResult.Success;
            return World.Blocked(door.IsTryingToClose ? "Obstructed. Native close retry pending." : "Door did not close.");
        });

        public ActionResult SetPower(bool powered) => Act("door.power", door =>
        {
            if (door.IsDisconnected || door.IsDead) return World.Blocked("Reconnect or repair first.");
            door.power(powered);
            return door.powered == powered ? ActionResult.Success : World.Blocked("Power unchanged.");
        });

        public ActionResult Pry(bool allowVacuum = false) => Act("door.pry", door =>
        {
            if (door.state != DoorState.Closed) return World.Blocked("The door is already open.");
            var issue = CheckSafety(allowVacuum) ?? CanMove(door, false);
            if (issue != null) return issue;
            door.PryOpen();
            return ActionResult.Success;
        });

        /// <summary>Move the panels partway for a short time without changing the logical seal.</summary>
        public ActionResult MovePartway(float seconds) => Act("door.partial", door =>
        {
            if (!World.Positive(seconds)) return ActionResult.Reject("Expected a positive duration.");
            var issue = CanMove(door, true);
            if (issue != null) return issue;
            if (door.state == DoorState.Open && IsObstructed) return World.Blocked("Door is obstructed.");
            DoorTimers.Partial(door, seconds);
            return ActionResult.Success;
        });

        public ActionResult Weld() => Act("door.weld", door =>
        {
            if (door.state != DoorState.Closed || IsObstructed) return World.Blocked("Close and clear the door first.");
            var issue = CanMove(door, false);
            if (issue != null) return issue;
            door.WeldClosed();
            return ActionResult.Success;
        });

        public ActionResult Disconnect() => Act("door.disconnect", door =>
        {
            var issue = CanMove(door, false);
            if (issue != null) return issue;
            if (!door.IsDisconnected) door.DisconnectDoor();
            return ActionResult.Success;
        });

        public ActionResult Reconnect() => Act("door.reconnect", door =>
        {
            if (door.IsDead) return World.Blocked("Repair the door first.");
            disconnecting.SetValue(door, false);
            AccessTools.PropertySetter(typeof(Door), "IsDisconnected").Invoke(door, new object[] { false });
            Refresh(door);
            return ActionResult.Success;
        });

        private static void Refresh(Door door)
        {
            door.corridor.power();
            door.corridor.RefreshColors();
            door.ForceSetDoorColorsRegardlessOfView();
        }

        public ActionResult Damage(float amount, DamageType type = DamageType.Physical, bool allowVacuum = false) =>
            Act("door.damage", door =>
            {
                if (!World.Positive(amount) || !Enum.IsDefined(typeof(DamageType), type))
                    return ActionResult.Reject("Invalid damage.");
                if (door.IsDead) return World.Blocked("The door is already destroyed.");
                if (type != DamageType.Impact && amount >= door.CurrentHitPoints && door.state == DoorState.Closed)
                {
                    var issue = CheckSafety(allowVacuum);
                    if (issue != null) return issue;
                }
                door.TakeDamage(amount, type, null);
                return ActionResult.Success;
            });

        public ActionResult Repair(float amount) => Act("door.repair", door =>
        {
            if (!World.Positive(amount)) return ActionResult.Reject("Repair amount must be positive.");
            var before = DoorStatus.Read(door);
            AccessTools.Field(typeof(Door), "currentHitPoints").SetValue(door,
                Math.Min(door.CurrentHitPoints + amount, door.TotalHitpoints));
            AccessTools.Field(typeof(Door), "isDead").SetValue(door, false);
            door.corridor.isWelded = false;
            DoorEventPatch.Publish(door, before);
            Refresh(door);
            return ActionResult.Success;
        });

        public ActionResult Stun(float seconds) => Act("door.stun", door =>
        {
            if (!World.Finite(seconds) || seconds < 0) return ActionResult.Reject("Invalid stun duration.");
            if (door.IsDead || door.IsTryingToOpen || door.IsTryingToClose)
                return World.Blocked("Door is broken or moving.");
            DoorTimers.Stun(door, seconds);
            return ActionResult.Success;
        });

        public ActionResult FailSeal(float delaySeconds, bool allowVacuum = false) => Act("airlock.fail", door =>
        {
            if (!IsAirlock || IsDocked || door.IsDead || SealFailing(door))
                return World.Blocked("Choose an intact undocked airlock.");
            if (!World.Positive(delaySeconds)) return ActionResult.Reject("Choose a positive delay.");
            var issue = CheckSafety(allowVacuum);
            if (issue != null) return issue;
            DoorTimers.Seal(door, delaySeconds);
            return ActionResult.Success;
        });

        public ActionResult CancelSealFailure() => Act("airlock.cancel-failure", door =>
            DoorTimers.CancelSeal(door) ? ActionResult.Success : World.Blocked("No API seal failure pending."));
    }
}
