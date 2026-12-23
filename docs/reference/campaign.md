# Campaigns, maps and travel

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Customize a campaign](../campaign.md) · [Mark a star system on the map](../maps.md) · [Remember a drone between missions](../fleet-and-travel.md)

[`Campaign`](#campaign) · [`CampaignDecision`](#campaigndecision) · [`CampaignOutcome`](#campaignoutcome) · [`CampaignReset`](#campaignreset) · [`ResetRequest`](#resetrequest) · [`GalaxyLayout`](#galaxylayout) · [`Maps`](#maps) · [`MapCanvas`](#mapcanvas) · [`Fleet`](#fleet) · [`FleetRepair`](#fleetrepair) · [`FlightKind`](#flightkind) · [`FlightRecord`](#flightrecord) · [`DroneNoteChange`](#dronenotechange) · [`Travel`](#travel) · [`TravelPlan`](#travelplan)

## Campaign

The active game save. Read on Unity's main thread.

```csharp
public static class Campaign
{
    public static int BestDays { get; }
    public static int DaysAlive { get; }
    public static GameEvent<Change<int>> DaysChanged { get; }
    public static DifficultyPreset Difficulty { get; }
    public static GameEvent<DroneUpgradeType> Discovered { get; }
    public static string EndReason { get; }
    public static GameEvent<CampaignDecision> Ended { get; }
    public static GameEvent<CampaignDecision> Evaluating { get; }
    public static int GalaxySeed { get; }
    // Null in training or before a universe has been generated.
    public static string Id { get; }
    public static DroneUpgradeType[] KnownUpgrades { get; }
    public static GameEvent<LocalPlayer> MapReady { get; }
    public static GameModeEnum Mode { get; }
    public static CampaignOutcome Outcome { get; }
    public static GameEvent<ResetRequest> ResetStarted { get; }
    public static GameEvent<ResetRequest> Resetting { get; }
    // Only API-seeded normal runs opt into deterministic galaxy and system seeds.
    public static bool Seeded { get; }
    public static GameEvent<LocalPlayer> Started { get; }
    public static GameEvent<Change<int>> ThreatChanged { get; }
    public static int ThreatLevel { get; }
    public static int UniverseDays { get; }
    public static int UniverseSeed { get; }

    // Successful native file loads, including newly created files.
    public static event Action<SaveEvent> Loaded;
    // Successful native save writes. Avoid triggering another save from this callback.
    public static event Action<SaveEvent> Saved;

    public static ActionResult Discover(DroneUpgradeType type);
    // Evaluate campaign rules now, in addition to the automatic map and travel checks.
    public static ActionResult Evaluate();
    public static ActionResult IncreaseThreat();
    public static bool Knows(DroneUpgradeType type);
    // Back up the profile, then use the game's reset and scene reload paths.
    public static ActionResult Reset(CampaignReset scope, int? seed = null);
    // Start a fresh seeded universe from the main menu. Never replaces an existing universe.
    public static ActionResult StartSeeded(int seed);
}
```

[CampaignProgress.cs](../../src/Gameplay/CampaignProgress.cs) · [CampaignRules.cs](../../src/Gameplay/CampaignRules.cs) · [ReplaySeeds.cs](../../src/Gameplay/ReplaySeeds.cs) · [Campaign.cs](../../src/Saves/Campaign.cs)

## CampaignDecision

```csharp
public sealed class CampaignDecision
{
    public CampaignDecision();

    public int Days { get; }
    public CampaignOutcome Outcome { get; }
    public string Reason { get; }

    public bool Conclude(CampaignOutcome outcome, string reason);
}
```

[CampaignProgress.cs](../../src/Gameplay/CampaignProgress.cs)

## CampaignOutcome

```csharp
public enum CampaignOutcome
{
    Active = 0,
    Victory = 1,
    Defeat = 2,
}
```

[CampaignProgress.cs](../../src/Gameplay/CampaignProgress.cs)

## CampaignReset

```csharp
public enum CampaignReset
{
    Player = 0,
    Galaxy = 1,
    Universe = 2,
}
```

[CampaignProgress.cs](../../src/Gameplay/CampaignProgress.cs)

## ResetRequest

```csharp
public sealed class ResetRequest : Cancellable
{
    public string Backup { get; }
    public CampaignReset Scope { get; }
    public int? Seed { get; }
}
```

[CampaignProgress.cs](../../src/Gameplay/CampaignProgress.cs)

## GalaxyLayout

Valid during Maps.Building, before the game creates its navigation nodes.

```csharp
public sealed class GalaxyLayout
{
    public Rect Bounds { get; }
    public string Name { get; }
    public int Seed { get; }
    public StarSystemInfo[] Systems { get; }

    public ActionResult AddSystem(string id, string name, Vector2 position,
        out StarSystemInfo created, int derelicts = 1, int stations = 0, int outposts = 0,
        int traders = 0, float min = 0.2f, float max = 0.6f);
}
```

[GalaxyLayout.cs](../../src/Gameplay/GalaxyLayout.cs)

## Maps

```csharp
public static class Maps
{
    public static GameEvent<GalaxyLayout> Building { get; }
    public static StarSystemInfo CurrentSystem { get; }
    public static GameEvent<MapCanvas> Drawing { get; }
    public static UniverseNode[] Galaxies { get; }
    public static UniverseNode Galaxy { get; }
    public static DungeonInfo[] Locations { get; }
    public static string Note { get; }
    public static DungeonInfo SelectedShip { get; }
    public static StarSystemInfo SelectedSystem { get; }
    public static StarSystemInfo[] Systems { get; }
    public static UniverseMapManager Universe { get; }
    public static GalaxyMapState View { get; }
    public static GameEvent<Change<GalaxyMapState>> ViewChanged { get; }
    public static int[] VisitHistory { get; }

    public static UniverseNode[] Constellation(UniverseNode galaxy);
    public static UniverseNode GateDestination(StarSystemInfo system);
    public static UniverseNode.ConnectionEdge[] Links(UniverseNode galaxy);
    public static ScreenMarker Mark(ModContext mod, object location, string label,
        Texture icon = null);
    public static ActionResult Preview(StarSystemInfo system);
    public static ActionResult Select(DungeonInfo ship);
    public static ActionResult Select(StarSystemInfo system);
    public static ActionResult SetNote(string text);
    public static ActionResult SwitchTo(GalaxyMapState view);
    public static int? SystemSeed(StarSystemInfo system);
}
```

[Maps.cs](../../src/Gameplay/Maps.cs) · [ScreenMarker.cs](../../src/UI/ScreenMarker.cs)

## MapCanvas

Draw IMGUI icons and labels during Maps.Drawing, using top-left screen coordinates.

```csharp
public sealed class MapCanvas
{
    public GalaxyMapState View { get; }

    public bool Pin(object location, string label, Color tint, Texture icon = null);
    public bool Project(object location, out Vector2 screen);
}
```

[MapCanvas.cs](../../src/UI/MapCanvas.cs)

## Fleet

```csharp
public static class Fleet
{
    public static IDrone[] Members { get; }
    public static GameEvent<DroneNoteChange> NoteChanged { get; }
    public static GameEvent<FlightRecord> Recorded { get; }

    public static IDrone Find(int droneId);
    public static FlightRecord[] History(int? droneId = null);
    public static string Note(int droneId);
    // Null or empty removes the campaign note. Names and numbers can change independently.
    public static ActionResult SetNote(int droneId, string text);
}
```

[Fleet.cs](../../src/Gameplay/Fleet.cs)

## FleetRepair

```csharp
public sealed class FleetRepair : Cancellable
{
    public int Days { get; set; }
}
```

[Travel.cs](../../src/Gameplay/Travel.cs)

## FlightKind

```csharp
public enum FlightKind
{
    Mission = 0,
    Travel = 1,
}
```

[Fleet.cs](../../src/Gameplay/Fleet.cs)

## FlightRecord

```csharp
public sealed class FlightRecord
{
    public int Day { get; }
    public int DaysTraveled { get; }
    public int[] DroneIds { get; }
    public FlightKind Kind { get; }
    public string MissionId { get; }
    public float MissionSeconds { get; }
    public MissionOutcome? Outcome { get; }
    public int ScrapCollected { get; }
    public int ShipId { get; }
    public string ShipName { get; }
    public int SystemId { get; }
    public string SystemName { get; }

    public bool Includes(int droneId);
}
```

[Fleet.cs](../../src/Gameplay/Fleet.cs)

## DroneNoteChange

```csharp
public sealed class DroneNoteChange
{
    public string After { get; }
    public string Before { get; }
    public int DroneId { get; }
}
```

[Fleet.cs](../../src/Gameplay/Fleet.cs)

## Travel

```csharp
public static class Travel
{
    public static GameEvent<TravelPlan> Arrived { get; }
    public static GameEvent<TravelPlan> Departed { get; }
    public static GameEvent<TravelPlan> Departing { get; }
    public static TravelPlan InTransit { get; }
    public static GameEvent<TravelPlan> Interrupted { get; }
    public static bool IsMoving { get; }
    public static GameEvent<FleetRepair> Repairing { get; }

    public static ActionResult Jump(StarSystemInfo system);
    public static ActionResult Recharge();
    public static ActionResult Repair(int days);
    // Open the native gate flow. The game asks the player to choose and confirm a destination.
    public static ActionResult RequestGate();
    public static TravelPlan[] Routes(bool systems, bool reachableOnly = false);
    public static ActionResult Visit(DungeonInfo ship);
}
```

[Travel.cs](../../src/Gameplay/Travel.cs) · [TravelHooks.cs](../../src/Gameplay/TravelHooks.cs)

## TravelPlan

```csharp
public sealed class TravelPlan : Cancellable
{
    public int Days { get; set; }
    public int DaysSpent { get; }
    public DungeonInfo Destination { get; }
    public int Distance { get; }
    public int ElapsedDays { get; }
    public DungeonInfo FromShip { get; }
    public StarSystemInfo FromSystem { get; }
    public int Fuel { get; }
    public int FuelSpent { get; }
    public bool IsGateLink { get; }
    public bool IsSystemJump { get; }
    public bool Reachable { get; }
    public StarSystemInfo System { get; }
}
```

[Travel.cs](../../src/Gameplay/Travel.cs)
