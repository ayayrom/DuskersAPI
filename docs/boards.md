# Ship layouts and scenarios

A design uses the game's 36 by 28 editor grid. Coordinates start at the lower
left. Leave a two-tile gap for each passage. Offsets count from the bottom
of a side wall or the left of a top or bottom wall.

```csharp
var board = new ShipBoard();
board.Room("entry", 4, 4, 7, 7);
board.Room("hold", 13, 4, 7, 7);
board.Passage("dock", "entry", BoardSide.Left, 2, start: true);
board.Passage("door", "entry", BoardSide.Right, 2, "hold");
board.Place("generator", BoardKind.PowerInlet, "entry", 5, 5);
board.Place("pump", BoardKind.FuelAccess, "hold", 14, 5);
board.Metadata["owner"] = "Survey crew";
string[] errors = board.Validate(maxDefenses: 1, maxDistance: 2);
```

Room power grids are zero-based. Place each grid's inlet in a room on
that grid. Put a terminal on each defense grid, preferably before the
defense room in the room list. Each room supports one of each device
and multiple subsystems. Use the object's `Metadata` for native settings
such as `doorstate`. `Tile(x, y)` identifies floors, surrounding walls,
passages, airlocks, devices and empty space.

## Import and edit

- `ShipBoard.FromXml(text)` and `board.ToXml()` read and write native
  Board/Objects XML. Use supported object types, two-tile corridors and
  unique IDs. The parser rejects DTDs. It accepts drafts for editing.
- `Validate()` checks bounds, links, overlaps, grid indices, the starting
  airlock, reachability and optional defense and travel limits. Distances
  count the fewest doors from entry. This cannot predict every combination
  of enemy, obstacle, failed door and equipment.
- `Erase(id)` removes an object and links or devices attached to it.
  Register a `BoardBrush` in `Boards.Brushes`. `Boards.Paint(board, id, x, y)`
  edits a copy so you can preview the result and undo changes.
- While `Boards.EditorOpen`, `ReadEditor()` captures the native draft.
  `Boards.SetBrush(size)` selects the native paintbrush. `ReplaceDraft(board)`
  replaces unsaved edits. Capture the original first if you need undo.
- On the map, `Boards.Read(ship)` returns the current handcrafted design
  or null. `Boards.Apply(ship, board)` validates and assigns a design to
  that encounter. Saving your XML is up to your mod. Use campaign storage
  to reapply a design across game restarts.

## Choose an encounter

```csharp
var spec = new ShipScenario("Reach the hold", choice => board)
{
    Success = run => reachedHold,
    Failure = run => lostSurveyDrone
};
Boards.Scenarios.Register(mod, "survey", spec);
Boards.Choosing.Subscribe(mod, choice =>
{
    if (choice.Ship.InternalId != targetShipId) return;
    choice.ScenarioId = mod.ContentIdFor("survey");
    choice.LayoutSeed = 37;
    choice.SalvageSeed = 101;
});
```

Use your own mission events to set the two condition flags in this example.
The game keeps its original encounter if selection fails. For direct
selection use `Boards.Select(ship, id, layoutSeed, salvageSeed)` on the map.
The scenario factory can generate a board from `choice.LayoutSeed`.
`Boards.Started` announces the run. Use `spec.Populate` to place enemies or
loot with `run.Salvage`, an independent random stream. Store transient state
on `run.State`. During play, failure is checked first each active frame.
`Boards.Ended` fires once for success, failure, interruption or a callback
error. A scenario result leaves the player's mission running. A mod can
choose how to reward completion or request extraction.

The [campaign probe](../tests/Integration/Probe/BoardChecks.cs) builds and
recaptures a six-room design, selects it on Ready and checks a redocking
objective. Run the integration runner with `--campaign-only --board`.
