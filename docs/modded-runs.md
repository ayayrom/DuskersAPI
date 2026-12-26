# Modded runs

**Your original campaign is still there.** Loading DuskersAPI automatically
starts a separate modded run, even if the API is your only plugin. The first
launch starts fresh. Later launches pick up your modded saves.

On Windows, open `Documents/My Games` to find these folders.

| Folder | What it holds |
| --- | --- |
| `Duskers` | Your original campaign, settings and local records. |
| `Duskers-Modded` | Modded campaigns, daily and weekly saves, settings, aliases, boards and records. |
| `Duskers-Modded-Backups` | Dated copies of the modded profile when a backup was needed. |

To **return to your original campaign**, close the game, disable DuskersAPI
and dependent plugins, then restart. Keep both save folders. While the API
is loaded it blocks Steam leaderboard, statistics and achievement writes.

## What happens when mods change?

If you see **[F3] Mods changed (backup saved)**, you can keep playing with
the current mods. A copy of your progress from before the change is available
if something looks wrong. Press **F3** for the backup name. Look in
`BepInEx/LogOutput.log` for the changed plugins and full backup path.

| Since the previous launch | What happens before the save opens |
| --- | --- |
| Same plugins and versions, even in a different order | Continue without another backup. |
| Only new plugins | Record the additions and continue. |
| Missing plugin, upgrade or downgrade | Back up the full modded profile, warn you and continue. |
| Existing profile with a missing or damaged plugin list | Back up the profile before replacing the list. |

The check uses the IDs and versions of all loaded BepInEx plugins, including
DuskersAPI, in `Duskers-Modded/DuskersAPI.mods`. If a required backup fails,
the API requests a game exit and preserves the previous list. Check the log,
disk space and folder permissions before retrying.

On Windows a short file lock can prevent a backup or restore directory
from being renamed. The API retries that rename after 25, 50 and 75 ms
while the source still exists and the destination remains free. The
maximum extra wait is 150 ms per rename. A persistent failure still
stops the operation. A folder ending in `.partial` is incomplete.

## Use the F3 menu

At the main menu press **F3**. Look for **Modded profile** at the top.

| I want to… | Press |
| --- | --- |
| Find a mod | **F**, then its name, ID or author. **C** clears the filter. |
| See other pages | **N** for next, **P** for previous. |
| Edit a setting | The number beside the mod, then the setting. Some plugins read settings only on startup. |
| Check dependencies and load order | The mod's number, then **I**. |
| Investigate startup errors or shared Harmony patches | **D** for diagnostics. Also check `BepInEx/LogOutput.log`. |
| Change the plugin list | **L** for [load profiles](#choose-which-plugins-load). |
| Recover a campaign | **R** to [restore a backup](#restore-a-backup). |

Invalid numbers and out-of-range values leave the previous setting in place.
If the game can still write files after a fatal error, look for
`DuskersAPI-crash-*.log` in the modded folder.

## Choose which plugins load

A load profile is a named list of plugins. **All lists share the same modded
saves.** Switching lists can trigger the backup described above.

1. Press **F3 → L**. Compare **Now** with **On restart**.
2. To make a new list, press **S** and name it. This copies the plugins
   currently loaded. To change an existing list, choose its number.
3. Select a plugin by number to switch it on or off. Each toggle saves.
   **Required** means an enabled mod needs that plugin. DuskersAPI always loads.
4. Press **U** to use the list. Restart Duskers and check **F3** again.

Newly installed mods stay off until you enable them in a named list.
On the list page **A** loads all installed plugins on restart. **W** shows
warnings. Inside an unselected list, **D** deletes the list and keeps the
plugin files and saves.

**Missing load profiles?** Check for
`BepInEx/patchers/DuskersAPI/DuskersAPI.Profiles.dll`. The
[install command](../README.md#building-from-source) installs this companion
and the API together. Save isolation still works with the API alone.
If a list prevents startup, close the game and move
`BepInEx/config/DuskersAPI-profiles/selected.txt` aside. The next launch
uses normal plugin discovery. BepInEx still checks dependencies and conflicts.

## Restore a backup

1. At the main menu press **F3 → R**, select a dated backup and confirm.
2. Check **Restore on restart** in F3. To cancel, return to the restore page
   and press **C** before closing the game.
3. Restart. The API copies the backup into place and moves your newer
   profile to the backup folder. It keeps the original backup too.

Restoring a save leaves installed DLLs and BepInEx configuration alone.
To recreate the old setup, use `DuskersAPI.mods` inside the backup to find
the original versions. If the installed plugins differ, the usual backup
and warning run again. Backups stay on disk until you remove them.

### Manual restoration

If the game cannot read a queued backup, close it and move
`Duskers-Modded-Backups/restore.txt` aside to cancel the request.
If the profile itself is missing or unusable, restore it as follows.

1. With Duskers closed, find the dated backup in `Duskers-Modded-Backups`.
   Skip folders ending in `.partial`. They are incomplete.
2. Rename any existing `Duskers-Modded` folder to keep the newer progress.
3. Copy the complete backup beside it and name the copy `Duskers-Modded`.
   Check that the save files are directly inside the copy.
4. Restart and check **F3** before opening your campaign.

## For mod authors

Declare `[BepInDependency(DuskersAPI.Plugin.PluginId, "1.0.0")]`. Wait for
[Setup](starters.md#how-to-use-the-examples) before reading
`ModdedRun.ProfileDirectory`. It can be null in `Awake`. There's no need
to call `ModdedRun.Enable()`. Existing calls check activation.

To log the active list and any backup from this launch, add this to `Setup`.

```csharp
Logger.LogInfo("Plugins: " + (ModProfiles.Current ?? "all installed"));
if (ModdedRun.BackupDirectory != null)
    Logger.LogWarning(ModdedRun.CompatibilityWarning + " " + ModdedRun.BackupDirectory);
```

`ModProfiles.Selected` names the list for the next launch. Use
[ModProfiles](reference/profiles.md#modprofiles) to capture, resolve or
select a list in response to a player action. Saving with an existing name
replaces that list. Select `null` to clear the selection before deleting it.

Protection covers the game's own file helpers and Steamworks stats API
through shutdown. A plugin using other file or score interfaces can bypass it.

[Store your mod's data](storage.md) · [Guide index](README.md)
