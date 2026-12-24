using System;
using System.Collections.Generic;
using System.IO;

namespace DuskersAPI
{
    public static partial class Hazards
    {
        public static bool SupportsCheckpoint(Type nativeEvent) => EventCheckpoint.Supports(nativeEvent);

        internal static void WriteTimers(BinaryWriter w)
        {
            w.Size(sequence.Count, 1024);
            var names = new List<string>(sequence.Keys);
            names.Sort(StringComparer.Ordinal);
            foreach (string name in names)
            {
                w.Label(name);
                w.Write(sequence[name]);
            }
            var active = Scheduled;
            w.Size(active.Length, 1024);
            foreach (var timer in active)
            {
                w.Label(timer.Id);
                w.Write(timer.Sequence);
                w.Write(timer.interval);
                w.Write(timer.cooldown);
                w.Write(timer.chance);
                w.Write(timer.Remaining);
                w.Write(timer.Checks);
                w.Write(timer.Occurrences);
                RandomState.Write(w, timer.random);
            }
        }

        internal static void ReadTimers(BinaryReader r, List<Action> apply)
        {
            var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
            int groups = r.Number(0, 1024);
            for (int i = 0; i < groups; i++)
            {
                string name = r.Label();
                if (!ContentId.IsValid(name) || numbers.ContainsKey(name))
                    throw new InvalidDataException("Invalid timer group.");
                numbers.Add(name, r.Number(1, 10000000));
            }
            var local = new Dictionary<string, Dictionary<int, HazardTimer>>(StringComparer.Ordinal);
            foreach (var timer in Scheduled)
            {
                if (!local.TryGetValue(timer.Id, out var group)) local.Add(timer.Id, group = new Dictionary<int, HazardTimer>());
                group.Add(timer.Sequence, timer);
            }

            int count = r.Number(0, 1024);
            for (int i = 0; i < count; i++)
            {
                string id = r.Label();
                int number = r.Number(1);
                if (!numbers.TryGetValue(id, out var last) || number > last || !local.TryGetValue(id, out var group) ||
                    !group.TryGetValue(number, out var timer) || timer.interval != r.Real(0, float.MaxValue) ||
                    timer.cooldown != r.Real(0, float.MaxValue) || timer.chance != r.Real(0, 1))
                    throw new InvalidDataException("Missing, duplicate or incompatible scheduled hazard.");
                group.Remove(number);
                float remaining = r.Real(0, float.MaxValue);
                int checks = r.Number(), occurrences = r.Number(0, checks);
                var random = new RandomState(r);
                apply.Add(() =>
                {
                    timer.Restore(remaining, checks, occurrences);
                    random.Apply(timer.random);
                });
            }
            apply.Add(() =>
            {
                foreach (var pair in numbers)
                {
                    sequence.TryGetValue(pair.Key, out var previous);
                    sequence[pair.Key] = Math.Max(previous, pair.Value);
                    // A spent one-shot must not run again on a newly opened copy of this ship.
                    if (local.TryGetValue(pair.Key, out var group))
                        foreach (var item in group)
                            if (item.Key <= pair.Value) item.Value.Dispose();
                }
            });
        }
    }

    internal static partial class DoorTimers
    {
        internal static void WriteTimers(BinaryWriter w)
        {
            var active = timers.FindAll(timer => timer.Door != null);
            w.Size(active.Count, 6144);
            foreach (var timer in active)
            {
                w.Write(MissionEntities.Identify(timer.Door).Number);
                w.Write((int)timer.Kind);
                w.Write(timer.Remaining);
            }
        }

        internal static void ReadTimers(BinaryReader r, List<Action> apply)
        {
            var active = new List<Timer>();
            var seen = new HashSet<int>();
            int count = r.Number(0, 6144);
            for (int i = 0; i < count; i++)
            {
                int id = r.Number(1, 2048);
                var door = MissionEntities.Resolve(new EntityKey(EntityKind.Door, id)) as Door;
                var kind = r.Choice<Kind>();
                float seconds = r.Real(0, float.MaxValue);
                if (door == null || !seen.Add(id * 4 + (int)kind) || kind == Kind.Seal && !door.corridor.IsAirlock)
                    throw new InvalidDataException("Invalid timed door action.");
                active.Add(new Timer { Door = door, Kind = kind, Remaining = seconds });
            }
            apply.Add(() =>
            {
                foreach (var old in timers)
                {
                    if (old.Door == null) continue;
                    if (old.Kind == Kind.Stun) { SetStun(old.Door, false); SetDuration(old.Door, 0); }
                    if (old.Kind == Kind.Seal && !active.Exists(t => t.Door == old.Door && t.Kind == Kind.Seal))
                        old.Door.EndSealFailureVisual();
                }
                timers.Clear();
                foreach (var item in active)
                {
                    if (item.Kind == Kind.Stun)
                    {
                        SetDuration(item.Door, item.Remaining);
                        SetStun(item.Door, true);
                    }
                    if (item.Kind == Kind.Seal && !DoorHandle.Flag(item.Door, "isBlinkingAirlockSeal"))
                        item.Door.BeginSealFailureVisual();
                    timers.Add(item);
                }
            });
        }
    }

    internal static partial class MicrophoneFaults
    {
        internal static void WriteTimers(BinaryWriter w)
        {
            var active = faults.FindAll(f => Active(f.Drone));
            w.Size(active.Count, 128);
            foreach (var fault in active)
            {
                w.Write(fault.Drone.DroneNumber);
                w.Write(fault.Remaining);
            }
        }

        internal static void ReadTimers(BinaryReader r, List<Action> apply)
        {
            var restored = new List<Fault>();
            int count = r.Number(0, 128);
            var seen = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                int number = r.Number(1, 1024);
                var target = MissionEntities.Resolve(new EntityKey(EntityKind.Drone, number)) as Drone;
                if (target == null || !seen.Add(number)) throw new InvalidDataException("Unknown or duplicate microphone.");
                restored.Add(new Fault { Drone = target, Remaining = r.Real(0, float.MaxValue), Frame = UnityEngine.Time.frameCount });
            }
            apply.Add(() =>
            {
                for (int i = faults.Count - 1; i >= 0; i--)
                {
                    var old = faults[i].Drone;
                    if (!restored.Exists(f => f.Drone == old)) End(i);
                }
                faults.Clear();
                foreach (var fault in restored)
                {
                    if (fault.Drone.IsDead || fault.Drone.isBeingPulledOut) continue;
                    if (!fault.Drone.isMicGlitching) setter.Invoke(fault.Drone, new object[] { true });
                    faults.Add(fault);
                }
            });
        }
    }
}
