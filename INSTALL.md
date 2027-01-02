# Install DuskersAPI 2.2.3 on Windows

Using another platform? Follow the guide in your ZIP for
[native Linux](https://github.com/ayayrom/DuskersAPI/blob/main/docs/install-linux.md),
[macOS](https://github.com/ayayrom/DuskersAPI/blob/main/docs/install-macos.md)
or [Proton and Steam Deck](https://github.com/ayayrom/DuskersAPI/blob/main/docs/install-proton.md).

Use the 32-bit Windows build of Duskers 1.205. Close the game and open the
folder containing `Duskers.exe`. Extract downloads to a temporary folder
first, then copy the files listed below. Playing with the ZIPs requires no SDK.

**Your first modded launch starts a separate campaign.** DuskersAPI uses
`Documents/My Games/Duskers-Modded`, even when it is the only plugin.
Your original campaign stays in `Documents/My Games/Duskers`. Steam
leaderboard, statistics and achievement writes are disabled in modded runs.

## 1. Set up the loader

**Clean installation.** Open `DuskersLoader-5.4.23.6-win-x86.zip` and copy
`BepInEx`, `winhttp.dll`, `.doorstop_version` and `doorstop_config.ini` next
to `Duskers.exe`. The loader ZIP includes third-party notices and source
under `licenses`.

**Already using BepInEx 5.4.23.6 x86?** Keep your existing loader.

## 2. Install the API

Merge `BepInEx` from `DuskersAPI-2.2.3.zip` into the game folder.
The ZIP includes `BepInEx/config/BepInEx.cfg` with the correct entry point.
If you've customized that file, keep your copy and update only this section.

```ini
[Preloader.Entrypoint]
Assembly = UnityEngine.dll
Type = MonoBehaviour
Method = .cctor
```

Check that both DLLs are present exactly once.

```text
BepInEx/plugins/DuskersAPI/DuskersAPI.dll
BepInEx/patchers/DuskersAPI/DuskersAPI.Profiles.dll
```

Start Duskers and press **F3** at the main menu. Look for **Modded profile**
and **DuskersAPI 2.2.3**. If F3 does nothing, check the entry point above,
the two DLL paths and `BepInEx/LogOutput.log`.

When upgrading, replace both DLLs even if their dates look old. Check
for `Loading [DuskersAPI 2.2.3]` in the log. If it still reports an older
version, [refresh the plugin cache](https://github.com/ayayrom/DuskersAPI/blob/main/docs/compatibility.md#an-upgrade-still-shows-the-old-version).

## 3. Try a mod

The API supplies the hooks. Each example below is optional. Close Duskers,
merge the chosen ZIP's `BepInEx` folder into the game directory, then restart.
If a named load profile is active, enable the plugin in **F3 → L** and restart.

| ZIP | Try this in a mission |
| --- | --- |
| `Locator-1.0.0.zip` | Enter `whereis 1 2` to see each drone's room. |
| `HazardWatch-1.0.0.zip` | Check for a warning and a yellow outline when radiation reaches a discovered room. |
| `HoldPosition-1.0.0.zip` | Select a moving drone and press **Shift+F7** outside the terminal input to cancel its route. |

## Saves and removal

DuskersAPI carries over vanilla settings, aliases, custom drone names and
boards. Campaigns and challenge saves stay separate. Plugin changes appear
in the log. Version 2.0.0 leaves existing backups alone and no longer makes
or restores them. Mods that use the removed backup methods need an update.

To return to your original campaign, close Duskers and move the two
`DuskersAPI` folders above and dependent plugins outside the game folder.
Keep both save folders. Restart the game.

For more help see [saves and recovery](https://github.com/ayayrom/DuskersAPI/blob/main/docs/modded-runs.md)
or [build your own mod](https://github.com/ayayrom/DuskersAPI/blob/main/docs/starters.md).
