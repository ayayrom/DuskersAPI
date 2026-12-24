using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed class SoundRequest : Cancellable
    {
        public GameAudio.SoundEnum Sound { get; }
        public bool Positional { get; }
        public Vector3 Position { get; }
        public float Volume { get; }
        public GameObject Source { get; }
        public bool SingleInstance { get; }

        internal SoundRequest(GameAudio.SoundEnum sound, bool positional, Vector3 position, float volume,
            GameObject source = null, bool single = false)
        {
            Sound = sound;
            Positional = positional;
            Position = position;
            Volume = volume;
            Source = source;
            SingleInstance = single;
        }
    }

    /// <summary>Runs before the damage roll. Cancelling skips the entire room explosion, including damage.</summary>
    public sealed class RoomExplosion : Cancellable
    {
        public Room Room { get; }
        public float Damage { get; }
        public DamageType Type { get; }
        public Vector3 Origin { get; }

        internal RoomExplosion(Room room, float damage, DamageType type, Vector3 origin)
        { Room = room; Damage = damage; Type = type; Origin = origin; }
    }

    /// <summary>Native projectile after launch. Capture its data immediately, as the object is pooled.</summary>
    public sealed class ProjectileLaunch
    {
        public Projectile Projectile { get; }
        public ProjectileTypeEnum Type { get; }
        public ICombatTarget Source { get; }
        public ICombatTarget Target { get; }
        public float Damage { get; }
        public DamageType DamageType { get; }
        public float Speed { get; }
        public int Accuracy { get; }
        public bool Instant { get; }

        internal ProjectileLaunch(Projectile projectile, ProjectileTypeEnum type, ICombatTarget source,
            ICombatTarget target, float damage, DamageType damageType, float speed, int accuracy, bool instant)
        {
            Projectile = projectile;
            Type = type;
            Source = source;
            Target = target;
            Damage = damage;
            DamageType = damageType;
            Speed = speed;
            Accuracy = accuracy;
            Instant = instant;
        }
    }

    public static class PresentationEvents
    {
        public static GameEvent<SoundRequest> Playing { get; } = new GameEvent<SoundRequest>("sound.playing");
        public static GameEvent<RoomExplosion> Exploding { get; } = new GameEvent<RoomExplosion>("room.exploding");
        private static bool delivering;
        internal static bool Listening => !delivering && Playing.Count != 0 && GameThread.IsCurrent;

        internal static bool Play(SoundRequest sound)
        {
            delivering = true;
            try { Playing.Raise(sound); }
            finally { delivering = false; }
            return !sound.IsCancelled;
        }
    }

    public static partial class Combat
    {
        public static GameEvent<ProjectileLaunch> ProjectileLaunched { get; } =
            new GameEvent<ProjectileLaunch>("projectile.launched");
    }

    [HarmonyPatch(typeof(GameAudio), "PlaySFX", typeof(GameAudio.SoundEnum), typeof(Vector3), typeof(float))]
    internal static class SpatialSoundPatch
    {
        private static bool Prefix(GameAudio.SoundEnum __0, Vector3 __1, float __2) =>
            !PresentationEvents.Listening || PresentationEvents.Play(new SoundRequest(__0, true, __1, __2));
    }

    [HarmonyPatch(typeof(GameAudio), "Play2DSFX", typeof(GameAudio.SoundEnum), typeof(GameObject), typeof(float), typeof(bool))]
    internal static class FlatSoundPatch
    {
        private static bool Prefix(GameAudio.SoundEnum __0, GameObject __1, float __2, bool __3) =>
            !PresentationEvents.Listening ||
            PresentationEvents.Play(new SoundRequest(__0, false, Vector3.zero, __2, __1, __3));
    }

    [HarmonyPatch(typeof(Room), "ExplosionInRoom", typeof(float), typeof(DamageType), typeof(Vector3))]
    internal static class RoomExplosionPatch
    {
        private static bool Prefix(Room __instance, float __0, DamageType __1, Vector3 __2)
        {
            if (PresentationEvents.Exploding.Count > 0)
            {
                var blast = new RoomExplosion(__instance, __0, __1, __2);
                PresentationEvents.Exploding.Raise(blast);
                if (blast.IsCancelled) return false;
            }
            return Simulation.Runs(SimulationSystem.Combat);
        }
    }

    [HarmonyPatch(typeof(ProjectileManager), "LaunchProjectile", typeof(ProjectileTypeEnum), typeof(ICombatTarget),
        typeof(ICombatTarget), typeof(float), typeof(DamageType), typeof(float), typeof(int), typeof(bool))]
    internal static class ProjectileLaunchPatch
    {
        private static void Postfix(Projectile __result, ProjectileTypeEnum __0, ICombatTarget __1, ICombatTarget __2,
            float __3, DamageType __4, float __5, int __6, bool __7)
        {
            if (__result == null || !World.IsLoaded) return;
            var launch = new ProjectileLaunch(__result, __0, __1, __2, __3, __4, __5, __6, __7);
            MissionEntities.Launched(launch);
            if (!MissionCheckpoint.Restoring) Combat.ProjectileLaunched.Raise(launch);
        }
    }
}
