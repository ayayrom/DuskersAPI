# Visual assets

Create an `AssetScope` on the game thread after API startup. Keep the scope
while its assets are in use. The default scope ends when the active scene
changes, even on a reload with the same name. Use `new AssetScope(mod, true)`
for shared resources. Both scopes end on mod disposal. Call `Dispose()` to
release a group early. Unity finishes destroying objects at frame end.

```csharp
var art = new AssetScope(mod);
var icon = art.LoadTexture(File.ReadAllBytes(path));
var sprite = art.CreateSprite(icon, pixelsPerUnit: 32);
var pilot = World.FindDrone(1);
if (pilot != null)
{
    art.Skin(pilot, icon, CameraMode.Schematic);
    var shader = Shader.Find("UI/Default");
    if (shader != null && shader.isSupported)
    {
        var paint = art.CreateMaterial(shader, icon, Color.yellow);
        art.Burst(pilot.Position, paint, Color.yellow, count: 8, seconds: 2);
    }
}
```

Use PNG or JPEG for textures. Sprites cover the full texture with a centered
pivot. A material needs `_MainTex` to accept a texture and `_Color` to accept
a tint. Bursts are one-shot effects. Their objects expire after the particles.

- `art.Model(vertices, triangles, material, uv)` builds a mesh and a rendered
  object. Supply 3 to 65,535 vertices, zero-based triangle indices in groups
  of three, and optionally one UV per vertex. Normals and bounds are calculated.
- `art.LoadBundle(path)` reads a local Unity asset bundle. Build for the
  game's Unity version and target platform. Load a prefab with
  `bundle.LoadAsset<GameObject>(name)`, then use
  `art.Spawn(prefab, position, Quaternion.identity)`. A bundle can also supply
  shaders, materials and fonts. Keep the bundle's scope alive while using
  any of its contents. The scope unloads it on disposal.
- `Skin` changes the drone's healthy image. Omit the view to affect both.
  Damage, stun and death graphics remain under game control.
- `art.Theme(root, PanelStyle.HighContrast, background)` sets the color,
  size and optional font of Unity UI text under a chosen GameObject. Pass
  a background graphic to tint it too. Layout and scale stay unchanged.
  Skins and themes restore the previous values when released. Multiple mods
  can remove layers in either order. An intervening game edit is preserved.

Keep borrowed textures, materials and fonts alive at least as long as the
objects using them. Scopes destroy only what they create or load.
