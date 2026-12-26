# Mission events and snapshots

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Check what you'll leave behind](../mission-control.md) · [Send a drone back to the boarding ship](../drone-control.md)

[`Mission`](#mission) · [`MissionSnapshot`](#missionsnapshot) · [`DroneInfo`](#droneinfo) · [`RoomInfo`](#roominfo) · [`DroneRoomChange`](#droneroomchange) · [`MissionControl`](#missioncontrol) · [`MissionSummary`](#missionsummary) · [`MissionOutcome`](#missionoutcome) · [`ExitRequest`](#exitrequest)

## Mission

Read mission state and subscribe to changes on Unity's main thread.

```csharp
public static class Mission
{
    // Read on the main thread. Null outside a loaded mission.
    public static MissionSnapshot Current { get; }
    // Unique to this mission attempt. Null between missions.
    public static string Id { get; }

    public static event Action<DroneRoomChange> DroneRoomChanged;
    public static event Action<MissionSnapshot> Loaded;
    public static event Action<MissionSnapshot> Started;
    public static event Action<MissionSnapshot> Unloaded;
}
```

[Mission.cs](../../src/Missions/Mission.cs)

## MissionSnapshot

A point-in-time copy. Safe to retain after the mission unloads.

```csharp
public sealed class MissionSnapshot
{
    public string CampaignId { get; }
    public ReadOnlyCollection<DroneInfo> Drones { get; }
    public float ElapsedSeconds { get; }
    public bool HasStarted { get; }
    public string Id { get; }
    public bool IsExiting { get; }
    public ReadOnlyCollection<RoomInfo> Rooms { get; }
    public DroneInfo SelectedDrone { get; }

    // Find a fleet drone by its in-game number. Returns null if absent.
    public DroneInfo GetDrone(int number);
    public DroneInfo GetDroneById(int persistentId);
    // Look up a room label such as r2, ignoring case. Returns null if absent.
    public RoomInfo GetRoom(string label);
    // Find the room recorded by a drone sample, including either side of a room change. Returns
    // null in transit, across mission attempts or if the room is absent from this snapshot.
    public RoomInfo GetRoomFor(DroneInfo drone);
}
```

[MissionSnapshot.cs](../../src/Missions/MissionSnapshot.cs)

## DroneInfo

```csharp
public sealed class DroneInfo
{
    public float Health { get; }
    public bool IsDead { get; }
    public bool IsDisabled { get; }
    public float MaxHealth { get; }
    public string MissionId { get; }
    public string Name { get; }
    public int Number { get; }
    // Native campaign fleet ID. A nonpositive value has no persistent identity.
    public int PersistentId { get; }
    public string RoomLabel { get; }
}
```

[DroneInfo.cs](../../src/Drones/DroneInfo.cs)

## RoomInfo

```csharp
public sealed class RoomInfo
{
    public bool IsBoardingVessel { get; }
    public bool IsDiscovered { get; }
    public bool IsExplored { get; }
    public bool IsFlagged { get; }
    public bool IsPowered { get; }
    public string Label { get; }
    public string MissionId { get; }
    public bool MotionBroken { get; }
    public bool ScannerBroken { get; }
}
```

[RoomInfo.cs](../../src/Rooms/RoomInfo.cs)

## DroneRoomChange

```csharp
public sealed class DroneRoomChange
{
    public DroneInfo After { get; }
    public DroneInfo Before { get; }
}
```

[DroneRoomChange.cs](../../src/Drones/DroneRoomChange.cs)

## MissionControl

```csharp
public static class MissionControl
{
    public static GameEvent<MissionSummary> Completed { get; }
    public static GameEvent<ExitRequest> ExitRequested { get; }
    public static GameEvent<MissionSummary> Exiting { get; }
    // Cancel generation to display a briefing supplied by the host. When rebuilding an already
    // running mission, call CompleteBriefing instead of displaying another log.
    public static GameEvent<Cancellable> GeneratingBriefing { get; }
    public static bool IsPaused { get; }
    public static MissionSummary Last { get; }
    public static string Scene { get; }
    public static float Seconds { get; }
    public static float Speed { get; }

    // Return to the main menu without requesting salvage.
    public static ActionResult Abort(string reason = null);
    // Finish the opening overlay after skipping log generation. Refuses visible logs and unrelated
    // menus.
    public static ActionResult CompleteBriefing();
    // Run the game's exit command with warnings and confirmation prompts intact.
    public static ActionResult Extract();
    public static ActionResult Pause();
    // Preview potential losses and cargo changes without starting an exit.
    public static MissionSummary Preview();
    // Reload this mission scene. Existing campaign writes are retained.
    public static ActionResult Restart();
    public static ActionResult Resume();
    public static ActionResult SetSpeed(float multiplier);
    public static ActionResult SetTimer(float seconds);
    public static ActionResult Start(bool viaTransporter = false);
}
```

[MissionControl.cs](../../src/Gameplay/MissionControl.cs)

## MissionSummary

Detached from Unity. Suitable for reading after a scene change.

```csharp
public sealed class MissionSummary
{
    public string[] AbandonedEquipment { get; }
    public string CampaignId { get; }
    public int CargoChange { get; }
    public string[] Changes { get; }
    public int JumpCollected { get; }
    public string MissionId { get; }
    public MissionOutcome Outcome { get; }
    public int PropulsionCollected { get; }
    public string Reason { get; }
    public string Scene { get; }
    public int ScrapCollected { get; }
    public float Seconds { get; }
    public int ShipId { get; }
    public string ShipName { get; }
    public int[] StrandedDroneIds { get; }

    public int Change(Supply resource);
}
```

[MissionSummary.cs](../../src/Gameplay/MissionSummary.cs)

## MissionOutcome

```csharp
public enum MissionOutcome
{
    Active = 0,
    Extracted = 1,
    Commandeered = 2,
    Defeated = 3,
    Aborted = 4,
    Restarted = 5,
    Interrupted = 6,
}
```

[MissionControl.cs](../../src/Gameplay/MissionControl.cs)

## ExitRequest

```csharp
public sealed class ExitRequest : Cancellable
{
    public MissionSummary Preview { get; }
}
```

[MissionControl.cs](../../src/Gameplay/MissionControl.cs)
