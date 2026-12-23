# Mark a star system on the map

## Draw an icon

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
On the campaign map, zoom out to **Star Systems**. A cyan `You are here`
label should follow your current system. Zoom in to hide it.

```csharp
Maps.Drawing.Subscribe(mod, canvas =>
{
    if (canvas.View == GalaxyMapState.StarSystems && Maps.CurrentSystem != null)
        canvas.Pin(Maps.CurrentSystem, "You are here", Color.cyan);
});
```

Pass a texture as the fourth argument for an icon. For custom drawing,
`canvas.Project(location, out var point)` gives screen pixels measured
from the top left. The game calls this handler on repaint. Keep gameplay
changes out of it.

To **pin a fixed place** instead, use this in **Setup**. On returning to
the map, it labels the system where you arrived. The marker stays there
when you jump elsewhere in this scene.

```csharp
Campaign.MapReady.Subscribe(mod, player =>
{
    if (Maps.CurrentSystem == null || Maps.View == GalaxyMapState.None) return;
    var marker = Maps.Mark(mod, Maps.CurrentSystem, "Arrival", Texture2D.whiteTexture);
    marker.Label.color = Color.cyan;
    marker.Offset = new Vector2(0, -18);
});
```

A marker hides at other zoom levels. Dispose it to remove it early.
Changing scenes or unloading the mod clears it automatically.

## Select a destination

| Map level | What you can do |
| --- | --- |
| `Universe` | Read `Maps.Galaxies`, `Maps.Constellation(node)` and `Maps.Links(node)`. |
| `StarSystems` | Pick from `Maps.Systems`. `Maps.Select(system)` changes the selection. `Maps.Preview(system)` loads its ships without a trip. |
| `Dungeons` | Use `Maps.Select(ship)` on a ship in the displayed system. |

`Maps.ViewChanged` reports zoom changes. Call `Maps.SwitchTo(view)` while
stationary. After a preview, read the other system's `Dungeons`.
`Maps.Locations` still describes the player's current system.
Use [Travel](fleet-and-travel.md#travel) to actually move.

`Maps.VisitHistory` records the path between systems. Check `ship.HaveVisited`
for one location. `Maps.GateDestination(system)` finds the galaxy at the
other end of a connected gate. `Maps.SystemSeed(system)` is null until
generation.

## Add a star system

This changes the galaxy each time it loads. Use a test campaign. In
**Setup**, register a system called Signal with five locations. Check the
Star Systems map after loading. The game generates its ships when you open it.

```csharp
Maps.Building.Subscribe(mod, layout =>
{
    var at = new Vector2(-250, 100);
    var result = layout.AddSystem(mod.ContentIdFor("signal"), "Signal", at,
        out var system, derelicts: 2, stations: 1, outposts: 1, traders: 1);
    if (!result.Succeeded) Logger.LogWarning(result.Reason);
});
```

If Signal is missing, check the log. Coordinates are relative to the galaxy
center. Choose a point inside `layout.Bounds` at least 24 units from other
systems. Use 1–16 locations and difficulty values between zero and one.
Keep the ID stable across loads and look up fresh map objects after reloading.

[Map methods](reference/campaign.md#maps) · [Campaigns](campaign.md) · [Guide index](README.md)
