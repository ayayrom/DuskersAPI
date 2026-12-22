# Maps

Read `Maps.View` and subscribe to `Maps.ViewChanged`. Call
`Maps.SwitchTo(view)` while stationary on the map. Use these native levels.

| GalaxyMapState | Read | Action |
| --- | --- | --- |
| Universe | `Maps.Galaxies`, `Maps.Galaxy` | Inspect `Maps.Constellation(node)` and `Maps.Links(node)`. |
| StarSystems | `Maps.Systems`, `Maps.SelectedSystem` | `Maps.Select(system)` or `Maps.Preview(system)`. |
| Dungeons | `Maps.Locations`, `Maps.SelectedShip` | `Maps.Select(ship)` selects in the displayed system. |

`Maps.CurrentSystem` and `Locations` refer to the player's system. A preview
populates the remote system's `Dungeons` without a trip. For a jump use
[Travel](fleet-and-travel.md). `Maps.GateDestination(system)` returns the
galaxy at the other end of a connected stargate.

Read `VisitHistory` for the native star system path and `ship.HaveVisited`
for a specific location. Read `Maps.Note` and call `Maps.SetNote(text)` to
edit the native galaxy note. `Campaign.UniverseSeed` and `GalaxySeed` are
the active seeds. `Maps.SystemSeed(system)` is null until generation.

## Add a star system

Register before launching the campaign. Reapply the same ID on every load.
The callback runs before map nodes are created. The game generates ships
when the player opens the system.

```csharp
Maps.Building.Subscribe(mod, layout =>
{
    // Map units, measured from the centre of this galaxy.
    var at = new Vector2(-250, 100);
    if (!layout.Bounds.Contains(at)) return;
    var result = layout.AddSystem(mod.ContentIdFor("signal"), "Signal", at,
        out var system, derelicts: 2, stations: 1, outposts: 1, traders: 1);
    if (!result.Succeeded) Logger.LogInfo(result.Reason);
});
```

Keep centres at least 24 units apart. Use 1 to 16 locations per system
and a difficulty range between zero and one. Reacquire objects when the
map loads again. Existing map nodes and references can expire.

## Draw an icon

For a persistent Unity UI marker, call `Maps.Mark` on the loaded map.
It hides at other zoom levels and disappears when its scene or owner
unloads. Dispose it to remove it early.

```csharp
var marker = Maps.Mark(mod, Maps.CurrentSystem, "Home", Texture2D.whiteTexture);
marker.Label.color = Color.cyan;
marker.Offset = new Vector2(0, -18);
```

For custom drawing use the repaint event instead.

```csharp
Maps.Drawing.Subscribe(mod, canvas =>
{
    if (canvas.View == GalaxyMapState.StarSystems)
        canvas.Pin(Maps.CurrentSystem, "Home", Color.cyan);
});
```

Pass a texture as the fourth argument for an icon. Use
`canvas.Project(location, out var point)` for custom IMGUI drawing.
Coordinates start at the top left of the screen. Repaint callbacks
depend on rendering. Keep simulation changes outside them.
