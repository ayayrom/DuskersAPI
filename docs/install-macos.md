# Install DuskersAPI 2.2.4 on macOS

Use this package with the [macOS build of Duskers](https://steamdb.info/depot/254322/).
The package includes a universal loader. The game itself must already run
on your Mac. Live gameplay with this
package still needs verification.

## 1. Copy the files beside the app

Close Duskers. Browse the game's local files in Steam. Find the folder
containing `Duskers_mac.app`. Finder may hide the `.app` extension.
Keep the app bundle intact and extract the release archive elsewhere.

1. Open `DuskersLoader-5.4.23.6-macos-universal.zip`. Copy `BepInEx`,
   `libdoorstop.dylib`, `run_bepinex.sh` and `.doorstop_version` into
   the folder **beside** the app. If BepInEx 5.4.23.6 is already installed,
   keep it.
2. Merge `BepInEx` from `DuskersAPI-2.2.4.zip` into that same folder. Choose
   **Merge** in Finder so the loader's `core` folder stays in place.
   The ZIP includes `BepInEx/config/BepInEx.cfg` with `Type = MonoBehaviour`.
   If you've customized that file, copy only the `[Preloader.Entrypoint]`
   section into your config, replacing the existing section if present.
3. In Terminal, open the game folder and run both commands below.

```sh
chmod u+x run_bepinex.sh
pwd
```

## 2. Launch through Steam

In **Properties → General → Launch Options**, replace the example directory
below with the one printed by `pwd`. Keep the quotes around the full path.

```text
"/Users/you/Library/Application Support/Steam/steamapps/common/Duskers/run_bepinex.sh" %command%
```

For a standalone copy, run `./run_bepinex.sh ./Duskers_mac.app` in the game folder.

## 3. Check before opening a campaign

Press **F3** at the main menu. Use **Fn+F3** if your keyboard reserves F3.
Look for **DuskersAPI 2.2.4** and **Modded profile**. Loading the API starts
a separate profile. If the menu is missing, check `BepInEx/LogOutput.log`
and the [macOS Steam launch settings](https://docs.bepinex.dev/articles/advanced/steam_interop.html).

When upgrading, replace both DLLs even if their dates look old. Check
for `Loading [DuskersAPI 2.2.4]` in the log. If it still reports an older
version, [refresh the plugin cache](https://github.com/ayayrom/DuskersAPI/blob/main/docs/compatibility.md#an-upgrade-still-shows-the-old-version).

To try a command, close Duskers, merge `BepInEx` from `Locator-1.0.0.zip`,
restart and enter `whereis 1 2` in a mission. To play unmodded again,
clear the launch option and start Duskers normally. Keep both save folders.
