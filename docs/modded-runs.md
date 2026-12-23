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

## Choose which plugins load

Press **F3**, then **L** on the main menu. A load profile is a named list
of BepInEx plugins. All lists share the same protected `Duskers-Modded`
saves, settings and backups.

1. Press **S** and enter a new name to capture the currently loaded plugins.
2. Choose a list by number. Toggle a plugin by number to save the change.
   **Required** means another selected plugin needs it. DuskersAPI always
   loads. Optional dependencies only load when selected or otherwise required.
3. Press **U** to use the list and restart the game. New plugins stay off
   until added. Press **A** on the list page to load all installed plugins
   on the next restart. You can delete an unselected list with **D**.

Load profiles require the companion built at
`bin/Release/net35/patchers/DuskersAPI.Profiles.dll`. Install it in
`BepInEx/patchers/DuskersAPI`. Keep `DuskersAPI.dll` in
`BepInEx/plugins/DuskersAPI`. The build's `-p:InstallMod=true` installs both.
The companion filters discovery before BepInEx starts plugins. It leaves
DLLs and the discovery cache in place. The API's save isolation also works
without the companion.

Missing plugins appear in **L** under **W**. BepInEx still enforces dependency
versions and conflicts. When a selected list is unreadable the loader warns
and falls back to normal discovery. If a list prevents startup, close the
game and move `BepInEx/config/DuskersAPI-profiles/selected.txt` aside.
The usual backup rules above apply to the plugins actually loaded.

### Mod code

Use `ModProfiles` on the game thread. `Available` indicates a working
companion. `Current` is the active name and `Selected` is the next launch.
Null means normal discovery. `Installed` lists discovered plugin IDs, even
when disabled. `Names`, `Get(name)` and `Resolve(name)` return the lists,
explicit IDs and IDs including hard dependencies respectively.

```csharp
if (ModProfiles.Available)
{
    ModProfiles.Capture("Usual");
    ModProfiles.Save("Survey", new[] { mod.Id });
    ModProfiles.Select("Survey");
}
```

Run this from an explicit user action. Saving replaces an existing list
of that name. Use `ModProfiles.Select(null)` to clear the selection before
`ModProfiles.Delete(name)`.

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
