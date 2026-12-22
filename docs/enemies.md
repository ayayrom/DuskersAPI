# Enemies and salvage

Read `Enemies.All` or `room.EnemyHandles` on the main thread. They include
unseen enemies. Use `IsKnown`, `LastSeen` and `Enemies.Sighted` for player
intel. A handle exposes position, room, current target, condition, state
and the native brain. Discard it when `IsCurrent` becomes false.

## Register a variant

```csharp
var part = mod.ContentIdFor("part");
Equipment.Items.Register(mod, "part", new ItemSpec("Circuit"));
Loot.Tables.Register(mod, "parts", new LootTable(
    new LootEntry(new Ingredient(part, 2), 3),
    new LootEntry(null, 1)));

Enemies.RegisterState(mod, "watch", tick =>
{
    if (tick.Elapsed >= 3) tick.Enemy.Patrol();
});
Enemies.Types.Register(mod, "guard", new EnemySpec(EnemyKind.Brute,
    health: 150, speedFactor: 0.8f, damageFactor: 1.2f,
    startState: mod.ContentIdFor("watch"), lootTable: mod.ContentIdFor("parts")));
```

Call `Enemies.Spawn(mod.ContentIdFor("guard"), room, out var guard)`.
The game initializes the native brain on the next frame. Subscribe to
`Enemies.Spawned` to give orders once it is ready. Custom types use
native enemy prefabs. `EnemySpec.Behaviors` can replace the native flag
mask, including lure, probe, stealth and door responses. Leave it null
to keep defaults. `Populate` tests each supplied room with a seeded
probability up to a placement limit. A swarm counts as one placement.

## Orders

- Use `Transition(id)` to enter a registered state. Its callbacks receive
  elapsed seconds, an enemy handle and a per-state `Data` field. Failed
  updates or removed states fall back to the native brain.
- `SelectTarget()` asks the game for a target. Subscribe to
  `Enemies.ChoosingTarget` to change the selection. Use `Detects`,
  `Investigate`, `Pursue`, `Attack`, `Patrol`, `MoveTo`, `Access` and
  `Retreat` for common behavior. Unsupported orders return a reason.
- `Charge` directs a brute. Observe `Charging` and `Impact`.
  `Scan` starts a patrol bot scan. Subscribe to `Scanning` to detect it.
  Slime supports `Hibernate` and `Replicate`. Sleeping slime can wake
  even though the native game uses its dead flag for hibernation.
- Use `DirectSwarm` to coordinate a group. Removing the alpha removes
  the group. `room.Vents` exposes native release counts and countdowns.
  `SetActive` schedules or suppresses a vent. `Release` forces a group
  within the native limit of 20. Observe `Enemies.Outbreak`.
- `Relocate` immediately moves to the main waypoint. `IsBoarding` detects
  invaders. `Rescue` brings the companion into the drone bay for the
  game's return check. `Moved` and `Died` report transitions and deaths.

Use `Persist()` to save a custom enemy or swarm alpha for later visits.
This records its type, health and room when requested and on departure.
Undiscovered rooms are identified by board index. Changing the layout
can move a returning enemy. Unavailable definitions remain dormant.
`Persist(false)` forgets it. The game still controls whether a revisit
is allowed.

## Loot

`Loot.Place(room, position, out var pile, hidden: true, table: id, seed: 42)`
places native scrap. A weighted table adds an optional bonus. Null
contents give ordinary scrap. `Loot.All` lists remaining piles.
`Hidden` describes the default. `Visible` includes room scan results.
`SetHidden` and `SetBonus` edit a pile.

`drone.Gather(pile)` collects discovered scrap immediately in the same
room. A working gatherer is required. The game's normal gather command
also works. `Loot.Dropped` reports placement. The returning drone's
gatherer delivers its bonus during extraction, raising `Loot.Delivered`.
An abandoned pile or drone grants no bonus.
