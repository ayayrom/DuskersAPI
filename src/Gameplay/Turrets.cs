using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed class TurretAim
    {
        private readonly ICombatTarget[] candidates;
        public DroneHandle Shooter { get; }
        public ICombatTarget Original { get; }
        public ICombatTarget Target { get; private set; }
        public ICombatTarget[] Candidates => (ICombatTarget[])candidates.Clone();

        internal TurretAim(Drone drone, ICombatTarget target, Dictionary<ICombatTarget, float> options)
        {
            Shooter = World.Wrap(drone);
            Original = Target = target;
            candidates = new ICombatTarget[options.Count];
            options.Keys.CopyTo(candidates, 0);
        }

        public bool AimAt(ICombatTarget target)
        {
            if (Array.IndexOf(candidates, target) < 0 || !Combat.Alive(target) || !target.CanCollide) return false;
            Target = target;
            return true;
        }
    }

    public static class Turrets
    {
        public static GameEvent<TurretAim> Aiming { get; } = new GameEvent<TurretAim>("turret.aim");
        private static readonly FieldInfo brute = AccessTools.Field(typeof(BruteTurretUpgrade), "possibleTargets");
        private static readonly FieldInfo swarm = AccessTools.Field(typeof(SwarmTurretUpgrade), "possibleTargets");

        internal static void Aim(Drone drone, ref ICombatTarget destination)
        {
            foreach (var unit in drone.Upgrades)
            {
                if (!(unit is IWeapon weapon) || !weapon.isArmed()) continue;
                var field = unit is BruteTurretUpgrade ? brute : unit is SwarmTurretUpgrade ? swarm : null;
                var options = field?.GetValue(unit) as Dictionary<ICombatTarget, float>;
                if (options == null || !options.ContainsKey(destination)) continue;
                var shot = new TurretAim(drone, destination, options);
                Aiming.Raise(shot);
                if (Combat.Alive(shot.Target) && options.ContainsKey(shot.Target)) destination = shot.Target;
                return;
            }
        }
    }

    public sealed partial class DroneHandle
    {
        public bool TurretArmed => Native.isArmed();
        public bool TurretSafety => Native.isSaftey();
        public int Bullets => (Upgrade(DroneUpgradeType.BruteTurret) as IStorageUpgrade)?.Quantity ?? 0;

        public ActionResult SetTurret(bool armed, bool safety = false, DroneUpgradeType type = DroneUpgradeType.BruteTurret)
            => Use(type, "drone.turret", item =>
            {
                if (!(item is IWeapon turret)) return ActionResult.Reject("Select a turret.");
                if (armed && item is IStorageUpgrade magazine && magazine.Quantity == 0) return World.Blocked("No ammunition.");
                if (armed && !turret.isArmed() && !turret.isSaftey()) turret.Arm();
                if (armed && turret.isSaftey() != safety) turret.EngageSaftey(safety);
                if (!armed && (turret.isArmed() || turret.isSaftey())) turret.Disarm();
                bool changed = armed ? safety ? turret.isSaftey() : turret.isArmed() && !turret.isSaftey()
                    : !turret.isArmed() && !turret.isSaftey();
                return changed ? ActionResult.Success : World.Blocked("Turret state unchanged.");
            });
    }

    [HarmonyPatch(typeof(ProjectileManager), "LaunchProjectile", new[] { typeof(ProjectileTypeEnum), typeof(ICombatTarget),
        typeof(ICombatTarget), typeof(float), typeof(DamageType), typeof(float), typeof(int), typeof(bool) })]
    internal static class TurretAimPatch
    {
        private static void Prefix(ProjectileTypeEnum __0, ICombatTarget __1, ref ICombatTarget __2)
        {
            if (Turrets.Aiming.Count > 0 && World.IsLoaded && __0 == ProjectileTypeEnum.Small &&
                __1 is Drone drone && drone != null && __2 != null) Turrets.Aim(drone, ref __2);
        }
    }
}
