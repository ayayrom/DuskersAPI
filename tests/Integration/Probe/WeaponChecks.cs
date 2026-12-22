using System;
using DuskersAPI;

public sealed partial class Probe
{
    private Shot fired, missed, cancelled, swept;
    private string damage;
    private int steps, impacts, hits;
    private DroneHandle victim;
    private float priorHealth;

    private void FireWeapons()
    {
        Check(Api.Supports("weapons"), "combat patch");
        damage = mod.ContentIdFor("kinetic");
        string cannon = mod.ContentIdFor("cannon");
        RegisterWeapons();
        var attacker = World.Drones[0].Native;
        victim = World.Drones[1];
        priorHealth = victim.Native.CurrentHitPoints;
        Combat.Moving.Subscribe(mod, shot => steps++);
        Combat.Ended.Subscribe(mod, shot => impacts++);
        Combat.AfterDamage.Subscribe(mod, hit =>
        {
            if (hit.DamageId == damage && !hit.IsCancelled) hits++;
        });
        using (Combat.Resist(mod, hit => hit.DamageId == damage, 1))
        {
            var result = Combat.Hit(victim.Native, 1, damageId: damage);
            Check(result.Status == ActionStatus.Cancelled && victim.Native.CurrentHitPoints == priorHealth,
                "custom damage resistance");
        }
        Ok(Combat.Fire(cannon, attacker, victim.Native, out fired), "fire");
        Check(!Combat.Fire(cannon, attacker, victim.Native, out _).Succeeded && Combat.Cooldown(cannon, attacker) > 0,
            "weapon cooldown");
        Ok(Combat.Fire(mod.ContentIdFor("blanks"), attacker, victim.Native, out missed), "miss");
        var panel = World.DockedAirlock;
        if (panel != null && panel.State == DoorState.Closed)
        {
            Ok(Combat.Fire(cannon, victim.Native, guard.Native, out swept), "shot across a closed airlock");
            swept.Guided = false;
            swept.Velocity = ((UnityEngine.Vector2)panel.Native.ObjectCollider.bounds.center - swept.Position).normalized * 500;
        }
    }

    private void RegisterWeapons()
    {
        Combat.Types.Register(mod, "kinetic", new DamageSpec(DamageType.Impact));
        Combat.Weapons.Register(mod, "cannon", new WeaponSpec(3, 50, 30, 1, damageId: damage));
        Combat.Weapons.Register(mod, "blanks", new WeaponSpec(4, 50, 40, accuracy: 0));
    }

    private bool ShotsComplete()
    {
        if (impacts < (swept == null ? 2 : 3)) return false;
        if (swept != null)
        {
            Check(swept.Collision is Door, "intercept " + swept.Result + " " + swept.Collision);
            Log("interception at " + swept.Distance);
        }
        Check(fired.Result == ShotResult.Hit && missed.Result == ShotResult.Missed && steps >= 2 &&
            hits >= 1 && fired.DamageResult.Succeeded && fired.Native == null && victim.Native.CurrentHitPoints < priorHealth,
            "shot " + fired.Result + " / " + missed.Result + " hits " + hits + " steps " + steps +
            " health " + victim.Native.CurrentHitPoints + "/" + priorHealth);
        Ok(victim.Repair(priorHealth - victim.Native.CurrentHitPoints), "post-shot repair");
        Ok(Combat.Fire(mod.ContentIdFor("blanks"), World.Drones[0].Native, victim.Native, out cancelled), "second volley");
        cancelled.Cancel("recall");
        Log("custom damage, immunity, cooldown, hit and miss passed in " + steps + " trajectory updates");
        return true;
    }

    private void AreaDamage()
    {
        Check(cancelled.Result == ShotResult.Cancelled && impacts == (swept == null ? 3 : 4), "projectile cancellation and reuse");
        float initial = guard.Health;
        Ok(Combat.Area(guard.Position, 2, 5, DamageType.Radiation, include: t => ReferenceEquals(t, guard.Native),
            falloff: false), "radiation");
        Check(guard.Health == initial, "brutes ignore native radiation");
        Ok(Combat.Area(guard.Position, 2, 5, DamageType.Impact, include: t => ReferenceEquals(t, guard.Native),
            falloff: false), "area impact");
        Check(guard.Health < initial, "area impact damage");
        float start = victim.Native.CurrentHitPoints;
        Ok(Combat.Hit(victim.Native, 1, DamageType.Radiation), "radiation damage");
        Check(victim.Native.CurrentHitPoints < start, "drone radiation exposure");
        Ok(victim.Repair(start - victim.Native.CurrentHitPoints), "radiation repair");
        Ok(Combat.Stun(sentry.Native, 2), "stun sentry");
        Check(sentry.IsStunned, "stun status");
        Ok(Combat.Stun(sentry.Native, 0), "clear stun");
    }
}
