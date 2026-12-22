# Modded runs

**Loading DuskersAPI automatically starts a modded run.** This applies even
when the API is the only plugin or your other mods only display information.
Press **F3** on the main menu to check the profile and backup status.

| | Without DuskersAPI | With DuskersAPI |
| --- | --- | --- |
| Windows folder under `Documents/My Games` | `Duskers` | `Duskers-Modded` |
| Campaign, daily and weekly saves | Original files | Separate files |
| Settings, aliases, boards and local records | Original files | Separate files |
| Steam scores, stats and achievements | Game defaults | Writes blocked |

The first modded launch starts fresh. Future launches reuse the same modded
folder. To return to your original campaign, close Duskers, disable DuskersAPI
and any dependent plugins, then restart. Keep both folders.

## What happens when mods change?

Before opening a save, DuskersAPI compares all loaded BepInEx plugin IDs
and versions with `Duskers-Modded/DuskersAPI.mods`. This includes the API
itself and read-only plugins.

| Change since the previous launch | Result |
| --- | --- |
| Same plugins, even in a different load order | Continue without rewriting the list |
| Only new plugins added | Record the additions and continue |
| A plugin is missing, upgraded or downgraded | Back up the whole modded profile, warn and continue with the current plugins |
| Existing profile with a missing or malformed plugin list | Back up the profile before recording the current list |

**[F3] Mods changed (backup saved)** means the game is still using
`Duskers-Modded`. The backup holds your progress from before the change.
`BepInEx/LogOutput.log` lists the differences and the full backup path.
An unchanged launch won't repeat the backup.

If a required backup fails, DuskersAPI requests that the game exit and
leaves the saved list intact. Check the log, free disk space and folder
permissions. Backups stay on disk until you remove them.

## Restore a backup

1. Close Duskers. Open `Duskers-Modded-Backups` beside `Duskers-Modded`.
   Find the dated folder shown in F3 or the log. A folder ending in
   `.partial` is incomplete.
2. If the backup contains `DuskersAPI.mods`, use it to identify the original
   plugin versions. Reinstall those versions to recreate that setup.
3. Rename your current `Duskers-Modded` folder to keep your newer progress.
   Copy the complete backup folder alongside it and name the copy
   `Duskers-Modded`. The save files should be directly inside the copy.
4. Restart Duskers. If the plugins still differ, the same checks run again.

## For mod authors

Declare `[BepInDependency(DuskersAPI.Plugin.PluginId)]` so DuskersAPI runs
first. Check `ModdedRun.IsActive` before installing gameplay hooks. Existing
calls to `ModdedRun.Enable()` still work and can be removed.

Wait until `Start` to access game files. During plugin `Awake`, BepInEx
is still loading the plugin list and `ModdedRun.ProfileDirectory` returns
null. After the check, `ModdedRun.BackupDirectory` and
`ModdedRun.CompatibilityWarning` describe this launch's backup, if any.

Protection stays active through shutdown. It covers the game's file helpers
and Steamworks stats API. Plugins that write files or submit scores through
other interfaces can bypass those protections.
