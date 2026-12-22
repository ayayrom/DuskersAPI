# Damage and projectiles

```csharp
var pulse = mod.ContentIdFor("pulse");
Combat.Types.Register(mod, "pulse", new DamageSpec(DamageType.Impact, stunSeconds: 1));
Combat.Weapons.Register(mod, "launcher",
    new WeaponSpec(damage: 5, range: 20, speed: 8, cooldown: 2, accuracy: 85,
        damageId: pulse, model: ProjectileTypeEnum.Medium));
```

Fire with `Combat.Fire(mod.ContentIdFor("launcher"), drone.Native, enemy.Native, out var shot)`.
Range and speed use mission coordinates and simulated seconds. Accuracy
is a percentage. `Combat.Cooldown(id, source)` returns the remaining time
for that source. The native projectile pool supplies the visual model.
The API moves its own shots. Each step checks the target and both panels
of closed doors along the entire path.

`Combat.Launched`, `Moving` and `Ended` receive the same shot. Set
`Guided = false` and edit `Velocity` in `Moving` for a custom trajectory.
Call `Cancel(reason)` to recall it. Inspect `Result`, `Collision` and
`DamageResult` on completion. A collision can hit an immune target.
The Unity projectile is returned to the pool. A miss invokes the source's
native miss behavior, which can still damage nearby items.

- Use `Combat.Hit(target, amount, DamageType.Radiation)` for direct
  exposure. Native resistances apply. A brute ignores radiation.
- `Combat.Area(center, radius, damage)` applies splash damage to nearby
  drones, enemies, doors and devices, including the source. Pass an
  `include` predicate to limit targets or `falloff: false` for flat damage.
  `Combat.Targets` returns the matching objects without applying damage.
- `Combat.Stun(target, seconds)` applies a native stun. Zero clears it.
  A custom `DamageSpec` can also deliver a stun or directional impulse.
- `Combat.BeforeDamage` can change `Amount` or cancel a hit. Subscribe to
  `AfterDamage` for actual health values and `Destroyed` for lethal hits.
  The damage type ID is in `DamageId`. Keep the disposable returned by
  `Combat.Resist(mod, hit => hit.DamageId == pulse, 0.5f)` to remove a
  resistance early. Use a fraction of one for immunity.
