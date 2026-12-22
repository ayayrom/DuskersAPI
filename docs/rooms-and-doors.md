# Ship controls

Use live handles from the Unity thread. A lookup returns null if the
object is absent. Check `result.Succeeded` and log `result.Reason` on failure.

```csharp
var room = World.FindRoom("r2");
if (room == null) return;
foreach (var door in room.Doors)
    Logger.LogInfo(door.Label + " " + door.State);

var source = room.Inlet;
if (source != null && !source.IsPowered)
{
    var result = source.SetPower(true);
    if (!result.Succeeded) Logger.LogWarning(result.Reason);
}
```

## Rooms

| Need | API |
| --- | --- |
| Locate | `World.Rooms`, `World.RoomAt(point)`, `World.BoardingRoom`, `room.Bounds`, `room.Center` |
| Inspect routes | `room.Adjacent`, `Corridors`, `Doors`, `Waypoints` |
| Inspect contents | `room.Occupants` includes salvage. `Enemies`, `Items` and `ItemsOfType<FuelAccess>()` expose native objects. |
| Change the schematic | `Relabel(number)`, `Discover()`, `SetExplored(bool)`, `SetVisible(bool)`, `Scan()` |
| Manage sensors | `SetSensorOutage(scannerBroken, motionBroken)`, `Scan(false)` for a remote scan |
| Power a room | `room.SetPower(bool)` is a direct override. A later native power change can replace it. |
| Route power | Inspect `Sources` and `PossibleSources`. Use `inlet.SetPower(true)`, then `inlet.Route(destination, true)` along a connected route. |
| Operate a generator | `drone.Generator(true)` uses the drone's installed upgrade, including native approach behavior. |

Subscribe to `World.RoomChanged` for discovery, exploration, power, scan
and hazard changes. Each event names the `RoomField` and its old and new
values. `World.DroneMoved` reports transfers between rooms and transit.

## Doors and airlocks

```csharp
var door = World.FindDoor("a2");
if (door == null || door.ExposesVacuum || door.IsObstructed) return;
var result = door.Open();
```

Use `World.Doors` to include unknown doors. Inspect `Rooms`, `Position`,
`Health`, `State`, `IsPowered`, `IsAirlock` and `IsDocked` before acting.

- `Open()` and `Close()` require power. An obstructed close can start
  a native retry. `MovePartway(seconds)` moves the panels briefly while
  preserving the logical seal. `Pry()` invokes the native opening sequence.
- `Disconnect()` starts the game's disconnection animation. `Reconnect()`
  restores the connection and recalculates corridor power.
- `Weld()` requires a clear closed door. `Damage(amount, type)` uses
  native damage. `Repair(amount)` can restore a welded or destroyed door.
  `Stun(seconds)` blocks normal opening and closing for the specified
  simulation time. Zero clears an API stun.
- `FailSeal(seconds, allowVacuum: true)` schedules an undocked airlock
  failure. `CancelSealFailure()` cancels an API timer. Docking there
  prevents the scheduled damage.
- `door.Dock()` submits a native redock request. Check `World.DockedAirlock`
  and listen to `World.Undocking` and `World.Docked`. Pass
  `confirmBlockedDeparture: true` only after confirming a blocked departure.

`World.DoorChanged` reports old and new states. `World.VacuumWarning`
fires when API actions risk opening a room to space. `Open`, `Pry`,
lethal door damage and seal failure require explicit `allowVacuum: true`
when that risk is detected. Native commands follow the game's own rules.
