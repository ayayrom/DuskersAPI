# Build a two-room ship

You'll make an entry room with a power inlet and a hold with a fuel pump.
The first step checks the layout without touching a campaign. The second
lets you assign it to a ship on the map.

```text
dock ── [entry] ── door ── [hold]
         power              fuel
```

## Check the layout

Add this in [ShipNotes → Setup](starters.md#how-to-use-the-examples).
Restart Duskers and check `BepInEx/LogOutput.log` for `Survey layout ready`.
If the board fails validation, the log lists what to fix.

```csharp
var board = new ShipBoard();
board.Room("entry", 4, 4, 7, 7);
board.Room("hold", 13, 4, 7, 7);
board.Passage("dock", "entry", BoardSide.Left, 2, start: true);
board.Passage("door", "entry", BoardSide.Right, 2, "hold");
board.Place("generator", BoardKind.PowerInlet, "entry", 5, 5);
board.Place("pump", BoardKind.FuelAccess, "hold", 14, 5);
var errors = board.Validate(maxDefenses: 1, maxDistance: 2);
if (errors.Length != 0) { Logger.LogWarning(string.Join(" / ", errors)); return; }
Logger.LogInfo("Survey layout ready");
```

The grid is **36 × 28** with its origin at the lower left. The first room
uses columns 4 through 10. The passage needs columns 11 and 12, so the hold
starts at 13. Offsets count from the bottom of a side wall or the left end
of a horizontal wall. Device coordinates are absolute grid positions.

## Choose an encounter

Add this below the layout code in **Setup**. In a test campaign, select
the derelict you're docked at. **Shift+F8 replaces that encounter's layout.**
Wait for `Survey ship ready`, then board. Move a drone into the room with
the fuel pump. Check the log for `Survey: Succeeded`.

```csharp
var id = mod.ContentIdFor("survey");
var spec = new ShipScenario("Reach the hold", choice => board)
{
    Success = run => run.State.Integer("visited") == 1
};
Boards.Scenarios.Register(mod, "survey", spec);
World.DroneMoved.Subscribe(mod, move =>
{
    var run = Boards.Current;
    if (run?.Id == id && move.To != null && move.To.ItemsOfType<FuelAccess>().Length > 0)
        run.State.Set("visited", 1);
});
Boards.Ended.Subscribe(mod, run =>
{
    if (run.Id == id) Logger.LogInfo("Survey: " + run.Outcome);
});
Controls.Bind(mod, "survey", KeyCode.F8, key =>
{
    var ship = Boarding.Target;
    if (ship == null) { Screens.Notify(mod, "Select the ship at your dock."); return; }
    var result = Boards.Select(ship, id, layoutSeed: 37, salvageSeed: 101);
    Screens.Notify(mod, result.Succeeded ? "Survey ship ready" : result.Reason);
}, InputLayer.Map, KeyModifiers.Shift);
```

The player can continue exploring after the goal succeeds. `Boards.Started`
announces the run. Each active frame checks `Failure` before `Success`.
`Boards.Ended` fires once for success, failure, interruption or an error.
Use `spec.Populate` and `run.Salvage` for random loot independent of the layout.

For automatic selection, set `choice.ScenarioId` in `Boards.Choosing`
when the player presses Ready. If selection fails the game keeps the
original encounter.

## Import and edit

| Task | How |
| --- | --- |
| Edit an existing board | Read the native XML with `ShipBoard.FromXml(text)`. Keep IDs unique. `board.ToXml()` writes the result. DTDs are rejected. |
| Fix validation errors | Check overlaps, a starting airlock, reachable rooms and two-tile gaps. Distance counts doors from entry. Each power grid needs its own inlet and each defense grid needs a terminal. |
| Work in the editor | While `Boards.EditorOpen`, save `Boards.ReadEditor()` before calling `ReplaceDraft`. It replaces unsaved edits. `Boards.Paint` applies a registered brush to a copy. |
| Reuse a design | `Boards.Read(ship)` returns a handmade board or null. `Boards.Apply(ship, board)` validates and assigns it. Save XML in [campaign storage](storage.md) to reapply after restarting. |

[Generate a layout](generation.md) · [Six-room example](../tests/Integration/Probe/BoardChecks.cs) ·
[Board methods](reference/boards.md) · [Guide index](README.md)
