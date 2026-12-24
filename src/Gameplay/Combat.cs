using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed class DamageHit : Cancellable
    {
        public IDamagableObject Target { get; }
        public ICombatTarget Attacker { get; }
        public DamageType Type { get; }
        public string DamageId { get; internal set; }
        public float Requested { get; }
        public float Amount { get; set; }
        public float HealthBefore { get; }
        public float HealthAfter { get; internal set; }

        internal DamageHit(IDamagableObject target, ICombatTarget attacker, DamageType type, float amount)
        {
            Target = target;
            Attacker = attacker;
            Type = type;
            Requested = Amount = amount;
            HealthBefore = ReadHealth();
        }

        internal float ReadHealth() => Target.CurrentHitPoints;
    }

    public static partial class Combat
    {
        public static GameEvent<DamageHit> BeforeDamage { get; } = new GameEvent<DamageHit>("combat.before");
        public static GameEvent<DamageHit> AfterDamage { get; } = new GameEvent<DamageHit>("combat.after");

        public static IDisposable Resist(ModContext owner, Predicate<DamageHit> applies, float fraction, int priority = 0)
        {
            if (applies == null) throw new ArgumentNullException(nameof(applies));
            if (!World.Finite(fraction) || fraction < 0 || fraction > 1)
                throw new ArgumentOutOfRangeException(nameof(fraction));
            return BeforeDamage.Subscribe(owner, hit =>
            {
                if (!applies(hit)) return;
                if (fraction == 1) hit.Cancel("Immune.");
                else hit.Amount *= 1 - fraction;
            }, priority);
        }
    }

    [HarmonyPatch]
    internal static class DroneDamagePatch
    {
        [ThreadStatic] private static bool notifying;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var signature = new[] { typeof(float), typeof(DamageType), typeof(ICombatTarget) };
            foreach (var type in new[] { typeof(Drone), typeof(BaseEnemy), typeof(Door), typeof(DungeonDefense),
                typeof(DungeonTerminal), typeof(DungeonPowerInlet), typeof(FuelAccess), typeof(ProbeItem),
                typeof(SensorItem), typeof(LureItem), typeof(ShieldUpgrade) })
                yield return AccessTools.DeclaredMethod(type, "TakeDamage", signature);
        }

        private static bool Prefix(IDamagableObject __instance, ref float __0, DamageType __1, ICombatTarget __2,
            out DamageHit __state)
        {
            __state = null;
            if (!Simulation.Runs(SimulationSystem.Combat)) return false;
            if (notifying || (Combat.BeforeDamage.Count == 0 && Combat.AfterDamage.Count == 0 &&
                Combat.Destroyed.Count == 0 && Combat.Pending == null) ||
                !World.IsLoaded) return true;
            __state = new DamageHit(__instance, __2, __1, __0);
            var pending = Combat.Pending;
            if (pending != null && ReferenceEquals(pending.Target, __instance))
            {
                pending.Observed = __state;
                __state.DamageId = pending.Id;
            }
            notifying = true;
            try { Combat.BeforeDamage.Raise(__state); }
            finally { notifying = false; }
            if (__state.IsCancelled) return false;
            if (__state.Amount != __state.Requested)
            {
                if (!World.Positive(__state.Amount))
                {
                    __state.Cancel("Damage reduced to zero or invalid.");
                    return false;
                }
                __0 = __state.Amount;
            }
            return true;
        }

        private static void Postfix(DamageHit __state)
        {
            if (__state == null) return;
            __state.HealthAfter = __state.ReadHealth();
            notifying = true;
            try
            {
                Combat.AfterDamage.Raise(__state);
                if (!__state.IsCancelled && __state.HealthBefore > 0 && __state.HealthAfter <= 0 &&
                    !(__state.Target is SlimeEnemy slime && slime.IsHibernating)) Combat.Destroyed.Raise(__state);
            }
            finally { notifying = false; }
        }
    }
}
