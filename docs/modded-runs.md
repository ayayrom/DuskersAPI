# Modded runs

Gameplay mods can call `ModdedRun.Enable()` to start Duskers with a separate
profile. Installing DuskersAPI, reading a mission or registering a terminal
command leaves the normal profile in use.

## For players

Look for **[F3] Mods (isolated profile)** on the main menu. The first modded
launch starts fresh. Your usual campaign is still in its original folder.

| | Normal launch | A plugin calls `Enable()` |
| --- | --- | --- |
| Windows profile under `Documents/My Games` | `Duskers` | `Duskers-Modded` |
| Campaign, daily and weekly saves | Original files | Separate files |
| Settings, aliases, boards and local records | Original files | Separate files |
| Steam scores, stats and achievements | Game defaults | Writes blocked |

All opted-in mods share one profile. To return to your usual saves, close
Duskers, disable the plugins that request isolation and restart. Keep both
folders. The API never copies or merges their contents.

## For mod authors

Use the development build. Add `[BepInDependency(DuskersAPI.Plugin.PluginId)]`
to your BepInEx plugin and call `Enable()` first in `Awake`.

```csharp
private void Awake()
{
    try
    {
        DuskersAPI.ModdedRun.Enable();
    }
    catch (System.Exception error)
    {
        Logger.LogError(error);
        enabled = false;
        return;
    }

    // Install gameplay hooks here, after protection succeeds.
    Logger.LogInfo(DuskersAPI.ModdedRun.ProfileDirectory);
}
```

The first call must run on the plugin startup thread before the game opens
its files. Calling from a command handler or `Mission.Loaded` is too late.
Subsequent calls reuse the active profile. Protection lasts through shutdown,
including saves made after a plugin's `OnDestroy`.

`ModdedRun.IsActive` reports whether the API enabled isolation. The API
cannot detect every third-party mod or intercept a plugin that writes files
or submits scores directly outside the game's file and Steamworks helpers.
