# Build and test DuskersAPI packages

## Choose a download

Choose the archive for the game executable. Extract it outside the game
folder and open `INSTALL.md`. Each archive also contains the API, profile
patcher, three optional mods, project templates and checksums.

| Game | Archive | Install |
| --- | --- | --- |
| Windows `Duskers.exe`, including on 64-bit Windows | `DuskersAPI-2.2.4-Windows-x86.zip` | [Windows](../INSTALL.md) |
| Native Linux, including native play on Steam Deck | `DuskersAPI-2.2.4-Linux.zip` | [Choose the x64 or x86 loader](install-linux.md) |
| `Duskers_mac.app` | `DuskersAPI-2.2.4-macOS.zip` | [macOS](install-macos.md) |
| Windows `Duskers.exe` on Linux or Steam Deck | `DuskersAPI-2.2.4-Proton-SteamDeck.zip` | [Proton](install-proton.md) |

Manual Windows installation has been tested in the game. Other platforms
and mod-manager installs still need live verification.

## Automatic GitHub releases

Increase `<Version>` in [DuskersAPI.Version.props](../build/DuskersAPI.Version.props)
and push to `main`. After [Mission tests](../.github/workflows/mission-tests.yml)
pass, GitHub compares the versions before and after the whole push. A higher
`major.minor.patch` builds the four downloads above and `SHA256SUMS.txt`,
tags the tested commit with the version number (no `v` prefix) and publishes
a GitHub release with generated notes. An unchanged version skips packaging.
A decrease fails the release check. Existing releases are left alone.

For a preview, open **Actions → Mission tests → Run workflow** on `main`
and leave the publish box unchecked. GitHub builds and checks the archives
without creating a tag or release. Check the box only to publish the current
untagged version, for example after an interrupted build. Review any existing
tag or draft before retrying.

The shared [release workflow](../.github/workflows/release.yml) builds on a
GitHub-hosted Windows runner. Its `release` environment is limited to `main`.
The `DUSKERS_INPUTS_KEY` deploy key reads a pinned private checkout of
compiler references. Pull requests only run the portable tests. Only the
publish job has write access to repository contents.

## Build all platforms

Use the .NET 10 SDK and a local copy of Duskers with BepInEx 5.4.23.6.
Set `DUSKERS_GAME_DIR` to the directory containing `BepInEx` and the game
executable or app bundle. Run this from the repository root.

```sh
dotnet run --project tools/Thunderstore -c Release -- --release-all
```

Find the four archives and `SHA256SUMS.txt` in `bin/Release/Platforms/2.2.4/`.
The tool builds the AnyCPU assemblies once, checks their architecture and
packages the same DLLs with each [official native loader](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6).
It checks the downloaded archives against [pinned hashes](../tools/Thunderstore/ReleaseTarget.cs)
and reuses verified files in `obj/package-sources`. No game files are
distributed. The build runs locally and publishes nothing.

The builder names each file as it downloads it. It retries temporary
network errors up to twice, normally after one and two seconds. It honors
longer server delays up to 30 seconds. A longer requested wait, a missing
file or a checksum mismatch stops the build. Each installation guide is
checked against the ZIP names for that platform.

The ZIP timestamps on plugin and patcher DLLs come from their contents.
This keeps repeated builds of the same files reproducible and helps
BepInEx recognize a replacement at the same path. Use the version in
the filename and log to identify releases. The dates are synthetic.

Each archive has its own `SHA256SUMS.txt`. To check the files after
extracting one, run `sha256sum -c SHA256SUMS.txt` on Linux or
`shasum -a 256 -c SHA256SUMS.txt` on macOS from that directory.

## Build the Windows release

1. Set up the [API build](../README.md#building-from-source). Keep the
   original [BepInEx Windows x86 ZIP](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6).
2. Open a terminal in the folder containing `DuskersAPI.csproj`. Set
   `DUSKERS_GAME_DIR` if the build finds the wrong game.
3. Run the command below, replacing the download path with your ZIP's path.

```powershell
dotnet run --project tools/Thunderstore -c Release -- --release --loader "C:\Downloads\BepInEx_win_x86_5.4.23.6.zip"
```

The tool checks the loader archive before building. On the first run it
downloads [licenses and Doorstop source](../tools/Thunderstore/sources.txt)
into `obj/package-sources`. Later builds verify the cached files. The release
build checks the [API contract](compatibility.md#verify-an-api-change) and
builds the examples against the DLL it packages.

Look in `bin/Release/Distribution/2.2.4/`.

| Files | Who needs them |
| --- | --- |
| `DuskersLoader-5.4.23.6-win-x86.zip` | Players with a clean Windows installation |
| `DuskersAPI-2.2.4.zip` | Everyone using API mods. Includes the profile patcher. |
| `Locator-1.0.0.zip`, `HazardWatch-1.0.0.zip`, `HoldPosition-1.0.0.zip` | Players who want to [try an example](../INSTALL.md#3-try-a-mod) |
| `DuskersAPI.Templates.2.2.4.nupkg` | Authors who want to [start a plugin](starters.md#generate-a-project) |
| `INSTALL.md`, `CHANGELOG.md`, `SHA256SUMS.txt` | Installation steps, changes and checksums for the eight other files |

To check a download, compare the hash from the following command with
the line for the same filename in `SHA256SUMS.txt`. Run it in the folder
containing the ZIP.

```powershell
Get-FileHash -Algorithm SHA256 .\DuskersAPI-2.2.4.zip
```

## Build local Thunderstore packages

Use the same setup and loader archive as above. This command writes five
ZIPs with manifests and icons to `bin/Release/Thunderstore`. Keep `Local`
as the dependency namespace for testing or substitute your team name.

```powershell
dotnet run --project tools/Thunderstore -c Release -- --team Local --loader "C:\Downloads\BepInEx_win_x86_5.4.23.6.zip"
```

## Install the ZIPs

For the local Thunderstore ZIPs, close Duskers and copy the runtime files next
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

The last three are optional mods. Both the loader and API ZIPs include
`BepInEx/config/BepInEx.cfg` with `Type = MonoBehaviour`. To keep custom
settings, merge only the `[Preloader.Entrypoint]` section into your config.
If a mod is missing after restart, check **F3 → L** for a named load profile.

## Check the installation

From the repository root, run the check for the files you built. Each
check uses a clean copy of the game and leaves your installation alone.

**Platform releases** built with `--release-all`, or Windows files built
with `--release`

```sh
dotnet run --project tests/Integration/Runner -c Release -- --release-packages
```

Run this on the target system with its own game and loader. For Proton,
[set the two Steam paths](verification.md#host-setup) and append `--proton`.
The runner uses the files under `bin/Release/Distribution/`. The Linux check
uses the architecture of the installed `libdoorstop.so`.

**Local Thunderstore ZIPs** built with `--team Local`

```sh
dotnet run --project tests/Integration/Runner -c Release -- --packages
```

The release check verifies the SHA-256 checksums and checks all three
templates for required files. Both checks compare the ZIPs with the build
outputs, then install the runtime files in a [disposable game copy](verification.md#installed-game).
It checks profile protection, the patcher and all three mods through
extraction. On Windows look for `1/1 Windows scenarios passed.`
If a DLL differs, rebuild the packages before retrying.

To check packaging rules offline without a game installation, use
`dotnet run --project tools/Thunderstore -c Release -- --self-test`.

[Package format](https://wiki.thunderstore.io/mods/creating-a-package) ·
[Folder layout](https://wiki.thunderstore.io/mods/packaging-your-mods) · [Guide index](README.md)
