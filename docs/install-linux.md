# Install DuskersAPI 2.2.3 on native Linux

Use this package when Steam runs a Linux executable. If you run `Duskers.exe`
through Proton, use the [Proton and Steam Deck package](https://github.com/ayayrom/DuskersAPI/blob/main/docs/install-proton.md).
Native Linux gameplay still needs verification.

## 1. Choose one loader

Close the game. In Steam, browse Duskers' local files. Look for
`Duskers_linux_Data` and the [executable Steam launches](https://steamdb.info/app/254320/config/).
Extract the release archive outside that folder.

| Game executable | Loader ZIP |
| --- | --- |
| `Duskers_linux.x86_64` or `Duskers.x86_64` | `DuskersLoader-5.4.23.6-linux-x64.zip` |
| `Duskers_linux.x86` or `Duskers.x86` | `DuskersLoader-5.4.23.6-linux-x86.zip` |

Both can be present. Use x64 for the 64-bit game. Install only one loader
because both provide a file named `libdoorstop.so`.

## 2. Install and launch

1. Copy `BepInEx`, `libdoorstop.so`, `run_bepinex.sh` and `.doorstop_version`
   from that loader ZIP beside the game executable. If you already use
   BepInEx 5.4.23.6, keep your matching loader.
2. Merge `BepInEx` from `DuskersAPI-2.2.3.zip` into the same directory.
   This adds the API under `plugins` and its profile patcher under `patchers`.
   The ZIP includes `BepInEx/config/BepInEx.cfg` with `Type = MonoBehaviour`.
   If you've customized that file, copy only the `[Preloader.Entrypoint]`
   section into your config, replacing the existing section if present.
3. Open a terminal in the game folder and run `chmod u+x run_bepinex.sh`.
4. In Steam's **Properties → General → Launch Options**, enter
   `./run_bepinex.sh %command%`. Launch Duskers through Steam.

For a standalone copy, pass the executable to the script. For example,
run `./run_bepinex.sh ./Duskers_linux.x86_64` from the game folder.

## 3. Check the modded profile

Before opening a campaign, press **F3** at the main menu. Look for
**Modded profile** and **DuskersAPI 2.2.3**. Loading the API starts a
separate profile even without other mods. If F3 does nothing, check
`BepInEx/LogOutput.log`, the loader architecture and the
[Steam launch settings](https://docs.bepinex.dev/articles/advanced/steam_interop.html).

When upgrading, replace both DLLs even if their dates look old. Check
for `Loading [DuskersAPI 2.2.3]` in the log. If it still reports an older
version, [refresh the plugin cache](https://github.com/ayayrom/DuskersAPI/blob/main/docs/compatibility.md#an-upgrade-still-shows-the-old-version).

To try a command, close the game, merge `BepInEx` from `Locator-1.0.0.zip`
and restart. Enter `whereis 1 2` in a mission. To play unmodded again,
remove the launch option and start Duskers normally. Keep both save folders.
