using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed class WeaponSpec
    {
        public float Damage { get; }
        public float Range { get; }
        public float Speed { get; }
        public float Cooldown { get; }
        public int Accuracy { get; }
        public float BlastRadius { get; }
        public DamageType Type { get; }
        public string DamageId { get; }
        public ProjectileTypeEnum Model { get; }
        public bool Guided { get; }

        public WeaponSpec(float damage, float range, float speed, float cooldown = 0, int accuracy = 100,
            float blastRadius = 0, DamageType type = DamageType.Physical, string damageId = null,
            ProjectileTypeEnum model = ProjectileTypeEnum.Small, bool guided = true)
        {
            if (!World.Positive(damage) || !World.Positive(speed) || !World.Positive(range) || !ItemSpec.Valid(cooldown) ||
                !ItemSpec.Valid(blastRadius) || accuracy < 0 || accuracy > 100 || !Enum.IsDefined(typeof(DamageType), type) ||
                damageId != null && !ContentId.IsValid(damageId) || !Enum.IsDefined(typeof(ProjectileTypeEnum), model) ||
                model == ProjectileTypeEnum.None) throw new ArgumentException("Invalid weapon settings.");
            Damage = damage;
            Range = range;
            Speed = speed;
            Cooldown = cooldown;
            Accuracy = accuracy;
            BlastRadius = blastRadius;
            Type = type;
            DamageId = damageId;
            Model = model;
            Guided = guided;
        }
    }

    public enum ShotResult { Flying, Hit, Missed, OutOfRange, Cancelled, TargetLost }

    /// <summary>One pooled projectile. Position and velocity use the mission's XY plane.</summary>
    public sealed class Shot : Cancellable
    {
        public string WeaponId { get; }
        public WeaponSpec Weapon { get; }
        public ICombatTarget Source { get; }
        public ICombatTarget Target { get; }
        public ICombatTarget Collision { get; internal set; }
        public Vector2 Position { get; internal set; }
        public float Distance { get; internal set; }
        public bool Guided { get; set; }
        public Vector2 Velocity { get; set; }
        public ShotResult Result { get; internal set; }
        public ActionResult DamageResult { get; internal set; }
        public Projectile Native { get; internal set; }

        internal Shot(string weapon, WeaponSpec spec, ICombatTarget source, ICombatTarget target, Projectile native)
        {
            WeaponId = weapon;
            Weapon = spec;
            Source = source;
            Target = target;
            Position = source.Position;
            Guided = spec.Guided;
            Velocity = ((Vector2)target.Position - Position).normalized * spec.Speed;
            Native = native;
        }
    }

    public static partial class Combat
    {
        public static ContentRegistry<WeaponSpec> Weapons { get; } = new ContentRegistry<WeaponSpec>();
        public static GameEvent<Shot> Launched { get; } = new GameEvent<Shot>("combat.launched");
        public static GameEvent<Shot> Moving { get; } = new GameEvent<Shot>("combat.moving");
        public static GameEvent<Shot> Ended { get; } = new GameEvent<Shot>("combat.ended");
        private static readonly Dictionary<Projectile, Shot> shots = new Dictionary<Projectile, Shot>();
        private static readonly Dictionary<ICombatTarget, Dictionary<string, float>> ready =
            new Dictionary<ICombatTarget, Dictionary<string, float>>();
        private static float clock;

        public static float Cooldown(string id, ICombatTarget source) => source != null && id != null &&
            ready.TryGetValue(source, out var weapons) && weapons.TryGetValue(id, out float time) ?
            Math.Max(0, time - clock) : 0;

        public static ActionResult Fire(string id, ICombatTarget source, ICombatTarget target, out Shot shot)
        {
            Shot created = null;
            var result = GameActions.Run("combat.fire", target, () =>
            {
                if (!World.IsLoaded || DungeonManager.Instance.IsExiting || !Alive(source) || !Alive(target))
                    return World.Stale();
                var spec = Weapons.Get(id);
                if (spec == null || spec.DamageId != null && Types.Get(spec.DamageId) == null)
                    return World.Blocked("Weapon or damage definition unavailable.");
                if (ReferenceEquals(source, target) || source.IsStunned || Cooldown(id, source) > 0 ||
                    Vector2.Distance(source.Position, target.Position) > spec.Range)
                    return World.Blocked("Check target, stun, range and cooldown.");
                var native = ProjectileManager.Instance().LaunchProjectile(spec.Model, source, target, spec.Damage,
                    spec.Type, spec.Speed, spec.Accuracy, false);
                if (native == null) return World.Blocked("No projectile available.");
                created = new Shot(id, spec, source, target, native);
                shots[native] = created;
                if (!ready.TryGetValue(source, out var weapons)) ready[source] = weapons = new Dictionary<string, float>();
                weapons[id] = clock + spec.Cooldown;
                Launched.Raise(created);
                return ActionResult.Success;
            });
            shot = created;
            return result;
        }

        internal static void Advance()
        {
            if (ready.Count > 0 && !GlobalSettings.IsGamePaused) clock += Time.deltaTime;
        }

        internal static void Clear()
        {
            foreach (var shot in shots.Values)
            {
                shot.Native = null;
                shot.Result = ShotResult.Cancelled;
            }
            shots.Clear();
            ready.Clear();
            clock = 0;
        }

        internal static bool Simulate(Projectile projectile, ref ProjectileStateEnum state)
        {
            if (shots.Count == 0 || !shots.TryGetValue(projectile, out var shot)) return true;
            if (GlobalSettings.IsGamePaused) return false;
            try
            {
                if (!World.IsLoaded || !Alive(shot.Target)) shot.Result = ShotResult.TargetLost;
                else Step(shot);
            }
            catch (Exception error)
            {
                Api.Report(Plugin.PluginId, "combat.projectile", error);
                shot.Result = ShotResult.Cancelled;
            }
            if (shot.Result == ShotResult.Flying) return false;
            shots.Remove(projectile);
            state = shot.Result == ShotResult.Hit ? ProjectileStateEnum.Sploded : ProjectileStateEnum.Discard;
            // The native manager reclaims both terminal states on its next tick.
            projectile.gameObject.SetActive(false);
            shot.Native = null;
            Ended.Raise(shot);
            return false;
        }

        private static void Step(Shot shot)
        {
            var spec = shot.Weapon;
            Vector2 aim = shot.Target.Position;
            if (shot.Guided) shot.Velocity = (aim - shot.Position).normalized * spec.Speed;
            if (Moving.Count > 0) Moving.Raise(shot);
            if (shot.IsCancelled || !World.Finite(shot.Velocity.sqrMagnitude))
            {
                shot.Result = ShotResult.Cancelled;
                return;
            }
            float length = Math.Min(shot.Velocity.magnitude * Time.deltaTime, spec.Range - shot.Distance);
            Vector2 direction = shot.Velocity.normalized;
            float along = Mathf.Clamp(Vector2.Dot(aim - shot.Position, direction), 0, length);
            if (Vector2.Distance(aim, shot.Position + direction * along) <= 0.5f)
            {
                shot.Collision = shot.Target;
                length = along;
            }
            // Sweep closed doors even on frames that cross the entire corridor.
            if (length > 0 && DungeonManager.Instance.doors != null)
                foreach (var door in DungeonManager.Instance.doors)
                {
                    if (door == null || door.state != DoorState.Closed || ReferenceEquals(door, shot.Source) ||
                        !Alive(door)) continue;
                    CheckDoor(door, door.sliderA, shot, direction, ref length);
                    CheckDoor(door, door.sliderB, shot, direction, ref length);
                }
            shot.Distance += length;
            shot.Position += direction * length;
            var position = new Vector3(shot.Position.x, shot.Position.y, -0.15f);
            shot.Native.transform.position = position;
            if (length > 0) shot.Native.transform.LookAt(position + (Vector3)direction);
            if (shot.Collision == null)
            {
                if (shot.Distance >= spec.Range || shot.Velocity.sqrMagnitude <= 0) shot.Result = ShotResult.OutOfRange;
                return;
            }
            if (MissionRolls.Integer(0, 100) >= spec.Accuracy)
            {
                shot.Result = ShotResult.Missed;
                if (Alive(shot.Source)) shot.Source.MissedTarget(shot.Collision, spec.Damage);
                return;
            }
            shot.Result = ShotResult.Hit;
            var source = Alive(shot.Source) ? shot.Source : null;
            shot.DamageResult = spec.BlastRadius > 0
                ? Area(shot.Position, spec.BlastRadius, spec.Damage, spec.Type, source, spec.DamageId)
                : Hit(shot.Collision, spec.Damage, spec.Type, source, spec.DamageId);
        }

        private static void CheckDoor(Door door, Transform panel, Shot shot, Vector2 direction, ref float length)
        {
            if (panel == null) return;
            var collider = panel.GetComponent<Collider>();
            if (collider == null) return;
            var bounds = collider.bounds;
            var from = new Vector3(shot.Position.x, shot.Position.y, bounds.center.z);
            if (!bounds.IntersectRay(new Ray(from, direction), out float distance) ||
                distance < 0 || distance > length) return;
            shot.Collision = door;
            length = distance;
        }
    }

    [HarmonyPatch(typeof(Projectile), "Update")]
    internal static class FlightPatch
    {
        private static bool Prefix(Projectile __instance, ref ProjectileStateEnum ____state) =>
            Simulation.Runs(SimulationSystem.Projectiles) && Combat.Simulate(__instance, ref ____state);
    }
}
