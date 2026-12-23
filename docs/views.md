# Follow a drone on the schematic

## Start and stop tracking

Put this in [ShipNotes → Run](starters.md#how-to-use-the-examples).
Select a drone, enter `shipnotes` and move it. The schematic should
follow it. Enter `shipnotes` again to release the camera.

```csharp
if (Views.Tracking != null)
{
    var stop = Views.Track(null);
    if (stop.Succeeded) command.Reply("Camera released");
    else command.Alert(stop.Reason);
    return;
}
var drone = World.SelectedDrone;
if (drone == null) { command.Alert("Select a drone first."); return; }
var view = Views.Switch(CameraMode.Schematic, drone);
if (!view.Succeeded) { command.Alert(view.Reason); return; }
var follow = Views.Track(drone);
if (follow.Succeeded) command.Reply("Following " + drone.Name);
else command.Alert(follow.Reason);
```

`Views.Pan(drone.Position, 15)` centers the schematic once and ends
tracking. Zoom is half the camera height in world units, from 1 to 500.
`Views.Project(world, out var point)` converts to top-left screen pixels.
A point in front of the camera can still be outside the screen.

## Label a drone

To mark drone 1 once per mission, add this to **Setup**. Switch between
camera views. The marker and the panel should only appear on the schematic.

```csharp
Api.MissionStarted.Subscribe(mod, mission =>
{
    var drone = World.FindDrone(1);
    if (drone == null) return;
    Schematic.Mark(mod, drone, "Pilot");
    var panel = Screens.Panel(mod, InputLayer.Mission, new Rect(24, 48, 200, 36),
        "Pilot: " + drone.Name);
    panel.View = CameraMode.Schematic;
});
```

Use `Schematic.Route` for a line between points. Width is in pixels.
Move one vertex with `MovePoint(index, position)`. `Schematic.Outline`
follows a room's bounds. Pass hazard flags to hide it when none match.
[HazardWatch](../examples/HazardWatch/HazardWatch.cs) does this for radiation.

The schematic signal can hide markers and lines. Dispose overlays to
remove them early. Scene exit and plugin disposal release them automatically.

## Signal and image

To test **three seconds of lost video**, use this as a separate **Run**
example. Select a drone, enter `shipnotes` and watch its video feed.
The warning starts at eight seconds. The feed cuts out at ten and returns
at thirteen. Pausing stops the countdown.

```csharp
var drone = World.SelectedDrone;
if (drone == null || !Api.Supports("views")) { command.Alert("No drone camera."); return; }
var signal = drone.Video;
if (signal.State != SignalState.Online || signal.Scheduled)
{
    command.Alert("The feed is busy.");
    return;
}
var result = signal.Schedule(after: 10, seconds: 3, warning: 2);
if (!result.Succeeded) command.Alert(result.Reason);
else command.Reply("Signal test scheduled");
```

`signal.Restore()` ends the test early. `SecondsLeft` reports time to loss
or recovery. `VideoFeed.Changed` reports `Warning`, `Lost` and `Online`.
Scripted outages pause the normal failure timer and end before campaign sync.

Use `SetVision` for stale imagery and `SetLight` for the spotlight.
`Views.Effects(distortion, noise)` accepts values from 0 to 1. The game
can update them during play. Changing `Views.SetQuality` replaces live
render targets, so discard old textures. These changes leave saved
graphics settings alone.

[Camera and overlay methods](reference/views.md) · [Guide index](README.md)
