# Install DuskersAPI 2.2.4 with Proton or Steam Deck

Use this download when Steam launches the Windows game through Proton.
If you see `Duskers_linux.x86_64` or `Duskers_linux.x86` and are running the
native version, use the [Linux package](https://github.com/ayayrom/DuskersAPI/blob/main/docs/install-linux.md).
Live Proton and Steam Deck gameplay still needs verification.

## 1. Install the Windows loader

Close Duskers. On Steam Deck, switch to Desktop Mode for file management.
Browse the game's local files and look for `Duskers.exe` and `Duskers_Data`.
Extract the release archive outside the game folder.

1. Copy `BepInEx`, `winhttp.dll`, `doorstop_config.ini` and `.doorstop_version`
   from `DuskersLoader-5.4.23.6-win-x86.zip` beside `Duskers.exe`.
   The 32-bit loader matches the Windows game even on a 64-bit host.
   If you already have that loader, keep it.
2. Merge `BepInEx` from `DuskersAPI-2.2.4.zip` into the game folder. The
   plugin and profile patcher belong in `BepInEx/plugins/DuskersAPI` and
   `BepInEx/patchers/DuskersAPI` respectively.
   The ZIP includes `BepInEx/config/BepInEx.cfg` with `Type = MonoBehaviour`.
   If you've customized that file, copy only the `[Preloader.Entrypoint]`
   section into your config, replacing the existing section if present.

## 2. Tell Proton to load winhttp

In Steam's **Properties → General → Launch Options**, enter this line.
Keep a copy of any existing launch options first.

```text
WINEDLLOVERRIDES="winhttp=n,b" %command%
```

Start Duskers from Steam. Check **F3** at the main menu for **Modded profile**
and **DuskersAPI 2.2.4** before opening a campaign. On Steam Deck, assign
F3 to a back button in Steam Input or use an external keyboard.
If the menu is missing, check `BepInEx/LogOutput.log` and the
[BepInEx Proton guide](https://docs.bepinex.dev/articles/advanced/proton_wine.html).

When upgrading, replace both DLLs even if their dates look old. Check
for `Loading [DuskersAPI 2.2.4]` in the log. If it still reports an older
version, [refresh the plugin cache](https://github.com/ayayrom/DuskersAPI/blob/main/docs/compatibility.md#an-upgrade-still-shows-the-old-version).

Loading the API starts a separate modded profile. To try a command, close
the game, merge `BepInEx` from `Locator-1.0.0.zip`, restart and enter
`whereis 1 2` in a mission. To play unmodded again, close Duskers, restore
your previous launch options and move the API, patcher and dependent mods
outside the game folder. Keep both save folders.
