# Multiplayer and mission recovery

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Build a multiplayer integration](../multiplayer.md)

[`Multiplayer`](#multiplayer) · [`MultiplayerRole`](#multiplayerrole) · [`MultiplayerMod`](#multiplayermod) · [`Simulation`](#simulation) · [`SimulationSystem`](#simulationsystem) · [`SteeringInput`](#steeringinput) · [`Determinism`](#determinism) · [`SessionProfile`](#sessionprofile) · [`MissionEntities`](#missionentities) · [`EntityKind`](#entitykind) · [`EntityKey`](#entitykey) · [`MissionCheckpoint`](#missioncheckpoint) · [`CheckpointParts`](#checkpointparts) · [`CampaignContent`](#campaigncontent) · [`RouteQueue`](#routequeue) · [`NativeActions`](#nativeactions) · [`NavigationAction`](#navigationaction) · [`NavigationRequest`](#navigationrequest) · [`FleetOperation`](#fleetoperation) · [`FleetEditRequest`](#fleeteditrequest) · [`TerminalOutput`](#terminaloutput) · [`PresentationEvents`](#presentationevents) · [`SoundRequest`](#soundrequest) · [`RoomExplosion`](#roomexplosion) · [`ProjectileLaunch`](#projectilelaunch)

## Multiplayer

Transport-independent mod declarations and bounded, opt-in state exchange on the game thread.

```csharp
public static class Multiplayer
{
    public const int MaxPluginBytes = 65536;
    public const int MaxStateBytes = 131072;

    public static MultiplayerMod[] Registered { get; }

    public static byte[] CaptureState();
    public static MultiplayerMod Find(string id);
    // Check the complete plugin set and every payload before returning a one-use apply action. If a
    // callback fails during application, restore previous plugin state in reverse order.
    public static Action PrepareState(byte[] data);
    // Register once per mod. For state sync supply a positive schema version and both callbacks.
    // Prepare must validate without changing the game and return an assignment that can be
    // repeated. Do not send secrets or deserialize objects supplied by a peer.
    public static IDisposable Register(ModContext owner,
        MultiplayerRole role = MultiplayerRole.Gameplay, Func<string> configuration = null,
        int stateVersion = 0, Func<byte[]> capture = null, Func<byte[], Action> prepare = null);
}
```

[Multiplayer.cs](../../src/Core/Multiplayer.cs)

## MultiplayerRole

```csharp
public enum MultiplayerRole
{
    Gameplay = 0,
    Interface = 1,
    Cosmetic = 2,
}
```

[Multiplayer.cs](../../src/Core/Multiplayer.cs)

## MultiplayerMod

A plugin's explicit multiplayer policy. Undeclared plugins should be matched as gameplay mods.

```csharp
public sealed class MultiplayerMod
{
    // Digest of the opt-in compatibility string and state schema. No settings are read
    // automatically.
    public string ConfigurationHash { get; }
    public string Id { get; }
    public MultiplayerRole Role { get; }
    public int StateVersion { get; }
    public Version Version { get; }
}
```

[Multiplayer.cs](../../src/Core/Multiplayer.cs)

## Simulation

Exclusive, mod-owned control of the mission and the map equipment clock. Authority can change between frames.

```csharp
public static class Simulation
{
    public static string Controller { get; }
    public static bool Faulted { get; }
    public static SimulationSystem Suspended { get; }

    // Register from Start. Return a mask of systems that should not advance. Callbacks run inside
    // native updates and should only read state. Dispose to restore ordinary play.
    public static IDisposable Control(ModContext mod, Func<SimulationSystem> suspended,
        Func<Drone, SteeringInput> steering = null);
}
```

[Simulation.cs](../../src/Simulation/Simulation.cs)

## SimulationSystem

Independently suspend simulation work while menus, rendering and local input keep updating.

```csharp
[Flags]
public enum SimulationSystem
{
    None = 0,
    Enemies = 1,
    Navigation = 2,
    Hazards = 4,
    Environment = 8,
    Doors = 16,
    Equipment = 32,
    Combat = 64,
    Projectiles = 128,
    Devices = 256,
    Boarding = 512,
    Scenarios = 1024,
    All = 2047,
}
```

[Simulation.cs](../../src/Simulation/Simulation.cs)

## SteeringInput

Native leaves steering to the game. Manual accepts direction bits, including no buttons for braking. Blocked disables manual input. Predict permits a local brain update while navigation is suspended.

```csharp
[Flags]
public enum SteeringInput
{
    Native = 0,
    Forward = 1,
    Reverse = 2,
    Left = 4,
    Right = 8,
    Manual = 16,
    Blocked = 32,
    Predict = 64,
}
```

[Simulation.cs](../../src/Simulation/Simulation.cs)

## Determinism

Opt into repeatable normal-campaign generation on the same game and mod versions. Use Campaign.StartSeeded with the same seed for a new campaign. Simulation still needs an authority.

```csharp
public static class Determinism
{
    public static int? Seed { get; }

    public static IDisposable Begin(ModContext mod, int seed);
}
```

[Determinism.cs](../../src/Simulation/Determinism.cs)

## SessionProfile

Temporarily open a local, persistent campaign slot from the main menu. The slot is retained for resumption. Return to the original profile before the main menu reads statistics and history.

```csharp
public sealed class SessionProfile : IDisposable
{
    public static GameEvent<Change<string>> Changed { get; }
    public static SessionProfile Current { get; }
    public string Directory { get; }
    public bool IsActive { get; }
    public string OwnerId { get; }
    public Guid Slot { get; }

    // Close at the main menu. In play the slot stays isolated until the main menu returns.
    public void Dispose();
    // Use a local group of letters, digits, hyphens or underscores and a nonempty, locally chosen
    // GUID.
    public static SessionProfile Open(ModContext owner, string group, Guid slot);
}
```

[SessionProfile.cs](../../src/Runtime/SessionProfile.cs)

## MissionEntities

Stable layout slots and authority-assigned identities. Bind replicas after creating them, before resolving cross-references. All bindings expire on scene exit.

```csharp
public static class MissionEntities
{
    // Replace a transient object's local binding with its authority's number. Layout slots are
    // immutable.
    public static void Bind(EntityKey key, Object replica);
    // Returns null for an unsupported, destroyed or inactive object. Drone numbers match fleet and
    // salvage slots. Enemy IDs prefer the native ID until a replica is explicitly bound.
    public static EntityKey Identify(Object native);
    public static Object Resolve(EntityKey key);
}
```

[MissionEntities.cs](../../src/Simulation/MissionEntities.cs)

## EntityKind

```csharp
public enum EntityKind
{
    Room = 0,
    Corridor = 1,
    Door = 2,
    Drone = 3,
    Device = 4,
    Enemy = 5,
    Deployable = 6,
    Loot = 7,
    Projectile = 8,
    ShipUpgrade = 9,
}
```

[MissionEntities.cs](../../src/Simulation/MissionEntities.cs)

## EntityKey

One positive, kind-specific number within a mission. Never a Unity instance ID.

```csharp
public sealed class EntityKey : IEquatable<EntityKey>
{
    public EntityKey(EntityKind kind, int number);

    public EntityKind Kind { get; }
    public int Number { get; }

    public bool Equals(EntityKey other);
    public override bool Equals(object obj);
    public override int GetHashCode();
    public override string ToString();
}
```

[MissionEntities.cs](../../src/Simulation/MissionEntities.cs)

## MissionCheckpoint

Versioned mission data. The envelope contains no native objects, type names to instantiate, callbacks or commands. FromBytes checks the framing. Prepare checks the contents against a live mission.

```csharp
public sealed class MissionCheckpoint
{
    // Original format supported by 1.1 plugins. Compilers inline this constant.
    public const int FormatVersion = 1;
    public const int MaxBytes = 4194304;

    // Actual format of this checkpoint, including frames received from an older peer.
    public int DataVersion { get; }
    public int Galaxy { get; }
    // Highest supported format at runtime. Advertise this value when negotiating with peers.
    public static int LatestFormatVersion { get; }
    public CheckpointParts Parts { get; }
    public static bool Restoring { get; }
    public int ShipId { get; }
    public int SystemId { get; }
    public int UniverseSeed { get; }

    public static MissionCheckpoint Capture(CheckpointParts parts = CheckpointParts.All);
    // Capture using a format supported by both peers. Pass the receiver's highest supported
    // version. A format 1 transfer omits the extended ship, drone and equipment state.
    public static MissionCheckpoint CaptureForPeer(CheckpointParts parts, int peerVersion);
    // Append the same bytes as Capture(parts).ToBytes() to a writer at the end of a MemoryStream.
    // Returns the byte count and leaves the writer open.
    public static int CaptureTo(BinaryWriter writer, CheckpointParts parts = CheckpointParts.All);
    public static MissionCheckpoint FromBytes(byte[] bytes);
    // Resolve live references and validate all selected data before changing any game state. None
    // selects every captured section. Invoke the returned action once, in the same frame. Reconcile
    // dynamic actors and equipment before preparing a checkpoint on a new instance.
    public Action Prepare(CheckpointParts parts = CheckpointParts.None);
    public ActionResult Restore(CheckpointParts parts = CheckpointParts.None);
    public byte[] ToBytes();
}
```

[CheckpointData.cs](../../src/Core/CheckpointData.cs) · [MissionCheckpoint.cs](../../src/Simulation/MissionCheckpoint.cs)

## CheckpointParts

```csharp
[Flags]
public enum CheckpointParts
{
    None = 0,
    Clock = 1,
    Environment = 2,
    Drones = 4,
    Routes = 8,
    Equipment = 16,
    Enemies = 32,
    Projectiles = 64,
    Events = 128,
    Random = 256,
    Timers = 512,
    Mods = 1024,
    All = 2047,
}
```

[CheckpointData.cs](../../src/Core/CheckpointData.cs)

## CampaignContent

Shared equipment, story progress and session cargo. Only a temporary session profile can accept incoming content.

```csharp
public static class CampaignContent
{
    public const int MaxBytes = 524288;

    public static byte[] Capture();
    public static byte[] CaptureClocks();
    // Refresh the player inventory rebuilt from a fleet snapshot on the session map. Keep its
    // current capacity without issuing a gameplay resize action.
    public static void RefreshCargo();
    // Replace the public inventory and story fields without replaying rewards. Returns true when
    // story progress changed. Persist the inventory on host promotion.
    public static bool Restore(byte[] content, bool persistInventory = false);
    // Apply the frequent active and cooldown clock update separately from campaign history.
    public static void RestoreClocks(byte[] clocks, bool persistInventory = false);
}
```

[CampaignContent.cs](../../src/Simulation/CampaignContent.cs)

## RouteQueue

The remaining DuskersAPI route, starting with the active leg. WaitingSince uses mission seconds or -1 when no door wait is in progress. Reached means the next tick should advance the queue.

```csharp
public sealed class RouteQueue
{
    public RouteQueue(RouteStop[] stops, bool reached, float waitingSince);

    public bool Reached { get; }
    public RouteStop[] Stops { get; }
    public float WaitingSince { get; }
}
```

[RouteCheckpoint.cs](../../src/Simulation/RouteCheckpoint.cs)

## NativeActions

```csharp
public static class NativeActions
{
    public static GameEvent<FleetEditRequest> EditingFleet { get; }
    public static GameEvent<NavigationRequest> Navigating { get; }
}
```

[NativeActions.cs](../../src/Gameplay/NativeActions.cs)

## NavigationAction

```csharp
public enum NavigationAction
{
    BoardOrTravel = 0,
    ExecuteBoardOrTravel = 1,
    Ready = 2,
    Launch = 3,
    Board = 4,
    ConfirmBoard = 5,
    TravelToShip = 6,
    TravelToSystem = 7,
    Jump = 8,
    ConfirmJump = 9,
    ExternalJump = 10,
    Cancel = 11,
    PreviousPreset = 12,
    NextPreset = 13,
    Reset = 14,
    FullReset = 15,
    JumpToGalaxy = 16,
    BeginTravel = 17,
    JumpToNode = 18,
    ViewGalaxy = 19,
    StartMission = 20,
    LeaveMission = 21,
    BeginExit = 22,
    SelectShip = 23,
    SelectSystem = 24,
    SetMapState = 25,
    ShowSystem = 26,
    DroneUpgrades = 27,
    ShipUpgrades = 28,
    Modifications = 29,
    SelectViewNode = 30,
    SelectTravelNode = 31,
    MoveToNode = 32,
}
```

[NativeActions.cs](../../src/Gameplay/NativeActions.cs)

## NavigationRequest

Native menu, command or API navigation. One input can cross several cancellable boundaries. Ready precedes boarding checks. Launch runs after approval and before scenario selection.

```csharp
public sealed class NavigationRequest : Cancellable
{
    public NavigationAction Action { get; }
    public object[] Arguments { get; }
    public bool IsSelection { get; }
    public object Source { get; }

    // Accept an approved launch but hold the native transition for a synchronization barrier. The
    // callback runs only if every listener agrees. Call Boarding.Ready again when the crew is
    // ready.
    public void DeferLaunch(Action accepted);
}
```

[NativeActions.cs](../../src/Gameplay/NativeActions.cs)

## FleetOperation

```csharp
public enum FleetOperation
{
    Visibility = 0,
    Swap = 1,
    Rename = 2,
    Equip = 3,
    Unequip = 4,
    InstallShipUpgrade = 5,
    RemoveShipUpgrade = 6,
    ExecuteQueue = 7,
}
```

[NativeActions.cs](../../src/Gameplay/NativeActions.cs)

## FleetEditRequest

Native fleet edit before it mutates the campaign. Drone slots are one-based. Zero means no slot.

```csharp
public sealed class FleetEditRequest : Cancellable
{
    public bool Accepted { get; }
    public bool Confirmed { get; }
    public object Item { get; }
    public string Name { get; }
    public FleetOperation Operation { get; }
    public int OtherSlot { get; }
    public UIModItem[] Queue { get; }
    public int Slot { get; }
    public bool Visible { get; }

    // Replace execution of the native modification queue and supply its return value.
    public void HandleQueue(bool success);
}
```

[NativeActions.cs](../../src/Gameplay/NativeActions.cs)

## TerminalOutput

One native message before display, including messages emitted by command handlers. A banner and its automatic console echo are a single output.

```csharp
public sealed class TerminalOutput : Cancellable
{
    public bool DuringCommand { get; }
    public SystemMessageImageType Icon { get; }
    public bool IsBanner { get; }
    public ConsoleMessageType Severity { get; }
    public string Text { get; }
}
```

[TerminalOutput.cs](../../src/UI/TerminalOutput.cs)

## PresentationEvents

```csharp
public static class PresentationEvents
{
    public static GameEvent<RoomExplosion> Exploding { get; }
    public static GameEvent<SoundRequest> Playing { get; }
}
```

[Presentation.cs](../../src/Gameplay/Presentation.cs)

## SoundRequest

```csharp
public sealed class SoundRequest : Cancellable
{
    public Vector3 Position { get; }
    public bool Positional { get; }
    public bool SingleInstance { get; }
    public GameAudio.SoundEnum Sound { get; }
    public GameObject Source { get; }
    public float Volume { get; }
}
```

[Presentation.cs](../../src/Gameplay/Presentation.cs)

## RoomExplosion

Runs before the damage roll. Cancelling skips the entire room explosion, including damage.

```csharp
public sealed class RoomExplosion : Cancellable
{
    public float Damage { get; }
    public Vector3 Origin { get; }
    public Room Room { get; }
    public DamageType Type { get; }
}
```

[Presentation.cs](../../src/Gameplay/Presentation.cs)

## ProjectileLaunch

Native projectile after launch. Capture its data immediately, as the object is pooled.

```csharp
public sealed class ProjectileLaunch
{
    public int Accuracy { get; }
    public float Damage { get; }
    public DamageType DamageType { get; }
    public bool Instant { get; }
    public Projectile Projectile { get; }
    public ICombatTarget Source { get; }
    public float Speed { get; }
    public ICombatTarget Target { get; }
    public ProjectileTypeEnum Type { get; }
}
```

[Presentation.cs](../../src/Gameplay/Presentation.cs)
