using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace DuskersAPI
{
    public static partial class Combat
    {
        /// <summary>Currently flying native and API launches. Objects are recycled after impact.</summary>
        public static ProjectileLaunch[] InFlight => World.IsLoaded ?
            new List<ProjectileLaunch>(MissionEntities.Flights).ToArray() : new ProjectileLaunch[0];

        public static Shot TrackedShot(Projectile projectile) => World.IsLoaded && projectile != null &&
            shots.TryGetValue(projectile, out var shot) ? shot : null;

        private static readonly FieldInfo flightState = StateFields.Field(typeof(Projectile), "_state");
        private static readonly FieldInfo applied = StateFields.Field(typeof(Projectile), "_instantDamage");

        private sealed class Flight
        {
            internal EntityKey Key;
            internal ProjectileTypeEnum Model;
            internal ICombatTarget Source, Target;
            internal DamageType Type;
            internal bool Instant, Guided, Cancelled;
            internal float Damage, Speed, Distance;
            internal int Accuracy;
            internal Vector3 Position, Angles;
            internal Vector2 Velocity;
            internal string Weapon;
            internal WeaponSpec Spec;

            internal bool Matches(ProjectileLaunch old) => old.Source == Source && old.Target == Target &&
                old.Damage == Damage && old.Type == Model && old.DamageType == Type &&
                old.Speed == Speed && old.Accuracy == Accuracy && old.Instant == Instant;

            internal void Restore(ProjectileManager manager, Projectile existing)
            {
                // Starting an instant shot with its original flag would deal damage twice.
                var native = existing ?? manager.LaunchProjectile(Model, Source, Target, Damage, Type, Speed, Accuracy, false);
                applied.SetValue(native, Instant);
                native.transform.position = Position;
                native.transform.eulerAngles = Angles;
                MissionEntities.RestoreFlight(Key,
                    new ProjectileLaunch(native, Model, Source, Target, Damage, Type, Speed, Accuracy, Instant));
                if (Spec == null) return;
                var shot = new Shot(Weapon, Spec, Source, Target, native)
                {
                    Position = Position, Distance = Distance, Velocity = Velocity, Guided = Guided
                };
                if (Cancelled) shot.Cancel("Cancelled before checkpoint.");
                shots[native] = shot;
            }
        }

        internal static void WriteFlights(BinaryWriter w)
        {
            var flying = new List<ProjectileLaunch>();
            foreach (var item in InFlight)
                if (MissionEntities.Identify(item.Source as UnityEngine.Object) != null &&
                    MissionEntities.Identify(item.Target as UnityEngine.Object) != null) flying.Add(item);
            w.Size(flying.Count, 2048);
            foreach (var item in flying)
            {
                var projectile = item.Projectile;
                w.Write(MissionEntities.Identify(projectile).Number);
                w.Reference(item.Source, false);
                w.Reference(item.Target, false);
                w.Write((int)item.Type);
                w.Write((int)item.DamageType);
                w.Write(item.Damage);
                w.Write(item.Speed);
                w.Write(item.Accuracy);
                w.Write(item.Instant);
                w.Vector(projectile.transform.position);
                w.Vector(projectile.transform.eulerAngles);
                bool custom = shots.TryGetValue(projectile, out var shot);
                w.Write(custom);
                if (!custom) continue;
                w.Label(shot.WeaponId);
                w.Write(shot.Distance);
                w.Write(shot.Guided);
                w.Write(shot.IsCancelled);
                w.Write(shot.Velocity.x);
                w.Write(shot.Velocity.y);
            }
            var cooldowns = new List<KeyValuePair<ICombatTarget, Dictionary<string, float>>>();
            foreach (var item in ready)
                if (MissionEntities.Identify(item.Key as UnityEngine.Object) != null) cooldowns.Add(item);
            w.Size(cooldowns.Count, 4096);
            foreach (var item in cooldowns)
            {
                w.Reference(item.Key, false);
                w.Size(item.Value.Count, 1024);
                foreach (var pair in item.Value)
                {
                    w.Label(pair.Key);
                    w.Write(Math.Max(0, pair.Value - clock));
                }
            }
        }

        internal static void ReadFlights(BinaryReader r, List<Action> apply)
        {
            var pending = new Dictionary<EntityKey, Flight>();
            int count = r.Number(0, 2048);
            var manager = count == 0 ? null : ProjectileManager.Instance();
            if (count > 0 && manager == null) throw new InvalidDataException("Missing projectile manager.");
            for (int i = 0; i < count; i++)
            {
                var shot = new Flight
                {
                    Key = new EntityKey(EntityKind.Projectile, r.Number(1, 100000000)),
                    Source = r.Reference<ICombatTarget>(false), Target = r.Reference<ICombatTarget>(false),
                    Model = r.Choice<ProjectileTypeEnum>(), Type = r.Choice<DamageType>(),
                    Damage = r.Real(0, 10000000), Speed = r.Real(0, 10000), Accuracy = r.Number(0, 100),
                    Instant = r.Flag(), Position = r.Vector(), Angles = r.Vector()
                };
                if (pending.ContainsKey(shot.Key) || shot.Model == ProjectileTypeEnum.None)
                    throw new InvalidDataException("Invalid or duplicate projectile.");
                pending.Add(shot.Key, shot);
                if (!r.Flag()) continue;
                shot.Weapon = r.Label();
                var spec = shot.Spec = Weapons.Get(shot.Weapon);
                if (spec == null || spec.Model != shot.Model || spec.Type != shot.Type || spec.Damage != shot.Damage ||
                    spec.Speed != shot.Speed || spec.Accuracy != shot.Accuracy || shot.Instant ||
                    spec.DamageId != null && Types.Get(spec.DamageId) == null)
                    throw new InvalidDataException("The weapon definition differs from the checkpoint.");
                shot.Distance = r.Real(0, spec.Range);
                shot.Guided = r.Flag();
                shot.Cancelled = r.Flag();
                shot.Velocity = new Vector2(r.Real(), r.Real());
            }
            var cooldowns = new Dictionary<ICombatTarget, Dictionary<string, float>>();
            int actors = r.Number(0, 4096);
            for (int i = 0; i < actors; i++)
            {
                var actor = r.Reference<ICombatTarget>(false);
                if (cooldowns.ContainsKey(actor)) throw new InvalidDataException("Duplicate weapon owner.");
                var times = new Dictionary<string, float>();
                cooldowns.Add(actor, times);
                int weapons = r.Number(0, 1024);
                for (int j = 0; j < weapons; j++)
                {
                    string id = r.Label();
                    if (!ContentId.IsValid(id) || times.ContainsKey(id) || Weapons.Get(id) == null)
                        throw new InvalidDataException("Unknown or duplicate weapon cooldown.");
                    times.Add(id, r.Real(0, float.MaxValue));
                }
            }
            apply.Add(() =>
            {
                var reuse = new Dictionary<EntityKey, Projectile>();
                foreach (var item in InFlight)
                {
                    var projectile = item.Projectile;
                    var key = MissionEntities.Identify(projectile);
                    if (pending.TryGetValue(key, out var next) && next.Matches(item))
                        reuse.Add(key, projectile);
                    else
                    {
                        flightState.SetValue(projectile, ProjectileStateEnum.Discard);
                        projectile.gameObject.SetActive(false);
                    }
                }
                Clear();
                foreach (var pair in cooldowns) ready.Add(pair.Key, pair.Value);
                foreach (var item in pending.Values)
                {
                    reuse.TryGetValue(item.Key, out var projectile);
                    item.Restore(manager, projectile);
                }
            });
        }
    }
}
