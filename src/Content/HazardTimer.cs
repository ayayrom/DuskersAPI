using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    /// <summary>One mod-owned event on the current mission's simulation clock.</summary>
    public sealed class HazardTimer : IDisposable
    {
        private readonly ModContext owner;
        private readonly Action<HazardTimer> execute;
        internal readonly Random random;
        private readonly IDisposable registration;
        internal readonly float interval, cooldown, chance;
        /// <summary>One-based registration number for this content ID in the current mission.</summary>
        public int Sequence { get; internal set; }
        public string Id { get; }
        public float Remaining { get; private set; }
        public int Checks { get; private set; }
        public int Occurrences { get; private set; }
        public bool IsCancelled { get; private set; }

        internal HazardTimer(ModContext owner, string name, Action<HazardTimer> execute, float delay,
            float interval, float chance, float cooldown, int seed)
        {
            if (!ItemSpec.Valid(delay) || !ItemSpec.Valid(interval) || !ItemSpec.Valid(chance) || chance > 1 ||
                !ItemSpec.Valid(cooldown)) throw new ArgumentException("Invalid delay, interval, probability or cooldown.");
            owner.Check();
            this.owner = owner;
            Id = owner.ContentIdFor(name);
            this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
            this.interval = interval;
            this.chance = chance;
            this.cooldown = cooldown;
            Remaining = delay;
            random = new Random(owner.Seed(name, seed));
            registration = owner.OnDispose(() => IsCancelled = true);
        }

        internal void Restore(float remaining, int checks, int occurrences)
        {
            Remaining = remaining;
            Checks = checks;
            Occurrences = occurrences;
        }

        internal void Tick(float elapsed)
        {
            if (IsCancelled) return;
            Remaining -= elapsed;
            if (Remaining > 0) return;
            Checks++;
            bool trigger = random.NextDouble() < chance;
            // Avoid issuing a burst after a slow frame. The interval is
            // measured between checks, the cooldown between successes.
            Remaining = trigger ? Math.Max(interval, cooldown) : interval;
            if (trigger)
            {
                Occurrences++;
                if (!owner.Invoke(Id, execute, this)) Dispose();
            }
            if (interval == 0) Dispose();
        }

        public void Dispose() => registration.Dispose();
    }

    public static partial class Hazards
    {
        private static readonly List<HazardTimer> timers = new List<HazardTimer>();

        private static readonly Dictionary<string, int> sequence = new Dictionary<string, int>(StringComparer.Ordinal);
        public static HazardTimer[] Scheduled => timers.FindAll(t => !t.IsCancelled).ToArray();

        public static HazardTimer Schedule(ModContext owner, string name, Action<HazardTimer> execute, float delay,
            float interval = 0, float chance = 1, float cooldown = 0, int seed = 0)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (!Mission.IsCurrent) throw new InvalidOperationException("Schedule in a loaded mission.");
            var timer = new HazardTimer(owner, name, execute, delay, interval, chance, cooldown, seed);
            sequence.TryGetValue(timer.Id, out int last);
            timer.Sequence = sequence[timer.Id] = checked(last + 1);
            timers.Add(timer);
            return timer;
        }

        internal static void Advance(float seconds)
        {
            if (timers.Count == 0) return;
            for (int i = timers.Count - 1; i >= 0 && i < timers.Count; i--)
            {
                var timer = timers[i];
                if (seconds > 0) timer.Tick(seconds);
                if (timer.IsCancelled && i < timers.Count && timers[i] == timer) timers.RemoveAt(i);
            }
        }

        internal static void ClearTimers()
        {
            foreach (var timer in timers) timer.Dispose();
            timers.Clear();
            sequence.Clear();
        }
    }
}
