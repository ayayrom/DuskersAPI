# Live drones and navigation

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Send a drone back to the boarding ship](../drone-control.md)

[`World`](#world) · [`MissionObject`](#missionobject) · [`DroneHandle`](#dronehandle) · [`DroneTransition`](#dronetransition) · [`DroneUpgradeChange`](#droneupgradechange) · [`DroneSlotChange`](#droneslotchange) · [`DroneOrder`](#droneorder) · [`DroneOrderKind`](#droneorderkind) · [`DroneOrderResult`](#droneorderresult) · [`Navigation`](#navigation) · [`RouteStop`](#routestop) · [`RouteCost`](#routecost) · [`DroneCollision`](#dronecollision)

## World

```csharp
public static class World
{
    public static RoomHandle BoardingRoom { get; }
    public static GameEvent<DoorHandle> Docked { get; }
    public static DoorHandle DockedAirlock { get; }
    public static GameEvent<DoorChange> DoorChanged { get; }
    public static DoorHandle[] Doors { get; }
    public static GameEvent<DroneHandle> DroneArrived { get; }
    public static GameEvent<DroneHandle> DroneDown { get; }
    public static GameEvent<DroneTransition> DroneMoved { get; }
    public static GameEvent<DroneHandle> DroneRecovered { get; }
    public static GameEvent<DroneHandle> DroneRepaired { get; }
    public static GameEvent<DroneHandle> DroneRevived { get; }
    public static GameEvent<DroneSlotChange> DroneSlotChanged { get; }
    public static GameEvent<DroneUpgradeChange> DroneUpgradeChanged { get; }
    public static DroneHandle[] Drones { get; }
    public static bool IsLoaded { get; }
    public static GameEvent<RoomChange> RoomChanged { get; }
    public static RoomHandle[] Rooms { get; }
    public static DroneHandle[] SalvageDrones { get; }
    public static DroneHandle SelectedDrone { get; }
    public static GameEvent<Change<DroneHandle>> SelectionChanged { get; }
    public static GameEvent<NativeSignal> Signal { get; }
    // Known, free tow targets, including disabled drones and loose ship upgrades. The tow upgrade
    // still checks the selected drone's reach and ability to move.
    public static ITowItem[] TowTargets { get; }
    public static GameEvent<DoorHandle> Undocking { get; }
    public static GameEvent<DoorHandle> VacuumWarning { get; }

    public static ActionResult ClearRoomFlags();
    public static DoorHandle FindDoor(string label);
    public static DroneHandle FindDrone(int number);
    public static DroneHandle FindDroneById(int persistentId);
    public static RoomHandle FindRoom(string label);
    public static DroneHandle Resolve(DroneInfo snapshot);
    public static RoomHandle Resolve(RoomInfo snapshot);
    public static RoomHandle RoomAt(Vector2 position);
    public static ActionResult SpawnSalvage(RoomHandle room, bool repairable,
        out DroneHandle created);
}
```

[Docking.cs](../../src/Gameplay/Docking.cs) · [DoorControl.cs](../../src/Gameplay/DoorControl.cs) · [DroneControl.cs](../../src/Gameplay/DroneControl.cs) · [DroneEvents.cs](../../src/Gameplay/DroneEvents.cs) · [DroneNavigation.cs](../../src/Gameplay/DroneNavigation.cs) · [DroneUpgrades.cs](../../src/Gameplay/DroneUpgrades.cs) · [RoomControl.cs](../../src/Gameplay/RoomControl.cs) · [RoomEvents.cs](../../src/Gameplay/RoomEvents.cs) · [World.cs](../../src/Gameplay/World.cs)

## MissionObject

A live Unity object from one specific mission. Access on the main thread.

```csharp
public abstract class MissionObject<T> where T : UnityEngine.Object
{
    public int InstanceId { get; }
    public bool IsCurrent { get; }
    public EntityKey Key { get; }
    public string MissionId { get; }
    // Advanced access. Never cache this object across scene changes.
    public T Native { get; }
}
```

[World.cs](../../src/Gameplay/World.cs)

## DroneHandle

```csharp
public sealed class DroneHandle : MissionObject<Drone>
{
    public bool BeingPulled { get; }
    public int Bullets { get; }
    public int DaysDisabled { get; }
    public BaseDroneUpgrade[] Equipment { get; }
    public Vector3 Heading { get; }
    public float Health { get; }
    public bool Hidden { get; }
    public FlightRecord[] History { get; }
    public bool InSpace { get; }
    public bool IsGathering { get; }
    public bool IsManual { get; }
    public bool IsPumpingFuel { get; }
    public bool IsSalvage { get; }
    public bool IsSelected { get; }
    public int JumpFuel { get; }
    public float MaxHealth { get; }
    public bool MicrophoneFault { get; }
    public float MissionSeconds { get; }
    // Native movement state, or null until a newly spawned drone initializes.
    public string MovementState { get; }
    public string Name { get; }
    public string Note { get; }
    public int Number { get; }
    // Local queued orders, including the current step. Checkpoints never transmit these orders.
    public DroneOrder[] PendingOrders { get; }
    // Destination of the scheduled second leg between two receivers, otherwise null.
    public RoomHandle PendingTransport { get; }
    public int PersistentId { get; }
    public Vector3 Position { get; }
    public int PropulsionFuel { get; }
    public bool ProtectedFromRadiation { get; }
    public IBreakable[] RepairTargets { get; }
    public RoomHandle Room { get; }
    public int Scrap { get; }
    public float ShieldHealth { get; }
    public bool Shielded { get; }
    public int Slots { get; }
    public bool SonicActive { get; }
    public float Speed { get; }
    // Whether the installed teleporter is powered, working and off cooldown.
    public bool TeleportReady { get; }
    public ITowItem TowTarget { get; }
    public bool TurretArmed { get; }
    public bool TurretSafety { get; }
    public Vector3 Velocity { get; }
    public VideoFeed Video { get; }
    public DroneViewProcessor Vision { get; }

    public ActionResult AvoidObstacles(bool enabled, bool walls = true);
    public ActionResult Boost(ModContext owner, float multiplier, out IDisposable effect);
    public ActionResult Brake();
    public ActionResult CancelMovement();
    public ActionResult CancelSuction();
    public ActionResult Charge(DroneUpgradeType type, float power);
    // Change base stats. Refuses to hide occupied slots.
    public ActionResult Configure(float maxHealth, float speed, int slots);
    public ActionResult Damage(float amount, DamageType type = DamageType.Physical,
        ICombatTarget attacker = null);
    // Deploy with the native upgrade and consume its normal charge.
    public ActionResult Deploy(DroneUpgradeType type, out DeployableHandle item);
    public ActionResult Disable();
    public ActionResult DisruptMicrophone(float seconds);
    // Transfer fuel immediately into the drone's gatherer. It still has to return to the ship.
    public ActionResult Extract(FuelAccess pump, int propulsion, int jump);
    public ActionResult FieldRepair(IBreakable target, bool useKit = true);
    public ActionResult Follow(params RouteStop[] stops);
    // Instantly gather one discovered scrap pile in this room.
    public ActionResult Gather(LootHandle loot);
    // Use the gatherer to approach available fuel and collect visible scrap in the current room.
    public ActionResult GatherAll();
    public ActionResult Generator(bool enabled);
    // Approach the room's known terminal and use the drone's interface, or disconnect it.
    public ActionResult Interface(bool enabled);
    public ActionResult Motion(bool enabled);
    // One frame of native movement. Call once per frame while held.
    public ActionResult Move(bool reverse = false);
    public ActionResult Navigate(RoomHandle destination);
    public ActionResult Navigate(RoomHandle room, Vector2 point);
    public ActionResult PlayCallSign();
    // Run the drone's native pry command, including the approach to the selected door.
    public ActionResult Pry(DoorHandle door, bool allowVacuum = false);
    public ActionResult PullToward(DoorHandle airlock);
    // Append to this drone's queue. Start a new queue on an idle fleet drone. A failed or
    // interrupted step discards the rest. CancelMovement stops the queue.
    public ActionResult QueueOrders(params DroneOrder[] orders);
    public ActionResult RadiationProtection(bool enabled);
    // Bring salvage back to the boarding vessel for the native end-of-mission recovery step.
    public ActionResult Recover();
    public ActionResult ReleaseTow();
    // Request native removal. The manager finalizes it during its next update.
    public ActionResult Remove();
    public ActionResult Rename(string name);
    public ActionResult Repair(float amount);
    public ActionResult Restock(DroneUpgradeType type, int count);
    public ActionResult RestoreMicrophone();
    public ActionResult Retrieve(DroneUpgradeType type, out int count);
    public ActionResult Revive(float health);
    public ActionResult ScanSalvage();
    public ActionResult Select();
    public ActionResult SelfDestruct();
    public ActionResult SetHandling(EngineTypeEnum engine, float veer, float pitch);
    public ActionResult SetLight(Color color, float intensity, float range);
    public ActionResult SetNote(string text);
    public ActionResult SetTurret(bool armed, bool safety = false,
        DroneUpgradeType type = DroneUpgradeType.BruteTurret);
    public ActionResult SetVision(bool stale, int lifetime = 1, int lights = 40,
        float brightness = 1);
    public ActionResult Shield(bool enabled);
    public DroneInfo Snapshot();
    public ActionResult Sonic(bool enabled);
    public ActionResult Stealth(bool enabled);
    // Swap two occupied fleet positions. Native extraction matches the roster by number.
    public ActionResult SwapNumber(int number);
    // Exchange zero-based native upgrade slots on reachable drones in a mission. An empty slot
    // transfers the other item. The game powers down removed upgrades.
    public ActionResult SwapUpgrade(int slot, DroneHandle other, int otherSlot);
    public ActionResult Teleport(RoomHandle target);
    // Use the modified teleporter on a nearby sensor or trap. The native command replaces the
    // device and leaves the drone in place. Use the returned handle after success.
    public ActionResult TeleportDevice(DeployableHandle device, RoomHandle destination,
        out DeployableHandle placed);
    // Run the installed tow upgrade, including native approach and range checks.
    public ActionResult Tow(ITowItem target);
    public ActionResult Turn(float degrees);
    public BaseDroneUpgrade Upgrade(DroneUpgradeType type);
}
```

[Cargo.cs](../../src/Gameplay/Cargo.cs) · [Deployables.cs](../../src/Gameplay/Deployables.cs) · [DroneAbilities.cs](../../src/Gameplay/DroneAbilities.cs) · [DroneApproach.cs](../../src/Gameplay/DroneApproach.cs) · [DroneControl.cs](../../src/Gameplay/DroneControl.cs) · [DroneNavigation.cs](../../src/Gameplay/DroneNavigation.cs) · [DroneOrders.cs](../../src/Gameplay/DroneOrders.cs) · [DroneUpgrades.cs](../../src/Gameplay/DroneUpgrades.cs) · [Fleet.cs](../../src/Gameplay/Fleet.cs) · [Hazards.cs](../../src/Gameplay/Hazards.cs) · [Loot.cs](../../src/Gameplay/Loot.cs) · [RoomControl.cs](../../src/Gameplay/RoomControl.cs) · [ShipAbilities.cs](../../src/Gameplay/ShipAbilities.cs) · [Turrets.cs](../../src/Gameplay/Turrets.cs) · [World.cs](../../src/Gameplay/World.cs) · [DroneAudio.cs](../../src/UI/DroneAudio.cs) · [VideoFeed.cs](../../src/UI/VideoFeed.cs) · [Views.cs](../../src/UI/Views.cs)

## DroneTransition

```csharp
public sealed class DroneTransition
{
    public DroneHandle Drone { get; }
    public RoomHandle From { get; }
    public RoomHandle To { get; }
}
```

[DroneEvents.cs](../../src/Gameplay/DroneEvents.cs)

## DroneUpgradeChange

A native upgrade notification, with the owner and zero-based slot at dispatch time.

```csharp
public sealed class DroneUpgradeChange
{
    public DroneHandle Drone { get; }
    public DroneUpgradeEventType Kind { get; }
    public int Slot { get; }
    public BaseDroneUpgrade Upgrade { get; }
}
```

[DroneUpgrades.cs](../../src/Gameplay/DroneUpgrades.cs)

## DroneSlotChange

One native install or removal. A swap removes both items before installing either.

```csharp
public sealed class DroneSlotChange
{
    public BaseDroneUpgrade After { get; }
    public BaseDroneUpgrade Before { get; }
    public DroneHandle Drone { get; }
    public int Slot { get; }
}
```

[DroneUpgrades.cs](../../src/Gameplay/DroneUpgrades.cs)

## DroneOrder

A local, deferred action. The drone checks targets and installed upgrades when the order runs.

```csharp
public sealed class DroneOrder
{
    public DroneOrderKind Kind { get; }

    public static DroneOrder GatherAll();
    public static DroneOrder Generator(bool enabled);
    public static DroneOrder Interface(bool enabled);
    public static DroneOrder Navigate(RoomHandle room, float doorTimeout = 0);
    public static DroneOrder Pry(DoorHandle door, bool allowVacuum = false);
    public static DroneOrder ReleaseTow();
    public static DroneOrder ScanSalvage();
    public static DroneOrder Tow(ITowItem target);
}
```

[DroneOrders.cs](../../src/Gameplay/DroneOrders.cs)

## DroneOrderKind

```csharp
public enum DroneOrderKind
{
    Navigate = 0,
    GatherAll = 1,
    Generator = 2,
    Interface = 3,
    Pry = 4,
    Tow = 5,
    ReleaseTow = 6,
    ScanSalvage = 7,
}
```

[DroneOrders.cs](../../src/Gameplay/DroneOrders.cs)

## DroneOrderResult

```csharp
public sealed class DroneOrderResult
{
    public DroneHandle Drone { get; }
    public DroneOrder Order { get; }
    public ActionResult Result { get; }
}
```

[DroneOrders.cs](../../src/Gameplay/DroneOrders.cs)

## Navigation

```csharp
public static class Navigation
{
    public static GameEvent<DroneHandle> Blocked { get; }
    public static GameEvent<DroneCollision> Collision { get; }
    public static GameEvent<DroneHandle> DoorWait { get; }
    public static GameEvent<RouteCost> EdgeCost { get; }
    // One result per completed step or interrupted head of a queue. Scene changes and restoring
    // routes discard queued work silently.
    public static GameEvent<DroneOrderResult> OrderFinished { get; }
    public static Waypoint[] Waypoints { get; }

    // Resolve a route point by its map coordinates, including auxiliary door points created after
    // the game builds its waypoint list. Returns null when no point matches.
    public static Waypoint FindWaypoint(Vector2 position, WaypointTypeEnum? kind = null);
    public static Waypoint[] Path(RoomHandle from, RoomHandle to, bool allowClosedDoors = false);
    public static Waypoint[] Path(Waypoint start, Waypoint end, bool allowClosedDoors = false);
    public static RouteQueue QueueFor(DroneHandle drone);
    // Reattach a validated queue without issuing another order. Pass null to clear it. Returns the
    // temporary point waypoint for the first leg, if one was required.
    public static Waypoint RestoreQueue(DroneHandle drone, RouteQueue queue);
}
```

[DroneOrders.cs](../../src/Gameplay/DroneOrders.cs) · [Navigation.cs](../../src/Gameplay/Navigation.cs) · [RouteCheckpoint.cs](../../src/Simulation/RouteCheckpoint.cs)

## RouteStop

```csharp
public sealed class RouteStop
{
    // Use a world-space point in the room. A zero timeout permits indefinite door waits.
    public RouteStop(RoomHandle room, Vector2? point = null, float doorTimeout = 0);

    public float DoorTimeout { get; }
    public Vector2? Point { get; }
    public RoomHandle Room { get; }
}
```

[Navigation.cs](../../src/Gameplay/Navigation.cs)

## RouteCost

```csharp
public sealed class RouteCost
{
    public Waypoint From { get; }
    public Waypoint To { get; }
    public float Weight { get; set; }
}
```

[Navigation.cs](../../src/Gameplay/Navigation.cs)

## DroneCollision

```csharp
public sealed class DroneCollision
{
    public Vector3 Adjustment { get; }
    public DroneHandle Drone { get; }
}
```

[Navigation.cs](../../src/Gameplay/Navigation.cs)
