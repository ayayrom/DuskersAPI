using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed class DoorStatus
    {
        public DoorState State { get; }
        public bool Powered { get; }
        public bool Partial { get; }
        public bool Disconnected { get; }
        public bool Welded { get; }
        public bool Stunned { get; }
        public bool SealFailing { get; }
        public float Health { get; }

        private DoorStatus(Door door)
        {
            State = door.state;
            Powered = door.powered;
            Disconnected = door.IsDisconnected;
            Welded = door.corridor != null && door.corridor.isWelded;
            Stunned = door.IsStunned;
            Health = door.CurrentHitPoints;
            Partial = DoorHandle.Flag(door, "isPartiallyClosed") || DoorHandle.Flag(door, "isPartiallyOpen");
            SealFailing = DoorHandle.Flag(door, "isBlinkingAirlockSeal");
        }

        internal static DoorStatus Read(Door door) => new DoorStatus(door);

        internal bool Matches(DoorStatus other) => State == other.State && Powered == other.Powered &&
            Disconnected == other.Disconnected && Welded == other.Welded && Stunned == other.Stunned &&
            Health == other.Health && Partial == other.Partial && SealFailing == other.SealFailing;
    }

    public sealed class DoorChange
    {
        public DoorHandle Door { get; }
        public DoorStatus Before { get; }
        public DoorStatus After { get; }

        internal DoorChange(Door door, DoorStatus before, DoorStatus after)
        {
            Door = new DoorHandle(door);
            Before = before;
            After = after;
        }
    }

    [HarmonyPatch]
    internal static class DoorEventPatch
    {
        private static readonly Dictionary<Door, DoorStatus> last = new Dictionary<Door, DoorStatus>();
        internal static void Clear() => last.Clear();

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string method in new[] { "CloseDoor", "PartiallyCloseDoor", "PartiallyOpenDoor", "Reopen",
                "Reclose", "WeldClosed", "power", "TakeDamage", "set_IsDisconnected", "set_IsStunned",
                "BeginSealFailureVisual", "EndSealFailureVisual" })
                yield return AccessTools.Method(typeof(Door), method);
            yield return AccessTools.Method(typeof(Door), "open", new[] { typeof(bool), typeof(bool) });
        }

        private static void Prefix(Door __instance, out DoorStatus __state)
        {
            __state = null;
            if (World.DoorChanged.Count == 0 || !World.IsLoaded) return;
            last[__instance] = __state = DoorStatus.Read(__instance);
        }

        private static void Postfix(Door __instance, DoorStatus __state)
        {
            if (__state != null) Publish(__instance, __state);
        }

        internal static void Publish(Door door, DoorStatus before)
        {
            if (World.DoorChanged.Count == 0 || !World.IsLoaded || door == null) return;
            var after = DoorStatus.Read(door);
            if (before.Matches(after) || last.TryGetValue(door, out var nested) && nested.Matches(after)) return;
            last[door] = after;
            World.DoorChanged.Raise(new DoorChange(door, before, after));
        }
    }

    [HarmonyPatch]
    internal static class DoorMotionPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Door), "open", new[] { typeof(bool), typeof(bool) });
            yield return AccessTools.Method(typeof(Door), "close", new[] { typeof(bool) });
        }

        private static bool Prefix(Door __instance, bool __0, ref bool __result)
        {
            if (DoorTimers.IsMoving(__instance)) DoorTimers.FinishPartial(__instance);
            if (!__0 || !__instance.IsStunned) return true;
            __result = false;
            return false;
        }
    }

    // The 1.205 Door.Stun and ClearStun methods have empty bodies. Limit the
    // behavior to doors explicitly stunned through the API and respect pause.
    internal static partial class DoorTimers
    {
        private enum Kind { Stun, Partial, Seal }
        private sealed class Timer
        {
            internal Door Door;
            internal float Remaining;
            internal Kind Kind;
        }

        private static readonly List<Timer> timers = new List<Timer>();
        private static readonly Action<Door, float> SetDuration = (Action<Door, float>)Delegate.CreateDelegate(
            typeof(Action<Door, float>), AccessTools.PropertySetter(typeof(Door), "TimeStunned"));
        private static readonly Action<Door, bool> SetStun = (Action<Door, bool>)Delegate.CreateDelegate(
            typeof(Action<Door, bool>), AccessTools.PropertySetter(typeof(Door), "IsStunned"));

        private static Timer Find(Door door, Kind kind)
        {
            foreach (var entry in timers)
                if (entry.Kind == kind && entry.Door == door) return entry;
            return null;
        }

        private static void Set(Door door, Kind kind, float seconds)
        {
            var timer = Find(door, kind);
            if (timer == null)
            {
                timer = new Timer { Door = door, Kind = kind };
                timers.Add(timer);
            }
            timer.Remaining = seconds;
            if (seconds <= 0) timers.Remove(timer);
        }

        internal static void Stun(Door door, float seconds)
        {
            Set(door, Kind.Stun, seconds);
            SetDuration(door, seconds);
            SetStun(door, seconds > 0);
        }

        internal static bool IsMoving(Door door) => Find(door, Kind.Partial) != null;

        internal static void Partial(Door door, float seconds)
        {
            Set(door, Kind.Partial, seconds);
            if (door.state == DoorState.Open) AccessTools.Method(typeof(Door), "PartiallyCloseDoor").Invoke(door, null);
            else AccessTools.Method(typeof(Door), "PartiallyOpenDoor").Invoke(door, new object[] { 1 });
        }

        internal static void FinishPartial(Door door)
        {
            Set(door, Kind.Partial, 0);
            if (DoorHandle.Flag(door, "isPartiallyOpen"))
                AccessTools.Method(typeof(Door), "Reclose").Invoke(door, new object[] { 1 });
            else if (DoorHandle.Flag(door, "isPartiallyClosed"))
                AccessTools.Method(typeof(Door), "Reopen").Invoke(door, null);
        }

        internal static void Seal(Door door, float seconds)
        {
            Set(door, Kind.Seal, seconds);
            door.BeginSealFailureVisual();
        }

        internal static bool CancelSeal(Door door)
        {
            if (Find(door, Kind.Seal) == null) return false;
            Set(door, Kind.Seal, 0);
            door.EndSealFailureVisual();
            return true;
        }

        internal static void Update()
        {
            if (timers.Count == 0 || !World.IsLoaded || GlobalSettings.IsGamePaused) return;
            for (int i = timers.Count - 1; i >= 0; i--)
            {
                if (i >= timers.Count) continue;
                var timer = timers[i];
                var door = timer.Door;
                if (door == null) { timers.RemoveAt(i); continue; }
                timer.Remaining -= Time.deltaTime;
                if (timer.Remaining > 0)
                {
                    if (timer.Kind == Kind.Stun) SetDuration(door, timer.Remaining);
                    continue;
                }
                switch (timer.Kind)
                {
                    case Kind.Stun: Stun(door, 0); break;
                    case Kind.Partial: FinishPartial(door); break;
                    case Kind.Seal:
                        CancelSeal(door);
                        var bay = BoardingShip.Instance;
                        if (bay != null && bay.CurrentAirlock != door.corridor &&
                            bay.destinationAirlock != door.corridor && !door.IsDead)
                            door.TakeDamage(door.TotalHitpoints, DamageType.Physical, null);
                        break;
                }
            }
        }

        internal static void Clear() => timers.Clear();
    }
}
