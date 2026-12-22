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

## Use the F3 menu

- Press **F** to find a plugin by name, ID or author. Press **C** to clear the filter.
- Select a numbered plugin to edit its BepInEx settings. **I** shows the
  description, dependency checks and load order. Metadata depends on the plugin.
- Invalid numbers and values outside declared ranges leave the previous setting
  in place. Restart after editing a plugin that reads its settings only at startup.
- **D** shows startup errors, shared Harmony targets and API diagnostics.
  A native fatal error during play also writes a local
  `DuskersAPI-crash-*.log` in the modded profile when the game can still write files.

## Restore a backup

Press **F3** on the main menu, then **R**. Choose a dated backup and
confirm. The game keeps using the current profile until the next launch.
Use **C** on the restore page to cancel before closing the game.

On restart, DuskersAPI stages a copy of the backup, moves the current
profile into the backup folder, and activates the staged copy. The
original backup remains available. If installed plugins differ from the
restored list, the usual backup and warning run again. Plugin binaries
and BepInEx configuration files are outside the profile.

If startup cannot read a queued backup, close Duskers and move
`Duskers-Modded-Backups/restore.txt` aside to cancel the request.
If the current profile is missing, restore a complete backup manually.

### Manual restoration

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
