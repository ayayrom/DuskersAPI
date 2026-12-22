# Modded runs

**Loading DuskersAPI automatically starts a modded run.** This applies even
when the API is the only plugin or your other mods only display information.
Look for **[F3] Mods (isolated profile)** on the main menu.

| | Without DuskersAPI | With DuskersAPI |
| --- | --- | --- |
| Windows folder under `Documents/My Games` | `Duskers` | `Duskers-Modded` |
| Campaign, daily and weekly saves | Original files | Separate files |
| Settings, aliases, boards and local records | Original files | Separate files |
| Steam scores, stats and achievements | Game defaults | Writes blocked |

The first modded launch starts fresh. Future launches reuse the same modded
folder. To return to your original campaign, close Duskers, disable DuskersAPI
and any dependent plugins, then restart. Keep both folders. The API never
copies or merges your saves.

If protection fails, DuskersAPI logs the cause in `BepInEx/LogOutput.log`
and requests that the game exit. Check that `Duskers-Modded` is a writable
directory and that no other plugin opened a game file before DuskersAPI loaded.

## For mod authors

Declare `[BepInDependency(DuskersAPI.Plugin.PluginId)]` so DuskersAPI runs
first. Check `ModdedRun.IsActive` before installing gameplay hooks. Read
`ModdedRun.ProfileDirectory` for the active folder. Existing calls to
`ModdedRun.Enable()` still work and can be removed.

Protection stays active through shutdown. It covers the game's file helpers
and Steamworks stats API. Plugins that write files or submit scores through
other interfaces can bypass those protections.
