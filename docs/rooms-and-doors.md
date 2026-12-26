# Inspect rooms and operate doors

## Check the exits from your current room

Put this in [ShipNotes → Run](starters.md#how-to-use-the-examples).
Select a drone and enter `shipnotes`. You'll see the room's power
state and a line for each door. Try it again after moving the drone.

```csharp
var room = World.SelectedDrone?.Room;
if (room == null) { command.Alert("Select a drone inside a room."); return; }
command.Reply(room.Label + (room.IsPowered ? " powered" : " unpowered"));
foreach (var door in room.Doors)
    command.Reply(door.Label + " " + door.State +
        (door.ExposesVacuum ? " - opens to space" : ""));
```

To check a specific room, replace the first line with
`var room = World.FindRoom("r2");`. Use a label on your schematic.
`World.Rooms` and `World.Doors` can include places the player hasn't
discovered. Check `room.IsDiscovered` before showing hidden information.

## Rooms

| Goal | What to use |
| --- | --- |
| Find a path | `room.Adjacent` lists neighbors. Check `Doors`, `Corridors` and `Waypoints` for the route. |
| Find contents | `room.Occupants` includes wrecks. `room.ItemsOfType<FuelAccess>()` finds fuel pumps. |
| Reveal a room | `Discover()`, `SetExplored(true)` and `SetVisible(true)` affect different schematic states. |
| Mark a room | Read `IsFlagged`, call `SetFlagged(true)` or `SetFlagged(false)`, or use `World.ClearRoomFlags()` to clear all markers. Repeating the same value produces no extra `RoomField.Flagged` event. |
| Check a sensor | `ScannerBroken` and `MotionBroken` report local outages. `Scan()` uses the local scanner. `Scan(false)` requests a remote scan. |
| Inspect a saved sample | `snapshot.GetRoomFor(droneInfo)` matches the room even with duplicate labels. The returned `RoomInfo` includes its flag, power and sensor status. |
| Track a change | Subscribe to `World.RoomChanged`. Compare `Before` and `After` for the reported `RoomField`. |

### Why did the power go out again?

`room.SetPower(true)` overrides the room directly. The next native power
change can replace that value. For a lasting route, inspect `room.PossibleSources`,
turn on a connected inlet with `inlet.SetPower(true)` and call
`inlet.Route(room, true)`. Check both results and inspect `room.Sources`.
To use an installed generator with normal approach behavior, call
`drone.Generator(true)`. For the ship's Power Manager, see
[rerouting and shared power](ship-systems.md#ship-abilities).

## Doors and airlocks

To try opening an interior door, use this **instead of** the first example
in **Run**. Replace `d1` with a door you just inspected. Opening a passage
can let enemies through. Repeat the command only when you're ready.

```csharp
var door = World.FindDoor("d1");
if (door == null) { command.Alert("No door with that label."); return; }
if (door.IsAirlock || door.ExposesVacuum || door.IsObstructed)
{
    command.Alert("Choose a clear interior door away from vacuum.");
    return;
}
if (!command.Confirm("Repeat to open " + door.Label + ".")) return;
var result = door.Open();
if (result.Succeeded) command.Reply("Opening " + door.Label);
else command.Alert(result.Reason);
```

- **No movement?** Check power, welds and stuns. `Open()` and `Close()`
  require power. Duskers may retry an obstructed close. Watch
  `World.DoorChanged` for the actual state.
- **Airlock exposed to space?** Opening, prying, lethal damage and seal
  failure require explicit `allowVacuum: true` when the API detects risk.
  `World.VacuumWarning` reports it. Native commands use the game's rules.
- **Changing docks?** Call `door.Dock()` and watch `World.Undocking`,
  `World.Docked` and `World.DockedAirlock`. Use `confirmBlockedDeparture: true`
  only after confirming the blocked departure with the player.

[Door actions](reference/rooms.md#doorhandle) · [Hazards](hazards.md) ·
[Ship systems](ship-systems.md) · [Guide index](README.md)
