# See how much damage a hit actually caused

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
After a drone takes a hit, look for the damage type, requested amount and
actual health loss in `BepInEx/LogOutput.log`. A shield or resistance can
reduce the loss to zero.

```csharp
Combat.AfterDamage.Subscribe(mod, hit =>
{
    if (!(hit.Target is Drone)) return;
    float lost = hit.HealthBefore - hit.HealthAfter;
    Logger.LogInfo(hit.Type + " requested " + hit.Requested + ", lost " + lost);
});
```

To adjust damage before it lands, change `hit.Amount` in `Combat.BeforeDamage`
or call `hit.Cancel(reason)`. `Combat.Destroyed` reports lethal hits.
A disabled drone may need `Revive(health)` before `Repair(amount)` can work.

## Give a test weapon a stun effect

Add this in **Setup**. The launcher deals five impact damage and can stun
for one second. It has 85% accuracy and a two-second cooldown.

```csharp
var pulse = mod.ContentIdFor("pulse");
Combat.Types.Register(mod, "pulse", new DamageSpec(DamageType.Impact, stunSeconds: 1));
Combat.Weapons.Register(mod, "launcher",
    new WeaponSpec(damage: 5, range: 20, speed: 8, cooldown: 2, accuracy: 85,
        damageId: pulse, model: ProjectileTypeEnum.Medium));
Combat.Ended.Subscribe(mod, shot => Logger.LogInfo("Shot ended: " + shot.Result));
```

To give drones resistance to this weapon, add
`Combat.Resist(mod, hit => hit.Target is Drone && hit.DamageId == pulse, 0.5f);`
after registration. A fraction of one grants immunity. Dispose the returned
handle to remove that resistance early.

## Fire at a visible enemy

Register the launcher in **Setup** first. Use a **test mission** because
even misses can damage nearby objects. Put this code inside **Run**. Select
a drone and enter `shipnotes`. The prompt shows the first known enemy type
in its room. Repeating the command fires at the first eligible enemy **at
that moment**, which may have changed.

```csharp
var drone = World.SelectedDrone;
if (drone?.Room == null) { command.Alert("Select a drone in a room."); return; }
var enemy = Array.Find(drone.Room.EnemyHandles, e => e.IsKnown && !e.IsDead);
if (enemy == null) { command.Alert("No visible target here."); return; }
if (!command.Confirm(enemy.Kind + " detected. Repeat to fire at the first target here.")) return;

var result = Combat.Fire(mod.ContentIdFor("launcher"), drone.Native, enemy.Native, out var shot);
if (result.Succeeded) command.Reply("Shot launched");
else command.Alert(result.Reason);
```

`Combat.Launched`, `Moving` and `Ended` receive the same shot. Check
`Collision` and `DamageResult` on completion. A closed door can intercept
the shot. Range uses ship coordinates and speed uses units per simulation
second. For a custom trajectory, set `Guided = false` and change `Velocity`
during `Moving`. Call `Cancel(reason)` to recall it.

## Apply an effect directly

- `Combat.Hit` respects native resistances. A brute ignores radiation.
- `Combat.Targets(center, radius)` previews who is in range. `Combat.Area`
  can damage the source, drones, enemies, doors and devices. Limit targets
  with `include` or use `falloff: false` for flat damage.
- `Combat.Stun(target, seconds)` applies a stun. Zero clears it.

[Weapon and damage methods](reference/enemies.md#combat) · [Enemy variants](enemies.md) · [Guide index](README.md)
