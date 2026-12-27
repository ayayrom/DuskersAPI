# Modded runs

**Your original campaign is still there.** Loading DuskersAPI automatically
starts a separate modded run, even if the API is your only plugin. The first
launch starts fresh. Later launches pick up your modded saves.

On Windows, open `Documents/My Games` to find these folders.

| Folder | What it holds |
| --- | --- |
| `Duskers` | Your original campaign, settings and local records. |
| `Duskers-Modded` | Modded campaigns, daily and weekly saves, settings, aliases, boards and records. |

To **return to your original campaign**, close the game, disable DuskersAPI
and dependent plugins, then restart. Keep both save folders. While the API
is loaded it blocks Steam leaderboard, statistics and achievement writes.

## What carries over?

On startup DuskersAPI reads your vanilla options, `config.txt`, shortcuts
in `alias.txt`, custom names in `dronenames.txt` and XML files directly in
`GameBoards`. This works with the API alone. A session slot inherits from
your modded profile each time you open it.

- New entries appear on the next launch. Changes to an inherited setting,
  shortcut or board follow the source until you edit the local copy.
  New drone names join your list. Existing drones keep their names.
- Changes in the modded profile stay there. Session edits stay in their slot.
  Removing a source entry does not erase a local copy.
- Campaigns, challenge progress, scores, discoveries and statistics remain
  separate. Only recognized game options transfer from `gamesave.txt`.

## What happens when mods change?

Press **F3** for the active plugin list. DuskersAPI compares loaded plugin
IDs and versions with `DuskersAPI.mods` in the active profile. A missing
plugin, a changed version or an unreadable list produces a warning in
`BepInEx/LogOutput.log`. The list updates and play continues.

DuskersAPI 2.0.0 leaves backup management to the player. If you want a
recovery copy before switching mods or resetting a campaign, close Duskers
and copy the entire `Duskers-Modded` folder somewhere safe.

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

Invalid numbers and out-of-range values leave the previous setting in place.
If the game can still write files after a fatal error, look for
`DuskersAPI-crash-*.log` in the modded folder.

## Choose which plugins load

A load profile is a named list of plugins. **All lists share the same modded
saves.**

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

Version 2.0.0 ignores earlier backup folders and queued restore requests.
You can still recover an existing copy manually.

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

To log the active list and any compatibility warning, add this to `Setup`.

```csharp
Logger.LogInfo("Plugins: " + (ModProfiles.Current ?? "all installed"));
if (ModdedRun.CompatibilityWarning != null)
    Logger.LogWarning(ModdedRun.CompatibilityWarning);
```

`ModProfiles.Selected` names the list for the next launch. Use
[ModProfiles](reference/profiles.md#modprofiles) to capture, resolve or
select a list in response to a player action. Saving with an existing name
replaces that list. Select `null` to clear the selection before deleting it.

Protection covers the game's own file helpers and Steamworks stats API
through shutdown. A plugin using other file or score interfaces can bypass it.

[Store your mod's data](storage.md) · [Guide index](README.md)
