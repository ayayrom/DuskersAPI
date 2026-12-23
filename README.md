# DuskersAPI 1.0.0

DuskersAPI is a C# library for [Duskers](https://store.steampowered.com/app/254320/Duskers/)
mods built with BepInEx 5 and HarmonyX. Mods can add terminal commands,
control drones, create ships and equipment, and change how campaigns play.

[Windows install guide](INSTALL.md) · [Try a terminal command](#try-a-terminal-command) ·
[Create a mod](docs/starters.md) · [All guides](docs/README.md) ·
[API reference](docs/api-reference.md) · [Changelog](CHANGELOG.md)

> **Loading DuskersAPI starts a modded run**, even when it is the only plugin.
> On Windows, the first launch creates a fresh profile in
> `Documents/My Games/Duskers-Modded`. Your original saves stay in
> `Documents/My Games/Duskers`. The API blocks Steam leaderboard, statistics
> and achievement writes while it is loaded.

## Installation

### Install the ZIPs

For **Duskers 1.205 on Windows (32-bit)**, check
[Releases](https://github.com/ayayrom/DuskersAPI/releases) for the files
below. If the ZIPs aren't listed, [build from source](#building-from-source).

1. Close the game. On a clean install, copy the runtime files from
   `DuskersLoader-5.4.23.6-win-x86.zip` next to `Duskers.exe`. Already have
   BepInEx 5.4.23.6 x86? [Check its settings](INSTALL.md#1-set-up-the-loader)
   and keep your existing loader.
2. Merge the `BepInEx` folder from `DuskersAPI-1.0.0.zip` into the game
   folder. This installs both the API and its profile patcher.
3. Start Duskers. Press **F3** at the main menu and look for **Modded
   profile** and **DuskersAPI 1.0.0**.

The [installation guide](INSTALL.md) lists the exact files and how to
remove them. You only need the .NET SDK if you're building from source.

### Building from source

[Download the source](https://github.com/ayayrom/DuskersAPI/archive/refs/heads/main.zip)
and extract it outside the game folder, or clone this repository.
The tested Windows setup uses Duskers 1.205, the 32-bit
[BepInEx 5.4.23.6 loader](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)
and the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).

1. Close Duskers. For a clean Windows installation, extract
   `BepInEx_win_x86_5.4.23.6.zip` next to `Duskers.exe`.
2. In `BepInEx/config/BepInEx.cfg`, add or update this section. Create the
   file and its folder if needed.

   ```ini
   [Preloader.Entrypoint]
   Assembly = UnityEngine.dll
   Type = MonoBehaviour
   Method = .cctor
   ```

3. Open a terminal in the folder containing `DuskersAPI.csproj`. The build
   searches common Steam, Epic Games, Heroic and Flatpak paths. If you use a
   custom location or have multiple installs, set `DUSKERS_GAME_DIR` first.
   For example, in PowerShell, run `$env:DUSKERS_GAME_DIR = 'D:\Games\Duskers'`
   with the path to the folder containing `Duskers_Data` and `BepInEx`.
   Then install the API.

   ```sh
   dotnet build -c Release -p:InstallMod=true
   ```

4. Launch Duskers and press **F3** at the main menu. Check the modded
   profile and loaded plugins. If the menu is missing, check
   `BepInEx/LogOutput.log`.

For a one-time path override, append `-p:GameDir="D:\Games\Duskers"` to
the build command. To build without installing, run `dotnet build -c Release`.
The DLLs target the game's .NET 3.5 Mono runtime.

| File under `bin/Release/net35/` | Destination in the game folder |
| --- | --- |
| `DuskersAPI.dll` | `BepInEx/plugins/DuskersAPI/` |
| `patchers/DuskersAPI.Profiles.dll` | `BepInEx/patchers/DuskersAPI/` |

The patcher enables named plugin selections. Save isolation works with the
API alone. See [packaging](docs/packaging.md) to build separate ZIPs for the
loader, API and example mods.

## Saves and the F3 menu

If a plugin goes missing or changes version, DuskersAPI backs up the whole
modded profile, warns you and continues with the current plugins. If the
backup fails, the API asks the game to exit to protect your progress.

- **F3 → L** selects which plugins load on restart. All selections share
  the same modded saves.
- **F3 → R** lets you choose a [backup to restore](docs/modded-runs.md#restore-a-backup)
  on the next launch.
- To return to your original campaign, close the game, disable DuskersAPI
  and its dependent mods, then restart.

See [modded runs](docs/modded-runs.md) for plugin settings, diagnostics
and manual recovery.

## Try a terminal command

DuskersAPI registers no gameplay commands of its own. To add `whereis`,
close Duskers and merge the `BepInEx` folder from `Locator-1.0.0.zip` into
the game folder. To build [Locator](examples/Locator/Locator.cs) yourself,
run this from the repository root after installing the API.

```sh
dotnet build examples/Locator -c Release -p:InstallMod=true
```

Launch Duskers. If a named load profile is active, enable Locator in
**F3 → L** and restart. In a mission, enter `whereis 1 2` in the terminal.
You'll see one line per drone. Names and rooms vary.

```text
> whereis 1 2
Ada r1
Bo r3
```

Use `whereis` for the selected drone or `help whereis` for usage.
The [terminal guide](docs/terminal-commands.md) shows how to register
your own command, read targets and reply to the player.

## Make a mod

Start with a [working template](docs/starters.md). Declare
`[BepInDependency(DuskersAPI.Plugin.PluginId, "1.0.0")]` above your plugin
class to require the [stable API](docs/compatibility.md#the-1x-compatibility-policy).

Read `Mission.Current`
on Unity's main thread for a snapshot, or use `World` for live controls.
`Mission.DroneRoomChanged` samples movement every 0.2 seconds. Use
`World.DroneMoved` to catch a drone leaving and entering a room in the same frame.

| Goal | Guides |
| --- | --- |
| Register a plugin or command | [Lifecycle and events](docs/plugin-lifecycle.md) · [Terminal commands](docs/terminal-commands.md) · [Mod storage](docs/storage.md) |
| Control a mission | [Drones](docs/drone-control.md) · [Rooms and doors](docs/rooms-and-doors.md) · [Ship systems](docs/ship-systems.md) · [Mission outcomes](docs/mission-control.md) |
| Add content | [Data files](docs/content.md) · [Equipment and crafting](docs/equipment.md) · [Enemies](docs/enemies.md) · [Hazards](docs/hazards.md) |
| Build ships and campaigns | [Layouts](docs/boards.md) · [Generation](docs/generation.md) · [Maps](docs/maps.md) · [Stories](docs/stories.md) · [Challenges](docs/challenges.md) |
| Change the interface | [Input and menus](docs/input-and-menus.md) · [Cameras and overlays](docs/views.md) · [Assets](docs/assets.md) · [Sound](docs/sound.md) |

## Project layout

| Where to look | What you'll find |
| --- | --- |
| [Core](src/Core) · [Preloader](src/Preloader) · [Saves](src/Saves) | Plugin startup, load profiles, backups and per-mod storage |
| [Missions](src/Missions) · [Gameplay](src/Gameplay) · [Content](src/Content) | Snapshots, live game controls and custom content |
| [Commands](src/Commands) · [UI](src/UI) | Terminal commands, menus, input and display controls |
| [Examples](examples) · [Tests](tests) · [Game paths](build/Duskers.Game.props) | Starter mods, test runners and game library discovery |

## Testing

[GitHub Actions](https://github.com/ayayrom/DuskersAPI/actions/workflows/mission-tests.yml)
runs portable checks on Windows and Ubuntu using stand-ins for game objects.
Both commands below need only the .NET 10 SDK.

```sh
dotnet run --project tests/MissionTests.csproj -c Release
dotnet run --project tests/MissionTests.csproj -c Release -- --gameplay
```

With Duskers and BepInEx installed, run the [isolated game suite](docs/verification.md#installed-game)
to check startup, tutorials, campaigns, backups and example mods in disposable
copies of the game.

```sh
dotnet run --project tests/Integration/Runner -c Release -- --suite
```

## Project status

Version 1.0.0 implements all 370 items on the [feature checklist](docs/unsupported-systems.md).
Manual installation on Windows is the supported setup.
See the [verification guide](docs/verification.md) for platform setup and
memory measurements.

- [x] Verify installation and full campaign scenarios in Duskers on Windows.
- [x] Build and test separate loader, API and example mod ZIPs locally.
- [ ] Verify installation and live gameplay on native Linux, Proton and Steam Deck.

The [packaging tool](docs/packaging.md) can also build local Thunderstore
packages. Installation through a mod manager remains unverified.
