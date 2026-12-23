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
samples room changes and can miss a quick crossing.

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
  Check `TowTarget` before `ReleaseTow()`. For direct recovery, call
  `wreck.Recover()` on an untowed wreck. It moves to the boarding ship
  for extraction if there's room.

**Avoid `drone.Remove()` when testing a route.** It permanently removes
the drone on the next game update. Use `drone.CancelMovement()` to stop it.

[All drone actions](reference/drones.md#dronehandle) · [Abilities](drone-abilities.md) ·
[Damage and repairs](combat.md) · [Guide index](README.md)
