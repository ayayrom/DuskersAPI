# Boarding and commandeering

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Check a boarding party before departure](../boarding.md) · [Check whether a ship is worth taking](../takeover.md)

[`Boarding`](#boarding) · [`BoardingCheck`](#boardingcheck) · [`Deployment`](#deployment) · [`Derelicts`](#derelicts) · [`ShipReport`](#shipreport) · [`Takeover`](#takeover) · [`TakeoverCheck`](#takeovercheck) · [`TakeoverRequest`](#takeoverrequest) · [`ShipManifest`](#shipmanifest) · [`ShipTransfer`](#shiptransfer)

## Boarding

```csharp
public static class Boarding
{
    public static GameEvent<BoardingCheck> Checking { get; }
    public static GameEvent<Deployment> Deploying { get; }
    public static bool Preparing { get; }
    public static IDrone[] Roster { get; }
    public static DungeonInfo Target { get; }

    // Slots 1 to 4 board. Slots 5 to 7 stay on the ship. Occupied slots swap.
    public static ActionResult Assign(IDrone member, int slot);
    public static ActionResult Open();
    public static ActionResult Ready(bool acknowledgeWarnings = false);
}
```

[Boarding.cs](../../src/Gameplay/Boarding.cs)

## BoardingCheck

```csharp
public sealed class BoardingCheck : Cancellable
{
    public bool Acknowledged { get; }
    public IDrone[] Roster { get; }
    public ShipReport Target { get; }
    public string[] Warnings { get; }

    public void Warn(string message);
}
```

[Boarding.cs](../../src/Gameplay/Boarding.cs)

## Deployment

Initial placement for a single mission. Valid only inside Boarding.Deploying.

```csharp
public sealed class Deployment
{
    public DungeonInfo Ship { get; }

    public ActionResult Place(DroneHandle drone, RoomHandle room, float? heading = null);
}
```

[Deployment.cs](../../src/Gameplay/Deployment.cs)

## Derelicts

```csharp
public static class Derelicts
{
    public static GameEvent<ShipReport> Changed { get; }

    public static ActionResult Configure(DungeonInfo ship, string name = null, int? age = null,
        HullIntegrity? hull = null, bool? quarantined = null);
    public static ShipReport Inspect(DungeonInfo ship);
}
```

[Derelicts.cs](../../src/Gameplay/Derelicts.cs)

## ShipReport

Snapshot of a native target and its generation ranges, before placement rolls.

```csharp
public sealed class ShipReport
{
    public int Age { get; }
    public string AllowedShips { get; }
    public string Class { get; }
    public string Condition { get; }
    public string Design { get; }
    public bool HasEquipment { get; }
    public HullIntegrity Hull { get; }
    public int InfestationTypes { get; }
    public int? MaximumDrones { get; }
    public int? MaximumScrap { get; }
    public float? MaximumScrapPerRoom { get; }
    public int? MinimumDrones { get; }
    public int? MinimumScrap { get; }
    public float? MinimumScrapPerRoom { get; }
    public string Name { get; }
    public bool NeedsTransporter { get; }
    public bool Quarantined { get; }
    public DungeonInfo Ship { get; }
    public bool Visited { get; }
}
```

[Derelicts.cs](../../src/Gameplay/Derelicts.cs)

## Takeover

```csharp
public static class Takeover
{
    public static GameEvent<DungeonInfo> Cancelled { get; }
    public static GameEvent<TakeoverRequest> Confirming { get; }
    public static ShipTransfer Last { get; }
    public static GameEvent<TakeoverCheck> Opened { get; }
    public static bool Reviewing { get; }
    public static GameEvent<ShipTransfer> Transferred { get; }

    public static ActionResult Cancel();
    public static ActionResult Confirm();
    public static TakeoverCheck Inspect();
    public static ActionResult Review();
}
```

[Takeover.cs](../../src/Gameplay/Takeover.cs)

## TakeoverCheck

```csharp
public sealed class TakeoverCheck
{
    public bool AirlocksClosed { get; }
    public bool Eligible { get; }
    public bool EnemiesCleared { get; }
    public int ExcessScrap { get; }
    public bool Explored { get; }
    public bool RadiationContained { get; }
    public bool RadiationLimited { get; }
    public string Reason { get; }
    public DungeonInfo Ship { get; }
    public int SlotChange { get; }
}
```

[ShipTransfer.cs](../../src/Gameplay/ShipTransfer.cs)

## TakeoverRequest

```csharp
public sealed class TakeoverRequest : Cancellable
{
    public TakeoverCheck Check { get; }
    public ShipManifest Current { get; }
}
```

[ShipTransfer.cs](../../src/Gameplay/ShipTransfer.cs)

## ShipManifest

Snapshot of identifiers and counts, independent of the ship objects the native swap mutates.

```csharp
public sealed class ShipManifest
{
    public string[] CargoKeys { get; }
    public int[] DroneIds { get; }
    public string[] InstalledKeys { get; }
    public string Name { get; }
    public int ShipId { get; }

    public int Stock(Supply resource);
}
```

[ShipTransfer.cs](../../src/Gameplay/ShipTransfer.cs)

## ShipTransfer

```csharp
public sealed class ShipTransfer
{
    public ShipManifest After { get; }
    public ShipManifest Before { get; }
    public ActionResult ModEquipment { get; }

    public int Change(Supply resource);
}
```

[ShipTransfer.cs](../../src/Gameplay/ShipTransfer.cs)
