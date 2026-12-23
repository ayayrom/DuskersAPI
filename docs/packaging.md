# Local Thunderstore packages

These development ZIPs target the **32-bit Windows game** with BepInEx
5.4.23.6. The build keeps the loader, API and mods separate. It follows
Thunderstore's [package format](https://wiki.thunderstore.io/mods/creating-a-package)
and [BepInEx directory layout](https://wiki.thunderstore.io/mods/packaging-your-mods).
The installation check uses a clean copy of Duskers. Mod manager routing
and publication to a Duskers community remain unverified.

## Build

Use .NET SDK 10 at the repository root. Set `DUSKERS_GAME_DIR` if needed.
Pass the original [BepInEx Windows x86 ZIP](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6).
Keep `Local` as the dependency namespace for testing. A team preparing its
own archives can replace it with the team name.

```powershell
dotnet run --project tools/Thunderstore -c Release -- --team Local --loader "C:\Downloads\BepInEx_win_x86_5.4.23.6.zip"
dotnet run --project tests/Integration/Runner -c Release -- --packages
```

The first command verifies the upstream ZIP, builds the plugin DLLs and
writes five archives under `bin/Release/Thunderstore`. The first build
fetches [pinned licenses and Doorstop source](../tools/Thunderstore/sources.txt)
into `obj/package-sources`. Subsequent builds check the cached files
against the same SHA-256 digests. The tool has no upload step.

| ZIP | Requires | Copy into a clean game directory |
| --- | --- | --- |
| `DuskersLoader.zip` | 32-bit Windows Duskers | `BepInEx`, `winhttp.dll`, `.doorstop_version`, `doorstop_config.ini` |
| `DuskersAPI.zip` | DuskersLoader | `BepInEx` with the API plugin and profile patcher |
| `Locator.zip` | DuskersAPI | `BepInEx` with the `whereis` command mod |
| `HazardWatch.zip` | DuskersAPI | `BepInEx` with radiation warnings |
| `HoldPosition.zip` | DuskersAPI | `BepInEx` with the Shift+F7 shortcut |

## Check the installation

The second command compares each ZIP entry to the build inputs and
installs the runtime files in a fresh [test fixture](verification.md#installed-game).
It checks the profile patcher, automatic modded saves and all three mods
through a mission and extraction. Rebuild the ZIPs if the DLLs change.
Run `dotnet run --project tools/Thunderstore -c Release -- --self-test`
to check packaging rules without a game installation or network access.

For manual installation, close the game and merge the listed folders in
dependency order. Back up any existing configuration first. The loader
contains the MonoBehaviour startup setting for this game. Keep one copy
of each plugin. The development API still reports 0.2.1, so use the API
and patcher from the same build. Verify [modded saves](modded-runs.md)
with F3 before opening a campaign.
