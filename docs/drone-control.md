# Send a drone back to the boarding ship

Select a drone, move it out of the bay and enter `shipnotes`. With this
example the drone tries to return home. **This replaces its current route.**
Try it first on a clear path.

## Start a route

Put this in [ShipNotes → Run](starters.md#how-to-use-the-examples).
Use `World` to work with the drone that's in the game right now.

```csharp
var drone = World.SelectedDrone;
var home = World.BoardingRoom;
if (drone == null) { command.Alert("Select a drone first."); return; }
if (home == null) { command.Alert("No boarding room available."); return; }

var result = drone.Follow(new RouteStop(home, doorTimeout: 8));
if (result.Succeeded) command.Reply("Returning " + drone.Name + " to the bay");
else command.Alert(result.Reason);
```

The reply tells you the game accepted the route. A closed door can still
stop the drone. Here it waits up to eight mission seconds. A timeout of
zero waits indefinitely. `drone.CancelMovement()` stops the route early.
A route holds at most 1,024 stops. An invalid replacement leaves the
current route intact.

## Chain orders

With DuskersAPI 1.2.0, select an idle fleet drone equipped with a scanner
and gatherer. Run this inside a room with salvage.

```csharp
var drone = World.SelectedDrone;
if (drone == null) { command.Alert("Select a drone first."); return; }
var result = drone.QueueOrders(
    DroneOrder.ScanSalvage(),
    DroneOrder.GatherAll(),
    DroneOrder.Navigate(World.BoardingRoom, doorTimeout: 8));
if (!result.Succeeded) command.Alert(result.Reason);
```

The initial result reports whether the queue accepted the orders.
The drone checks each target and upgrade when that step begins. If there
is nothing to gather, the failed step drops the return trip. Use
`Navigation.OrderFinished` in **Setup** to handle that case.

```csharp
Navigation.OrderFinished.Subscribe(mod, step =>
{
    if (!step.Result.Succeeded)
        Logger.LogWarning(step.Order.Kind + " stopped. " + step.Result.Reason);
});
```

Calling `QueueOrders` again appends work. `PendingOrders` includes the
current step and holds up to 1,024 orders. `CancelMovement()` cancels the
head and discards the rest, even during `GameActions.Before`. A pump that
goes offline during approach interrupts gathering. The game can finish
a fuel transfer already in progress. Unloading the scene or restoring routes clears local orders
silently. Check `Api.Supports("drone-orders")` and `Api.Supports("navigation")`
before enabling queues.

## Events

Add this in **Setup** to see whether the drone arrives. Watch the notices
while it moves and check `BepInEx/LogOutput.log` for the rooms it crossed.

```csharp
World.DroneMoved.Subscribe(mod, e =>
    Logger.LogInfo(e.Drone.Name + " entered " + (e.To?.Label ?? "transit")));
World.DroneArrived.Subscribe(mod, drone =>
    Screens.Notify(mod, drone.Name + " arrived"));
Navigation.Blocked.Subscribe(mod, drone =>
    Screens.Notify(mod, drone.Name + " is blocked"));
```

`World.DroneMoved` reports each transition, including several in one frame.
`From` or `To` can be null in transit. The older `Mission.DroneRoomChanged`
samples room changes and can miss a quick crossing. Renaming a room
does not count as movement. To distinguish rooms with the same label,
use `snapshot.GetRoomFor(change.Before)` and `snapshot.GetRoomFor(change.After)`
on a snapshot from the same mission. Both calls read room status at
the time of the snapshot and return null for an absent room.

## Which drone should I use?

| Goal | Look it up with |
| --- | --- |
| Use the player's selection | `World.SelectedDrone`. It can be null. |
| Target drone 1 in this mission | `World.FindDrone(1)`. The player can change numbers. |
| Act on a [command target](terminal-commands.md) | `World.Resolve(droneInfo)`. It returns null if the snapshot no longer matches. |
| Find the same drone after boarding another ship | Save its positive `PersistentId` in [campaign storage](storage.md) and use `World.FindDroneById(id)`. |
| Find a wreck | `World.SalvageDrones`. Active drones are in `World.Drones`. |

Keep `Mission.Current` for a snapshot. Use live handles on the game thread.
After a delay check `drone.IsCurrent`. Reading `drone.Native` after replacement,
destruction or mission unload throws.

## More ways to move

- **Plan a route.** `Navigate(room)` goes to a room. Use `Follow` for
  several stops. Each stop can include a point in ship XY coordinates.
  Inspect `Navigation.Path(from, to, allowClosedDoors)` and `MovementState`.
- **Find a blockage.** Watch `Navigation.DoorWait` and `Collision`.
  `Navigation.EdgeCost` accepts a finite positive `Weight`. Native navigation
  can re-enable obstacle avoidance after `AvoidObstacles` changes it.
- **Drive manually.** Use `Select()`, `Turn(degrees)`, `Move(reverse)`
  each frame and `Brake()`.
- **Tow a wreck.** With a powered tow upgrade use `drone.Tow(wreck.Native)`.
  `World.TowTargets` also lists known loose ship upgrades. The drone
  can approach first. Check `TowTarget` before `ReleaseTow()`, which
  can also cancel a pending approach. For direct recovery, call
  `wreck.Recover()` on an untowed wreck. It moves to the boarding ship
  for extraction if there's room.

**Avoid `drone.Remove()` when testing a route.** It permanently removes
the drone on the next game update. Use `drone.CancelMovement()` to stop it.

[All drone actions](reference/drones.md#dronehandle) · [Abilities](drone-abilities.md) ·
[Damage and repairs](combat.md) · [Guide index](README.md)
