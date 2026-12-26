# Show visible enemies and create a guard

## Report only enemies the player can see

Put this in [ShipNotes → Run](starters.md#how-to-use-the-examples).
Enter `shipnotes` while a drone has a view of an enemy. You'll see its
type and room. Move out of sight and check again.

```csharp
int seen = 0;
foreach (var enemy in Enemies.All)
{
    if (!enemy.IsKnown || enemy.IsDead) continue;
    command.Reply(enemy.Kind + " in " + enemy.Room.Label);
    seen++;
}
if (seen == 0) command.Reply("No visible contacts.");
```

`Enemies.All` and `room.EnemyHandles` include unseen enemies.
`IsKnown` filters out hidden contacts. To remember a sighting, use
`Enemies.Sighted` and `LastSeen`. Check `IsCurrent` before reusing a handle.

## Register a variant

In **Setup**, register a slower brute that waits three seconds before
patrolling. The loot table gives a three-in-four chance of two circuits
and a one-in-four chance of ordinary scrap alone.

```csharp
Equipment.Items.Register(mod, "part", new ItemSpec("Circuit"));
Loot.Tables.Register(mod, "parts", new LootTable(
    new LootEntry(new Ingredient(mod.ContentIdFor("part"), 2), 3),
    new LootEntry(null, 1)));

Enemies.RegisterState(mod, "watch", tick =>
{
    if (tick.Elapsed >= 3) tick.Enemy.Patrol();
});
Enemies.Types.Register(mod, "guard", new EnemySpec(EnemyKind.Brute,
    health: 150, speedFactor: 0.8f, damageFactor: 1.2f,
    startState: mod.ContentIdFor("watch"), lootTable: mod.ContentIdFor("parts")));
```

Registration alone leaves the ship unchanged. To **spawn a hostile guard**,
use a disposable mission. Discover `r2`, move the drones out, then use the
following in **Run** in place of the contact list. Enter `shipnotes` twice.
Choose a different label in the code if needed.

```csharp
var room = World.FindRoom("r2");
if (room == null || !room.IsDiscovered || room.IsBoardingVessel ||
    room.Occupants.Length > 0 || room.EnemyHandles.Length > 0)
{
    command.Alert("Choose a discovered, empty room on the derelict.");
    return;
}
if (!command.Confirm("Repeat to spawn a hostile guard in " + room.Label)) return;
var result = Enemies.Spawn(mod.ContentIdFor("guard"), room, out var guard);
if (!result.Succeeded) command.Alert(result.Reason);
else command.Reply("Guard placed in " + room.Label);
```

The game starts the enemy's AI on the next frame. Wait for `Enemies.Spawned`
before giving orders. `Enemies.Populate` rolls a seeded chance per room up to
a placement limit. A swarm counts as one placement.

## Orders

| If you want to… | Use |
| --- | --- |
| Switch custom behavior | `Transition(id)`. Store per-state values in `Data`. Missing or failed states fall back to native AI. |
| Change pursuit | `ChoosingTarget` to adjust the target, then `Investigate`, `Pursue`, `Attack`, `Patrol` or `Retreat` for orders. Check refusals in `Reason`. |
| Use an enemy's special ability | `Charge` for a brute, `Scan` for a patrol bot, `Hibernate` or `Replicate` for slime. Sleeping slime can wake. |
| Control a swarm | `DirectSwarm` guides the group. Removing a follower leaves the swarm alive. Removing its alpha removes the group. `room.Vents` exposes release counts and timers. |
| Keep an enemy for a revisit | `Persist()` saves type, health and room. Use the alpha for a swarm. `Persist(false)` forgets it. |

Changed layouts can move returning enemies because an undiscovered room uses
its board index. Missing definitions stay dormant. The game decides whether
a ship can be revisited.

## Loot

A pile's `Hidden` flag describes its starting state. `Visible` accounts for
scans. For standalone scrap, use `Loot.Place` with the full table ID and
an optional seed. `Loot.Dropped` reports placement.

Use the native gather command or `drone.Gather(pile)` with a working
gatherer in the same room. **Bring the drone back.** The bonus arrives on
extraction through `Loot.Delivered`. Losing the drone loses the bonus.

[Enemy methods](reference/enemies.md) · [Loot methods](reference/cargo.md#loot) · [Guide index](README.md)
