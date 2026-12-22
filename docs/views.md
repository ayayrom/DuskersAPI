# Schematic and drone views

Use live handles on the game thread after the mission starts. `Views.Mode`
is null outside a mission. `Views.Changed` reports actual camera changes,
including switches the player makes.

```csharp
var drone = World.FindDrone(1);
if (drone == null || !Views.Switch(CameraMode.Schematic, drone).Succeeded) return;
Views.Pan(drone.Position, 15);
Views.Track(drone, Vector2.right);
Schematic.Mark(mod, drone, "Pilot");
Schematic.Outline(mod, drone.Room, Color.red, RoomHazard.Irradiated | RoomHazard.Flooding);
var panel = Screens.Panel(mod, InputLayer.Mission, new Rect(24, 48, 160, 36), "Watching 1");
panel.View = CameraMode.Schematic;
```

- Pan uses world XY and an orthographic half-height of 1 to 500. Panning or
  `Views.Track(null)` ends tracking. `Views.Project(world, out point)` returns
  top-left screen pixels on the active camera. A point in front of the camera
  can still be off-screen.
- Mark a drone or a world point with an optional texture. Draw a route with
  `Schematic.Route(mod, points, Color.green, 2)` and update a vertex with
  `MovePoint(index, position)`. Width is in pixels. Outlines follow room
  bounds while any requested hazard is present. Omit the flags for a permanent
  outline. The schematic hides these overlays when its signal fails.
- Set a panel's `View` to `CameraMode.Drone` for a drone-only HUD. Dispose
  overlays to remove them early. Scene exit and mod disposal release them.
  `Views.DronePanels` and `Views.ShipPanel` expose the native schematic HUD.

## Signal and image

Read `drone.Video` or `VideoFeed.Ship` to start observing individual feeds.
Subscribe to `VideoFeed.Changed` and check `feed.State` for `Warning`, `Lost`
and `Online`. Check `Api.Supports("views")` before scheduling outages.

```csharp
var signal = drone.Video;
if (signal.State == SignalState.Online && !signal.Scheduled)
    signal.Schedule(after: 10, seconds: 3, warning: 2);
```

This warns at eight seconds, blacks out at ten and restores at thirteen.
The countdown pauses with the game. `Restore()` cancels early. Scripted
outages pause the normal failure timer and end before drones sync to the
campaign. `SecondsLeft` counts down to loss or recovery for scripted outages.

`drone.SetVision(true, 4, 16, 0.8f)` enables stale imagery for four seconds
with a 16-light limit and 0.8 brightness. Use `SetLight(color, intensity, range)`
for the spotlight. `Views.Effects(distortion, noise)` accepts values from
zero to one. Native effects can update these values during play. Use
`Views.Filters<CameraDigitalNoise>()` for individual components, including
inactive ones. `Views.SetQuality(DroneManager.QualityEnum.Low)` changes
the live render targets. Change quality sparingly and avoid caching the
old textures. These adjustments do not write the player's graphics settings.
