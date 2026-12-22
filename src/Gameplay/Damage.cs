using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuskersAPI
{
    /// <summary>Custom damage retains a native damage type for game calculations.</summary>
    public sealed class DamageSpec
    {
        public DamageType Type { get; }
        public float StunSeconds { get; }
        public float Impulse { get; }
        public DamageSpec(DamageType type, float stunSeconds = 0, float impulse = 0)
        {
            if (!Enum.IsDefined(typeof(DamageType), type) || !ItemSpec.Valid(stunSeconds) || !ItemSpec.Valid(impulse))
                throw new ArgumentException("Invalid damage type, stun or impulse.");
            Type = type;
            StunSeconds = stunSeconds;
            Impulse = impulse;
        }
    }

    public static partial class Combat
    {
        public static GameEvent<DamageHit> Destroyed { get; } = new GameEvent<DamageHit>("combat.destroyed");
        public static ContentRegistry<DamageSpec> Types { get; } = new ContentRegistry<DamageSpec>();

        internal sealed class PendingHit
        {
            internal IDamagableObject Target;
            internal DamageHit Observed;
            internal string Id;
        }

        [ThreadStatic] internal static PendingHit Pending;

        internal static bool Alive(object target)
        {
            if (target == null || target is UnityEngine.Object value && value == null) return false;
            return !(target is IDamagableObject obj) || obj.CurrentHitPoints > 0;
        }

        public static ActionResult Hit(IDamagableObject target, float amount, DamageType type = DamageType.Physical,
            ICombatTarget source = null, string damageId = null) =>
            GameActions.Run("combat.hit", target, () => Apply(target, amount, type, source, damageId));

        private static ActionResult Apply(IDamagableObject target, float amount, DamageType type,
            ICombatTarget source, string damageId)
        {
            if (!World.IsLoaded || DungeonManager.Instance.IsExiting || !Alive(target)) return World.Stale();
            var spec = Types.Get(damageId);
            if (damageId != null && spec == null) return World.Blocked("Unknown damage ID.");
            if (!World.Positive(amount) || !Enum.IsDefined(typeof(DamageType), type))
                return ActionResult.Reject("Invalid damage.");
            var pending = new PendingHit { Id = damageId, Target = target };
            var prior = Pending;
            Pending = pending;
            try { target.TakeDamage(amount, spec?.Type ?? type, source); }
            finally { Pending = prior; }
            if (pending.Observed?.IsCancelled == true)
                return ActionResult.Reject(pending.Observed.Reason, ActionStatus.Cancelled);
            if (spec != null && Alive(target) && target is ICombatTarget entity)
            {
                if (spec.StunSeconds > 0) ApplyStun(entity, spec.StunSeconds);
                if (spec.Impulse > 0 && Alive(source))
                    entity.RegisterDirectionalHit((entity.Position - source.Position).normalized * spec.Impulse);
            }
            return ActionResult.Success;
        }

        public static ActionResult Stun(ICombatTarget target, float seconds) =>
            GameActions.Run("combat.stun", target, () => ApplyStun(target, seconds));

        private static ActionResult ApplyStun(ICombatTarget target, float seconds)
        {
            if (!World.IsLoaded || !Alive(target)) return World.Stale();
            if (!ItemSpec.Valid(seconds)) return ActionResult.Reject("Invalid duration.");
            if (target is Door door) return new DoorHandle(door).Stun(seconds);
            if (seconds == 0) target.ClearStun();
            else target.Stun(seconds, seconds);
            return ActionResult.Success;
        }

        /// <summary>All live mission combatants, doors and damageable room devices within an XY radius.</summary>
        public static ICombatTarget[] Targets(Vector2 center, float radius)
        {
            if (!World.IsLoaded || !ValidArea(center, radius)) return new ICombatTarget[0];
            var result = new List<ICombatTarget>();
            var seen = new HashSet<ICombatTarget>();
            void Add(ICombatTarget item)
            {
                if (Alive(item) && seen.Add(item) && Vector2.Distance(center, item.Position) <= radius) result.Add(item);
            }
            foreach (var drone in DroneManager.Instance.dronesList) Add(drone);
            if (DroneManager.Instance.LootableDronesList != null)
                foreach (var drone in DroneManager.Instance.LootableDronesList) Add(drone);
            if (EnemyManager.Instance != null)
                foreach (var enemy in EnemyManager.Instance.Enemies) Add(enemy);
            if (DungeonManager.Instance.doors != null)
                foreach (var door in DungeonManager.Instance.doors) Add(door);
            foreach (var room in DungeonManager.Instance.rooms)
                if (room != null && room.roomItems != null)
                    foreach (var item in room.roomItems)
                        if (item is ICombatTarget device) Add(device);
            return result.ToArray();
        }

        private static bool ValidArea(Vector2 center, float radius) =>
            World.Finite(center.x) && World.Finite(center.y) && World.Positive(radius);

        public static ActionResult Area(Vector2 center, float radius, float damage, DamageType type = DamageType.Splash,
            ICombatTarget source = null, string damageId = null, Predicate<ICombatTarget> include = null, bool falloff = true) =>
            GameActions.Run("combat.area", center, () =>
            {
                if (!World.IsLoaded || !ValidArea(center, radius) || !World.Positive(damage) ||
                    !Enum.IsDefined(typeof(DamageType), type) || damageId != null && Types.Get(damageId) == null)
                    return ActionResult.Reject("Invalid area or damage.");
                foreach (var target in Targets(center, radius))
                {
                    if (!Alive(target) || include != null && !include(target)) continue;
                    float portion = falloff ? Mathf.Clamp01(1 - Vector2.Distance(target.Position, center) / radius) : 1;
                    if (portion > 0) Apply(target, damage * portion, type, source, damageId);
                }
                return ActionResult.Success;
            });
    }
}
