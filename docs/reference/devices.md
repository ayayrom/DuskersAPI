# Devices, drones and ship abilities

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Scan a derelict from a terminal](../ship-systems.md) · [Use a drone's upgrades](../drone-abilities.md)

[`Devices`](#devices) · [`DeviceHandle`](#devicehandle) · [`RoomScan`](#roomscan) · [`TerminalFeatures`](#terminalfeatures) · [`DroneAbilities`](#droneabilities) · [`MotionReading`](#motionreading) · [`Deployables`](#deployables) · [`DeployableHandle`](#deployablehandle) · [`Turrets`](#turrets) · [`TurretAim`](#turretaim) · [`ShipSystems`](#shipsystems) · [`RecoveryRoll`](#recoveryroll)

## Devices

```csharp
public static class Devices
{
    public static GameEvent<DeviceHandle> Changed { get; }
    public static DeviceHandle[] Defenses { get; }
    public static DeviceHandle[] Receivers { get; }
    public static DeviceHandle[] Terminals { get; }
}
```

[Devices.cs](../../src/Gameplay/Devices.cs)

## DeviceHandle

```csharp
public sealed class DeviceHandle : MissionObject<RoomItem>
{
    public bool Armed { get; }
    public bool CanRepair { get; }
    public bool Connected { get; }
    public bool Destroyed { get; }
    public TerminalFeatures Features { get; }
    public float? Health { get; }
    public bool IsKnown { get; }
    public bool IsStunned { get; }
    public bool Powered { get; }
    public bool Responding { get; }
    public RoomHandle Room { get; }
    public float StunRemaining { get; }
    public bool WasScanned { get; }

    public ActionResult Configure(TerminalFeatures features);
    // Script a remote connection. Use a drone interface upgrade for normal proximity checks.
    public ActionResult Connect(bool connected = true);
    public ActionResult ControlDefense(DeviceHandle defense, bool armed);
    public ActionResult Damage(float amount, DamageType type = DamageType.Physical);
    public ActionResult Repair();
    public ActionResult Scan(out RoomScan[] results, RoomHandle target = null);
    public ActionResult SetArmed(bool armed);
    public ActionResult SetReceiver(bool online);
    // Apply a stun to a live combat device. Zero clears an existing stun.
    public ActionResult Stun(float seconds);
    public ActionResult Survey();
}
```

[Devices.cs](../../src/Gameplay/Devices.cs)

## RoomScan

```csharp
public sealed class RoomScan
{
    public string Reading { get; }
    public RoomHandle Room { get; }
    public bool Scanned { get; }
}
```

[Devices.cs](../../src/Gameplay/Devices.cs)

## TerminalFeatures

```csharp
[Flags]
public enum TerminalFeatures
{
    None = 0,
    Survey = 1,
    ShipScan = 2,
    Defense = 4,
}
```

[Devices.cs](../../src/Gameplay/Devices.cs)

## DroneAbilities

```csharp
public static class DroneAbilities
{
    public static bool Available(DroneUpgradeType type);
    public static ActionResult Grant(DroneUpgradeType type, out BaseDroneUpgrade item);
}
```

[DroneAbilities.cs](../../src/Gameplay/DroneAbilities.cs)

## MotionReading

```csharp
public enum MotionReading
{
    Inactive = 0,
    Inconclusive = 1,
    Clear = 2,
    Detected = 3,
}
```

[DroneAbilities.cs](../../src/Gameplay/DroneAbilities.cs)

## Deployables

```csharp
public static class Deployables
{
    public static DeployableHandle[] All { get; }
    public static GameEvent<DeployableHandle> ConnectionChanged { get; }
    public static GameEvent<DeployableHandle> Placed { get; }
}
```

[Deployables.cs](../../src/Gameplay/Deployables.cs)

## DeployableHandle

```csharp
public sealed class DeployableHandle : MissionObject<DropableItem>
{
    public bool Active { get; }
    public bool Connected { get; }
    public float? Health { get; }
    public bool InSpace { get; }
    public DropItemType Kind { get; }
    public MotionReading Motion { get; }
    public Vector3 Position { get; }
    public RoomHandle Room { get; }

    public ActionResult Deactivate();
    public ActionResult Detonate();
    public ActionResult SetConnection(bool connected);
}
```

[Deployables.cs](../../src/Gameplay/Deployables.cs)

## Turrets

```csharp
public static class Turrets
{
    public static GameEvent<TurretAim> Aiming { get; }
}
```

[Turrets.cs](../../src/Gameplay/Turrets.cs)

## TurretAim

```csharp
public sealed class TurretAim
{
    public ICombatTarget[] Candidates { get; }
    public ICombatTarget Original { get; }
    public DroneHandle Shooter { get; }
    public ICombatTarget Target { get; }

    public bool AimAt(ICombatTarget target);
}
```

[Turrets.cs](../../src/Gameplay/Turrets.cs)

## ShipSystems

```csharp
public static class ShipSystems
{
    public static GameEvent<object> Collected { get; }
    public static string CollectorStatus { get; }
    public static RoomHandle[] Destinations { get; }
    public static BaseShipUpgrade[] Installed { get; }
    public static RoomHandle[] Radiation { get; }
    public static GameEvent<RecoveryRoll> Recovering { get; }
    public static DungeonInfo Ship { get; }
    public static SlotInfo[] Slots { get; }
    public static bool TransportReady { get; }

    public static bool CanBypass(DungeonInfo ship);
    // A successful shot consumes ammunition and can destroy a room and its occupants.
    public static ActionResult Cannon(RoomHandle target);
    // Use the installed decontaminator and consume one charge when the native command accepts the
    // room.
    public static ActionResult Decontaminate(RoomHandle target);
    public static BaseShipUpgrade Get(ShipUpgradeType type);
    public static ActionResult Grant(ShipUpgradeType type, bool install = false);
    public static ActionResult Install(BaseShipUpgrade upgrade);
    public static ActionResult Overload(RoomHandle target);
    public static ActionResult RemotePower(RoomHandle target, bool on);
    // Use the installed Power Manager to replace the grid. Omit the inlet's own room. The entire
    // selection must fit and connect to the inlet through other selected rooms.
    public static ActionResult ReroutePower(RoomHandle source, params RoomHandle[] targets);
    public static ActionResult Restock(ShipUpgradeType type, int count);
    public static ActionResult Scan(bool longRange);
    public static ActionResult ScannerRange(float near, float far);
    // Add or remove one Power Manager connection. Disconnecting a room may also cut off rooms
    // beyond it.
    public static ActionResult SetPowerConnection(RoomHandle source, RoomHandle target,
        bool connected);
    public static ActionResult SetSlot(SlotInfo slot, float failureChance, int missions,
        bool broken);
    public static ActionResult Soder(DoorHandle door);
    public static ActionResult Store(BaseShipUpgrade upgrade);
    public static ActionResult Survey(bool detectRadiation = false);
    public static ActionResult Transport(DroneHandle drone, RoomHandle destination);
    // Issue one native transport order for fleet drones or towable salvage. Travel between
    // receivers completes via the boarding vessel. If a landing fails, drones already moved by the
    // game remain at their new locations.
    public static ActionResult TransportGroup(RoomHandle destination, params DroneHandle[] drones);
    public static bool Working(ShipUpgradeType type);
}
```

[PowerManager.cs](../../src/Gameplay/PowerManager.cs) · [ShipAbilities.cs](../../src/Gameplay/ShipAbilities.cs) · [ShipSystems.cs](../../src/Gameplay/ShipSystems.cs)

## RecoveryRoll

```csharp
public sealed class RecoveryRoll
{
    public RecoveryRoll();

    // Leave null to use the native roll. Set 0–1 to change this attempt.
    public float? Chance { get; set; }
}
```

[ShipAbilities.cs](../../src/Gameplay/ShipAbilities.cs)
