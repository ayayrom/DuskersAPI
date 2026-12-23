# Build and test local Thunderstore ZIPs

These packages target **32-bit Windows Duskers** with BepInEx 5.4.23.6.
The build creates files on your computer. It doesn't publish them.
Installation through a mod manager still needs testing.

If you just want to play or write a mod, use the
[normal install command](../README.md#building-from-source).
If you already have the ZIPs, [install them in order](#install-the-zips).

## Build

1. Set up the [API build](../README.md#building-from-source). Keep the
   original [BepInEx Windows x86 ZIP](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6).
2. Open a terminal in the folder containing `DuskersAPI.csproj`. Set
   `DUSKERS_GAME_DIR` if the build finds the wrong game.
3. Run the command below, replacing the download path with your ZIP's path.

```powershell
dotnet run --project tools/Thunderstore -c Release -- --team Local --loader "C:\Downloads\BepInEx_win_x86_5.4.23.6.zip"
```

Look in `bin/Release/Thunderstore` for the five ZIPs below. Keep `Local`
as the dependency namespace for testing. Teams preparing their own builds
can substitute their team name.

The tool checks the loader archive before building. On the first run it
downloads [licenses and Doorstop source](../tools/Thunderstore/sources.txt)
into `obj/package-sources`. Later builds verify the cached files.

## Install the ZIPs

Close Duskers. For a clean game folder, copy the listed runtime files next
to `Duskers.exe` in the order shown. Merge the `BepInEx` folders. If you're
updating an installation, back up existing configuration first and keep one
copy of each plugin. Use the API and patcher from the [same build](compatibility.md).

| ZIP | What to copy | How to check it |
| --- | --- | --- |
| `DuskersLoader.zip` | `BepInEx`, `winhttp.dll`, `.doorstop_version` and `doorstop_config.ini` | After launch, look for `BepInEx/LogOutput.log`. |
| `DuskersAPI.zip` | `BepInEx` with the API and profile patcher | At the main menu, **F3** shows the [modded profile](modded-runs.md). |
| `Locator.zip` | `BepInEx` | In a mission, `whereis 1 2` shows two locations. |
| `HazardWatch.zip` | `BepInEx` | Radiation in a known room triggers a yellow outline and a notice. |
| `HoldPosition.zip` | `BepInEx` | Select a moving drone and press **Shift+F7** outside the command line. |

The last three are optional mods. The loader includes the startup setting
Duskers needs. If a mod is missing after restart, check **F3 → L** for a
named load profile.

## Check the installation

To test the packages without installing them into your own game, run this
from the repository root after building the ZIPs.

```sh
dotnet run --project tests/Integration/Runner -c Release -- --packages
```

The runner compares the archives with the build outputs, then installs the
runtime files into a [disposable game copy](verification.md#installed-game).
It checks profile protection, the patcher and all three mods through
extraction. On Windows look for `1/1 Windows scenarios passed.`
If a DLL differs, rebuild all five ZIPs before retrying.

To check packaging rules offline without a game installation, use
`dotnet run --project tools/Thunderstore -c Release -- --self-test`.

[Package format](https://wiki.thunderstore.io/mods/creating-a-package) ·
[Folder layout](https://wiki.thunderstore.io/mods/packaging-your-mods) · [Guide index](README.md)
