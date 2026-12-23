# Camera views and overlays

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Follow a drone on the schematic](../views.md)

[`Views`](#views) · [`VideoFeed`](#videofeed) · [`SignalState`](#signalstate) · [`Schematic`](#schematic) · [`SchematicLine`](#schematicline)

## Views

```csharp
public static class Views
{
    public static Camera Active { get; }
    public static GameEvent<Change<CameraMode>> Changed { get; }
    public static Camera DroneCamera { get; }
    public static SchematicViewDronePanel[] DronePanels { get; }
    public static Camera Hud { get; }
    public static CameraMode? Mode { get; }
    public static Camera Schematic { get; }
    public static SchematicViewShipPanel ShipPanel { get; }
    public static DroneHandle Tracking { get; }

    public static ActionResult Effects(float distortion, float noise);
    public static T[] Filters<T>() where T : Behaviour;
    // Place the schematic at a world position. Zoom is the half-height in world units.
    public static ActionResult Pan(Vector2 center, float? zoom = null);
    // Convert a world point to top-left screen pixels on the active display.
    public static bool Project(Vector3 world, out Vector2 pixels);
    public static ActionResult SetQuality(DroneManager.QualityEnum quality);
    public static ActionResult Switch(CameraMode mode, DroneHandle drone = null);
    public static ActionResult Track(DroneHandle drone, Vector2? displacement = null);
}
```

[Views.cs](../../src/UI/Views.cs)

## VideoFeed

Mission-scoped control of a drone camera or the mothership schematic signal.

```csharp
public sealed class VideoFeed
{
    public static GameEvent<VideoFeed> Changed { get; }
    public DroneHandle Drone { get; }
    public bool IsCurrent { get; }
    public bool Scheduled { get; }
    public float SecondsLeft { get; }
    public static VideoFeed Ship { get; }
    public SignalState State { get; }

    public ActionResult Restore();
    public ActionResult Schedule(float after, float seconds, float warning = 0);
}
```

[VideoFeed.cs](../../src/UI/VideoFeed.cs)

## SignalState

```csharp
public enum SignalState
{
    Online = 0,
    Warning = 1,
    Lost = 2,
}
```

[VideoFeed.cs](../../src/UI/VideoFeed.cs)

## Schematic

```csharp
public static class Schematic
{
    public static bool Visible { get; }

    public static ScreenMarker Mark(ModContext owner, DroneHandle drone, string label,
        Texture icon = null);
    public static ScreenMarker Mark(ModContext owner, Vector3 location, string label,
        Texture icon = null);
    // Combine hazard flags to draw while any match. None means always.
    public static SchematicLine Outline(ModContext owner, RoomHandle room, Color color,
        RoomHazard when = RoomHazard.None, float width = 2);
    public static SchematicLine Route(ModContext owner, Vector3[] points, Color color,
        float width = 2);
}
```

[Schematic.cs](../../src/UI/Schematic.cs)

## SchematicLine

Scene-owned route or room boundary in world coordinates.

```csharp
public sealed class SchematicLine : IDisposable
{
    public Color Color { get; set; }
    public int Count { get; }
    public bool IsCurrent { get; }
    public bool Visible { get; }
    public RoomHazard When { get; set; }

    public void Dispose();
    public void MovePoint(int index, Vector3 world);
    public Vector3 Point(int index);
}
```

[Schematic.cs](../../src/UI/Schematic.cs)
