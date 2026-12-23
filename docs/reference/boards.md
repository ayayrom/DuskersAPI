# Ship layouts and scenarios

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Build a two-room ship](../boards.md) · [Generate a derelict](../generation.md)

[`ShipBoard`](#shipboard) · [`BoardBrush`](#boardbrush) · [`BoardKind`](#boardkind) · [`BoardPart`](#boardpart) · [`BoardSide`](#boardside) · [`BoardTile`](#boardtile) · [`Boards`](#boards) · [`ShipLayout`](#shiplayout) · [`ShipGeneration`](#shipgeneration) · [`ShipRules`](#shiprules) · [`ShipScenario`](#shipscenario) · [`ScenarioOutcome`](#scenariooutcome) · [`ScenarioRun`](#scenariorun) · [`EncounterChoice`](#encounterchoice)

## ShipBoard

Editor coordinates start at the lower left. Bounds are half-open.

```csharp
public sealed class ShipBoard
{
    public ShipBoard();

    public const int Columns = 36, Rows = 28;

    public Dictionary<string, string> Metadata { get; }
    public BoardPart[] Parts { get; }

    public bool Erase(string id);
    public BoardPart Find(string id);
    // Read into an editable draft. Call Validate before use.
    public static ShipBoard FromXml(string text);
    // Leave the other room null to open a wall to space. Offset is measured along the wall.
    public BoardPart Passage(string id, string room, BoardSide wall, int offset,
        string other = null, bool start = false);
    public BoardPart Place(string id, BoardKind kind, string room, int x, int y,
        bool vertical = false);
    public BoardPart Room(string id, int x, int y, int width, int height, int grid = 0);
    public BoardTile Tile(int x, int y);
    // Serialize the editable layout using Duskers' Board/Objects format.
    public string ToXml();
    public string[] Validate(int maxDefenses = int.MaxValue, int maxDistance = int.MaxValue);
}
```

[BoardXml.cs](../../src/Content/BoardXml.cs) · [ShipBoard.cs](../../src/Content/ShipBoard.cs) · [BoardEditor.cs](../../src/Gameplay/BoardEditor.cs)

## BoardBrush

```csharp
public delegate void BoardBrush(ShipBoard board, int column, int row);
```

[BoardXml.cs](../../src/Content/BoardXml.cs)

## BoardKind

```csharp
public enum BoardKind
{
    Room = 0,
    Corridor = 1,
    PowerInlet = 2,
    FuelAccess = 3,
    Vent = 4,
    Terminal = 5,
    Defense = 6,
    SubSystem = 7,
}
```

[ShipBoard.cs](../../src/Content/ShipBoard.cs)

## BoardPart

```csharp
public sealed class BoardPart
{
    public string First { get; }
    public int Height { get; }
    public string Id { get; }
    public bool IsAirlock { get; }
    public BoardKind Kind { get; }
    public Dictionary<string, string> Metadata { get; }
    public int PowerGrid { get; set; }
    public int Right { get; }
    public string Second { get; }
    public bool StartingAirlock { get; set; }
    public int Top { get; }
    public bool Vertical { get; }
    public int Width { get; }
    public int X { get; }
    public int Y { get; }

    public bool Covers(int x, int y);
}
```

[ShipBoard.cs](../../src/Content/ShipBoard.cs)

## BoardSide

```csharp
public enum BoardSide
{
    Left = 0,
    Right = 1,
    Bottom = 2,
    Top = 3,
}
```

[ShipBoard.cs](../../src/Content/ShipBoard.cs)

## BoardTile

```csharp
public enum BoardTile
{
    Space = 0,
    Wall = 1,
    Floor = 2,
    Passage = 3,
    Airlock = 4,
    Device = 5,
}
```

[ShipBoard.cs](../../src/Content/ShipBoard.cs)

## Boards

```csharp
public static class Boards
{
    public static ContentRegistry<BoardBrush> Brushes { get; }
    public static GameEvent<EncounterChoice> Choosing { get; }
    public static ScenarioRun Current { get; }
    public static bool EditorOpen { get; }
    public static GameEvent<ScenarioRun> Ended { get; }
    public static ContentRegistry<ShipScenario> Scenarios { get; }
    public static GameEvent<ScenarioRun> Started { get; }

    // Assign a validated design to a map encounter before boarding.
    public static ActionResult Apply(DungeonInfo ship, ShipBoard board);
    // Apply a registered brush to a copy for undo, preview and validation.
    public static ShipBoard Paint(ShipBoard original, string brushId, int column, int row);
    public static ShipBoard Read(DungeonInfo ship);
    public static ShipBoard ReadEditor();
    // Replace the unsaved draft in the native editor. Capture it with ReadEditor for undo.
    public static ActionResult ReplaceDraft(ShipBoard board);
    public static ActionResult Select(DungeonInfo ship, string id, int layoutSeed, int salvageSeed);
    public static ActionResult SetBrush(int size);
}
```

[BoardXml.cs](../../src/Content/BoardXml.cs) · [BoardEditor.cs](../../src/Gameplay/BoardEditor.cs) · [Boards.cs](../../src/Gameplay/Boards.cs) · [Scenarios.cs](../../src/Gameplay/Scenarios.cs)

## ShipLayout

A connected rectangular room grid with a randomized spanning tree and optional loops.

```csharp
public sealed class ShipLayout
{
    public ShipLayout();

    public int Columns { get; set; }
    public float LoopChance { get; set; }
    public int RoomHeight { get; set; }
    public int RoomWidth { get; set; }
    public int Rows { get; set; }
    public bool SecondAirlock { get; set; }

    public ShipBoard Generate(int seed);
}
```

[ShipLayout.cs](../../src/Content/ShipLayout.cs)

## ShipGeneration

```csharp
public static class ShipGeneration
{
    public static GameEvent<ShipRules> Configuring { get; }
    public static GameEvent<ShipRules> Populating { get; }

    public static Helper.DungeonDefinition[] Definitions(DungeonTypeEnum type);
    public static ActionResult Generate(DungeonInfo ship);
    // Replace this ship's saved infestation list with independent seeded rolls.
    public static ActionResult Infest(DungeonInfo ship, int seed, float swarm, float brute,
        float slime, float patrol);
    public static ActionResult UseClass(DungeonInfo ship, string definition, string className);
}
```

[ShipGeneration.cs](../../src/Gameplay/ShipGeneration.cs)

## ShipRules

Overrides for one normal, procedurally generated campaign ship.

```csharp
public sealed class ShipRules
{
    public float DebrisDensity { get; }
    public float? DefenseChance { get; }
    public float? DisabledChance { get; }
    public int? ExtraAirlocks { get; }
    public int? FuelAccesses { get; }
    public int Height { get; }
    public int? HiddenScrap { get; }
    public int? LayoutSeed { get; set; }
    public float ObstacleDensity { get; }
    public int? PowerGrids { get; }
    public int? RoomsPerVent { get; }
    public int? SalvageDrones { get; }
    public int? SalvageSeed { get; set; }
    public DungeonInfo Ship { get; }
    public float? TerminalRatio { get; }
    public int? VisibleScrap { get; }
    public int Width { get; }

    public void Devices(int? extraAirlocks = null, int? powerGrids = null, int? fuelAccesses = null,
        int? roomsPerVent = null, float? terminalRatio = null, float? defenseChance = null);
    // Scale large obstructions and small decorative debris independently for this ship.
    public void Obstacles(float large, float debris);
    public void Salvage(int? drones = null, float? disabledChance = null, int? visible = null,
        int? hidden = null);
    public void Size(int width, int height);
}
```

[ShipGeneration.cs](../../src/Gameplay/ShipGeneration.cs)

## ShipScenario

```csharp
public sealed class ShipScenario
{
    public ShipScenario(string objective, Func<EncounterChoice, ShipBoard> layout);

    public Func<ScenarioRun, bool> Failure { get; set; }
    public Func<EncounterChoice, ShipBoard> Layout { get; }
    public int MaxDefenses { get; set; }
    public int MaxDistance { get; set; }
    public string Objective { get; set; }
    public Action<ScenarioRun> Populate { get; set; }
    public Func<ScenarioRun, bool> Success { get; set; }
}
```

[Scenarios.cs](../../src/Gameplay/Scenarios.cs)

## ScenarioOutcome

```csharp
public enum ScenarioOutcome
{
    Running = 0,
    Succeeded = 1,
    Failed = 2,
    Interrupted = 3,
    Error = 4,
}
```

[Scenarios.cs](../../src/Gameplay/Scenarios.cs)

## ScenarioRun

```csharp
public sealed class ScenarioRun
{
    public string Id { get; }
    public int LayoutSeed { get; }
    public string Objective { get; set; }
    public ScenarioOutcome Outcome { get; }
    public Random Salvage { get; }
    public int SalvageSeed { get; }
    public DungeonInfo Ship { get; }
    public ContentState State { get; }
}
```

[Scenarios.cs](../../src/Gameplay/Scenarios.cs)

## EncounterChoice

```csharp
public sealed class EncounterChoice
{
    public int LayoutSeed { get; set; }
    public int SalvageSeed { get; set; }
    public string ScenarioId { get; set; }
    public DungeonInfo Ship { get; }
}
```

[Scenarios.cs](../../src/Gameplay/Scenarios.cs)
