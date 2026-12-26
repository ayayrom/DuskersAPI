# Generate a derelict

If you need the same rooms every time, use a seeded `ShipLayout`.
If you want Duskers to choose the rooms and place the loot, use the
[game's generator](#use-native-generation). Try one approach at a time.

## Generate a connected six-room ship

In [ShipNotes → Setup](starters.md#how-to-use-the-examples), use this
**in place of** the two-room layout in the [board guide](boards.md).
The log should show `Six-room layout ready`. To board it, keep the
[encounter selection code](boards.md#choose-an-encounter) below this block.

```csharp
var grid = new ShipLayout {
    Columns = 3, Rows = 2, RoomWidth = 7, RoomHeight = 6,
    LoopChance = 0.25f, SecondAirlock = true
};
var board = grid.Generate(123);
board.Place("pump", BoardKind.FuelAccess, "room2", 21, 1);
var errors = board.Validate();
if (errors.Length != 0) { Logger.LogWarning(string.Join(" / ", errors)); return; }
Logger.LogInfo("Six-room layout ready");
```

The lower-left room is `room0`. Rooms count across each row, so the pump
sits in the lower-right room. These are design IDs. The game assigns its
own room labels during play.

The generator connects every room and adds an entrance and a power inlet.
`LoopChance = 0` gives just one path between any two rooms. Each room must
be at least 5 × 5. The rooms, two-tile gaps and airlocks must fit a 36 × 28
board. Change the seed to try a different layout.

## Use native generation

Start with a clean **Setup** and add the following code. In a test campaign,
select the derelict at your dock and press **Shift+F8** before boarding.
This replaces a handmade layout on that encounter. Skip the shortcut on any
ship whose design you want to keep.

```csharp
DungeonInfo target = null;
Controls.Bind(mod, "generate", KeyCode.F8, key =>
{
    var ship = Boarding.Target;
    if (ship == null) { Screens.Notify(mod, "Select the ship at your dock."); return; }
    var result = ShipGeneration.Generate(ship);
    if (result.Succeeded) target = ship;
    Screens.Notify(mod, result.Succeeded ? "Ready to generate" : result.Reason);
}, InputLayer.Map, KeyModifiers.Shift);

ShipGeneration.Configuring.Subscribe(mod, rules =>
{
    if (rules.Ship != target) return;
    rules.Size(30, 22);
    rules.LayoutSeed = 761241;
    rules.SalvageSeed = 389;
    rules.Devices(extraAirlocks: 2, powerGrids: 2, fuelAccesses: 1,
        terminalRatio: 0.35f, defenseChance: 0, roomsPerVent: 6);
    rules.Salvage(drones: 1, disabledChance: 1, visible: 4, hidden: 2);
    Logger.LogInfo("Generating " + rules.Ship.Name + " with two power grids");
});
```

After boarding, check the log for the ship name. Look for a repairable
drone, four visible scrap piles and two hidden ones. Space limits affect
placement. Only the fields you set override the game's choices.

- **Size and odds.** Choose 12–36 columns and 12–28 rows. Probabilities
  run from 0 to 1. `terminalRatio` is a fraction of rooms.
- **Repeatability.** Layout and salvage have separate seeds. Other mods
  consuming Unity's shared random numbers can still change a native layout.
  If Duskers retries with a larger board, it drops the failed size and
  layout overrides. [Seeded sessions](multiplayer.md) keep the private
  device placement shuffle deterministic through retries.
- **Ship class.** On the map use `ShipGeneration.Definitions(ship.DungeonType)`
  and `GetClassList()` to choose valid names for `UseClass`.
- **Infestations.** `ShipGeneration.Infest` replaces the saved infestation
  list. For live placements, subscribe to `ShipGeneration.Populating` and
  use `Enemies.Spawn`, `World.SpawnSalvage` or `Loot.Place`. Handmade
  scenarios use `spec.Populate`.

[Generation methods](reference/boards.md#shipgeneration) · [Live generation test](../tests/Integration/Probe/GenerationChecks.cs) · [Guide index](README.md)
