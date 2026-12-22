# Generating a derelict

Use a [ship scenario](boards.md) when you control the entire layout. A
`ShipLayout` can generate its starting board. It connects every room, adds
an entry, an optional second airlock and one power inlet. Edit that board
before returning it from your scenario's layout factory.

```csharp
var grid = new ShipLayout {
    Columns = 3, Rows = 2, RoomWidth = 7, RoomHeight = 6,
    LoopChance = 0.25f, SecondAirlock = true
};
ShipBoard board = grid.Generate(123);
board.Place("pump", BoardKind.FuelAccess, "room2", 21, 1);
```

Rooms are numbered from `room0` across each row from the lower left.
Each gap takes two tiles. The whole design must fit 36 by 28. Rooms in
the generator are at least 5 by 5. Zero loop chance produces a tree.

## Use native generation

On the map, inspect `ShipGeneration.Definitions(ship.DungeonType)` and each
definition's `GetClassList()`. `UseClass(ship, definitionName, className)`
writes a class the game can reload. `ShipGeneration.Generate(ship)` selects
procedural generation for a designed encounter. Leave it alone to preserve
the authored starting ship.

```csharp
ShipGeneration.Configuring.Subscribe(mod, rules =>
{
    if (rules.Ship.InternalId != targetId) return;
    rules.Size(30, 22);
    rules.LayoutSeed = 761241;
    rules.SalvageSeed = 389;
    rules.Devices(extraAirlocks: 2, powerGrids: 2, fuelAccesses: 1,
        terminalRatio: 0.35f, defenseChance: 0, roomsPerVent: 6);
    rules.Salvage(drones: 1, disabledChance: 1, visible: 4, hidden: 2);
});
```

- Configure normal campaign ships during loading. Sizes range from 12 to
  36 columns and 12 to 28 rows. Only fields you set are overridden.
  A terminal ratio is a fraction of rooms. Defense and disabled-drone
  chances are 0–1. Disabled drones can be repaired. Native placement depends
  on available space. The API retries missing drones in safe rooms.
- The layout seed starts the Unity 5 random stream and several placement
  streams. The salvage seed controls native scrap, wreck, fuel and subsystem
  rolls. The API restores the numeric generator overrides on load. Other
  mods that consume the shared Unity stream can change results. Use the
  independent `ShipLayout` generator for exact repeatable board geometry.
- Call `ShipGeneration.Infest(ship, seed, swarm, brute, slime, patrol)` on the
  map to **replace the saved infestation list**. Each probability is 0–1.
  Subscribe to `ShipGeneration.Populating` to add specific enemies with
  `Enemies.Spawn`, drones with `World.SpawnSalvage` or scrap with `Loot.Place`
  on the live board. Use `spec.Populate` on authored scenarios.
- The [native check](../tests/Integration/Probe/GenerationChecks.cs) runs
  with `--campaign-only --generated`. It inspects the generated grid, native
  settings, placed objects, callbacks and cleanup.
