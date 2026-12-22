# Drone controls

Use `Mission.Current` for an immutable snapshot. Use `World` for live controls
on the Unity thread. A missing lookup returns null. Check each action's
`Succeeded` and `Reason`.

```csharp
var drone = World.FindDrone(1);
var room = World.FindRoom("r2");
if (drone != null && room != null)
{
    var result = drone.Follow(new RouteStop(room, doorTimeout: 8));
    if (!result.Succeeded) Logger.LogWarning(result.Reason);
}
```

| Need | API |
| --- | --- |
| Current fleet and derelicts | `World.Drones`, `World.SalvageDrones`, `World.SelectedDrone` |
| Resolve a snapshot in this mission | `World.Resolve(droneInfo)`, `World.Resolve(roomInfo)` |
| Track a drone across missions | Save its positive `PersistentId` in campaign storage and call `World.FindDroneById(id)` |
| Read live position | `drone.Position`, `Heading`, `Velocity`, `Room` |
| Control movement | `Select()`, `Move(reverse)` once per frame, `Turn(degrees)`, `Brake()`, `CancelMovement()` |
| Navigate | `Navigate(room)`, `Navigate(room, worldPoint)`, `Follow(params RouteStop[] stops)` |
| Inspect paths | `Navigation.Waypoints`, `Navigation.Path(from, to, allowClosedDoors)`, `drone.MovementState` |
| Adjust steering | `AvoidObstacles(enabled, walls)`. Native navigation can re-enable avoidance on the next step. |
| Tow | `Tow(target.Native)` uses an installed, powered tow upgrade. `ReleaseTow()` detaches. |
| Change health | `Damage(amount, type)`, `Repair(amount)`, `Disable()`, `Revive(health)`, `SelfDestruct()` |
| Change the fleet | `Rename(name)`, `SwapNumber(number)`, `Configure(maxHealth, speed, slots)`, `SetHandling(engine, veer, pitch)` |
| Recover salvage | `World.SpawnSalvage(room, repairable, out wreck)` then `wreck.Recover()` to place it aboard. Native capacity limits apply at extraction. |
| Remove | `Remove()` requests permanent removal on the next manager update. Release tows and select a different drone first. |

A route replaces pending stops. Each stop can specify a point inside its room.
Coordinates use the ship's world XY plane. Duskers uses its own arrival
tolerance. Door waits use mission seconds. Zero waits indefinitely.

## Events

Subscribe with `World.DroneMoved.Subscribe(mod, e => ...)`. `From` or
`To` can be null in transit. This fires immediately, including multiple
changes in one frame. The original `Mission.DroneRoomChanged` remains sampled.

- `World.SelectionChanged`, `DroneArrived`, `DroneDown`, `DroneRepaired`,
  `DroneRevived` and `DroneRecovered` report fleet activity.
- `Navigation.DoorWait`, `Blocked` and `Collision` report movement problems.
  Set `Navigation.EdgeCost` event data's `Weight` to a finite positive cost
  to influence native pathfinding.
- `Combat.BeforeDamage` can change `Amount` or call `Cancel(reason)`.
  `Combat.AfterDamage` reports health before and after native processing.
  `Combat.Resist(mod, predicate, fraction)` reduces matching hits by a
  fraction from zero to one. An accepted damage request may be absorbed.

Use `drone.Native` for advanced game access. It throws after replacement,
destruction or mission unload. Check `IsCurrent` first. Handles retain the
mission ID, so reusing a drone number cannot redirect an old action.
