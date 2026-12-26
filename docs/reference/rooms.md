# Rooms, doors and docking

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Inspect rooms and operate doors](../rooms-and-doors.md)

[`RoomHandle`](#roomhandle) · [`PowerInletHandle`](#powerinlethandle) · [`RoomField`](#roomfield) · [`RoomChange`](#roomchange) · [`DoorHandle`](#doorhandle) · [`DoorStatus`](#doorstatus) · [`DoorChange`](#doorchange) · [`NativeSignal`](#nativesignal)

## RoomHandle

```csharp
public sealed class RoomHandle : MissionObject<Room>
{
    public RoomHandle[] Adjacent { get; }
    public Bounds Bounds { get; }
    public Vector3 Center { get; }
    public Corridor[] Corridors { get; }
    public DeviceHandle[] Devices { get; }
    public DoorHandle[] Doors { get; }
    public BaseEnemy[] Enemies { get; }
    public EnemyHandle[] EnemyHandles { get; }
    public RoomHazard HazardsNow { get; }
    public PowerInletHandle Inlet { get; }
    public bool IsBoardingVessel { get; }
    public bool IsContaminated { get; }
    public bool IsDiscovered { get; }
    public bool IsExplored { get; }
    public bool IsFlagged { get; }
    public bool IsOnSchematic { get; }
    public bool IsPowered { get; }
    public bool IsPunctured { get; }
    public bool IsScanned { get; }
    public bool IsVacuum { get; }
    public bool IsVisible { get; }
    public RoomItem[] Items { get; }
    public string Label { get; }
    public MotionReading Motion { get; }
    public bool MotionBroken { get; }
    public DroneHandle[] Occupants { get; }
    public PowerInletHandle[] PossibleSources { get; }
    public bool RadiationContained { get; }
    public float RadiationFactor { get; }
    public bool ScannerBroken { get; }
    public PowerInletHandle[] Sources { get; }
    public VentHandle[] Vents { get; }
    public Waypoint[] Waypoints { get; }

    public ActionResult Contain();
    public ActionResult Decontaminate();
    public ActionResult Discover();
    // An impact can eject the room contents, destroy devices and expose connected rooms.
    public ActionResult Impact(string reason, int breakChance = 50, int openChance = 25,
        int radiationOnlyChance = 0);
    public T[] ItemsOfType<T>() where T : RoomItem;
    public ActionResult Radiate(string reason, float factor = 1);
    public ActionResult Relabel(int number);
    public ActionResult Scan(bool useLocalScanner = true);
    public ActionResult SealBreach(bool immediately = false);
    public ActionResult SetExplored(bool explored);
    // Set the schematic flag. Repeating the same value leaves the flag and label alone.
    public ActionResult SetFlagged(bool flagged);
    // Direct room override. Use the inlet for a persistent routing change.
    public ActionResult SetPower(bool powered);
    public ActionResult SetSensorOutage(bool scannerBroken, bool motionBroken);
    public ActionResult SetVisible(bool visible);
    public RoomInfo Snapshot();
    public ActionResult Vent(DoorHandle airlock);
}
```

[Devices.cs](../../src/Gameplay/Devices.cs) · [DoorControl.cs](../../src/Gameplay/DoorControl.cs) · [DroneAbilities.cs](../../src/Gameplay/DroneAbilities.cs) · [Enemies.cs](../../src/Gameplay/Enemies.cs) · [Hazards.cs](../../src/Gameplay/Hazards.cs) · [RoomControl.cs](../../src/Gameplay/RoomControl.cs) · [Vents.cs](../../src/Gameplay/Vents.cs) · [World.cs](../../src/Gameplay/World.cs)

## PowerInletHandle

```csharp
public sealed class PowerInletHandle : MissionObject<DungeonPowerInlet>
{
    // Native Power Manager capacity, including the room that contains the inlet.
    public int Capacity { get; }
    public RoomHandle[] Connections { get; }
    public bool IsPowered { get; }
    public int PoweredCount { get; }
    public RoomHandle Room { get; }

    public ActionResult Route(RoomHandle room, bool connected);
    public ActionResult SetPower(bool powered);
}
```

[RoomControl.cs](../../src/Gameplay/RoomControl.cs)

## RoomField

```csharp
public enum RoomField
{
    Discovered = 0,
    Explored = 1,
    Powered = 2,
    Scanned = 3,
    Visible = 4,
    OnSchematic = 5,
    Depressurized = 6,
    Punctured = 7,
    Irradiated = 8,
    RadiationSpreading = 9,
    RadiationVenting = 10,
    Decontaminating = 11,
    Flagged = 12,
}
```

[RoomEvents.cs](../../src/Gameplay/RoomEvents.cs)

## RoomChange

```csharp
public sealed class RoomChange
{
    public bool After { get; }
    public bool Before { get; }
    public RoomField Field { get; }
    public RoomHandle Room { get; }
}
```

[RoomEvents.cs](../../src/Gameplay/RoomEvents.cs)

## DoorHandle

```csharp
public sealed class DoorHandle : MissionObject<Door>
{
    public Corridor Corridor { get; }
    public bool ExposesVacuum { get; }
    public float Health { get; }
    public bool IsAirlock { get; }
    public bool IsDisconnected { get; }
    public bool IsDocked { get; }
    public bool IsObstructed { get; }
    public bool IsPartial { get; }
    public bool IsPowered { get; }
    public bool IsStunned { get; }
    public bool IsWelded { get; }
    public string Label { get; }
    public float MaxHealth { get; }
    public Vector3 Position { get; }
    public RoomHandle[] Rooms { get; }
    public DoorState State { get; }

    public ActionResult CancelSealFailure();
    public ActionResult Close();
    public ActionResult Damage(float amount, DamageType type = DamageType.Physical,
        bool allowVacuum = false);
    public ActionResult Disconnect();
    // Ask the game to move the boarding ship. A blocked departure requires explicit confirmation.
    public ActionResult Dock(bool confirmBlockedDeparture = false);
    public ActionResult FailSeal(float delaySeconds, bool allowVacuum = false);
    // Move the panels partway for a short time without changing the logical seal.
    public ActionResult MovePartway(float seconds);
    public ActionResult Open(bool allowVacuum = false);
    public ActionResult Pry(bool allowVacuum = false);
    public ActionResult Reconnect();
    public ActionResult Repair(float amount);
    public ActionResult SetPower(bool powered);
    public ActionResult Stun(float seconds);
    public ActionResult Weld();
}
```

[Docking.cs](../../src/Gameplay/Docking.cs) · [DoorControl.cs](../../src/Gameplay/DoorControl.cs)

## DoorStatus

```csharp
public sealed class DoorStatus
{
    public bool Disconnected { get; }
    public float Health { get; }
    public bool Partial { get; }
    public bool Powered { get; }
    public bool SealFailing { get; }
    public DoorState State { get; }
    public bool Stunned { get; }
    public bool Welded { get; }
}
```

[DoorEvents.cs](../../src/Gameplay/DoorEvents.cs)

## DoorChange

```csharp
public sealed class DoorChange
{
    public DoorStatus After { get; }
    public DoorStatus Before { get; }
    public DoorHandle Door { get; }
}
```

[DoorEvents.cs](../../src/Gameplay/DoorEvents.cs)

## NativeSignal

```csharp
public sealed class NativeSignal
{
    public EventArgs Arguments { get; }
    public object Data { get; }
    public object Sender { get; }
    public GeneralEventType Type { get; }
}
```

[Docking.cs](../../src/Gameplay/Docking.cs)
