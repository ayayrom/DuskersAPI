# Give a drone a custom image

## Change drone 1 on the schematic

1. Pick a small PNG. You can use the [Locator icon](../tools/Thunderstore/icons/Locator.png)
   for a quick test.
2. Copy it beside `ShipNotes.dll` as `BepInEx/plugins/ShipNotes/pilot.png`.
   The build copies the DLL only, so include the image yourself.
3. Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
   Rebuild, restart and open the schematic in a mission.

```csharp
Api.MissionStarted.Subscribe(mod, mission =>
{
    var drone = World.FindDrone(1);
    if (drone == null) { Logger.LogWarning("Drone 1 is missing."); return; }
    var path = Path.Combine(Path.GetDirectoryName(Info.Location), "pilot.png");
    if (!File.Exists(path)) { Logger.LogWarning("Missing " + path); return; }

    var art = new AssetScope(mod);
    var icon = art.LoadTexture(File.ReadAllBytes(path));
    art.Skin(drone, icon, CameraMode.Schematic);
    Logger.LogInfo("Applied pilot.png to " + drone.Name);
});
```

Check drone 1 in both views. Only its healthy schematic image changes.
Omit `CameraMode.Schematic` to change both views. Duskers still supplies
the images for disabled, stunned and destroyed drones.

If the image is missing, look for the full path or an image decoding
error in `BepInEx/LogOutput.log`. `LoadTexture` accepts PNG or JPEG.
Use a transparent PNG to avoid a solid box around the drone.

## Add a short flash

For a burst at mission start, add this **inside the same callback** after
`art.Skin`. The eight particles last up to two seconds.

```csharp
var shader = Shader.Find("UI/Default");
if (shader != null && shader.isSupported)
{
    var paint = art.CreateMaterial(shader, icon, Color.yellow);
    art.Burst(drone.Position, paint, Color.yellow, count: 8, seconds: 2);
}
```

A shader needs `_MainTex` for the texture and `_Color` for the tint.
If the game lacks that shader, the example skips the flash.

## When to release assets

An `AssetScope` owns the objects it creates or loads. The default scope
ends on the next scene change, including a reload. Keep it alive while
you use the image. To restore the previous appearance early, call
`art.Dispose()`. Unity finishes destruction at the end of the frame.

Use `new AssetScope(mod, keepAcrossScenes: true)` for shared assets.
Both scopes end with the mod. Keep borrowed textures, fonts and materials
alive yourself.

| Goal | How |
| --- | --- |
| Turn an image into a sprite | `art.CreateSprite(icon, pixelsPerUnit: 32)` uses the whole texture and a centered pivot. |
| Build a mesh | `art.Model(vertices, triangles, material, uv)` accepts 3–65,535 vertices. Use zero-based triangle indices in groups of three and one UV per vertex if supplied. |
| Spawn a prefab | `art.LoadBundle(path)` loads a local bundle built for the game's Unity version and platform. Use `bundle.LoadAsset<GameObject>(name)` and `art.Spawn(prefab, position, Quaternion.identity)`. |
| Restyle a panel | `art.Theme(root, PanelStyle.HighContrast, background)` changes UI text and the optional background while preserving layout. |

[Asset methods](reference/assets.md#assetscope) · [Add sound](sound.md) · [Guide index](README.md)
