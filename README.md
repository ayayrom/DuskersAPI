# DuskersAPI

DuskersAPI is a C# library for [Duskers](https://store.steampowered.com/app/254320/Duskers/)
mods built with BepInEx 5 and HarmonyX. Mods can add terminal commands,
control drones, create ships and equipment, and change how campaigns play.

[Install](#installation) · [Try a terminal command](#try-a-terminal-command) ·
[Create a mod](docs/starters.md) · [API reference](docs/api-reference.md) ·
[Feature checklist](docs/unsupported-systems.md)

> **Loading DuskersAPI starts a modded run**, even when it is the only plugin.
> On Windows, the first launch creates a fresh profile in
> `Documents/My Games/Duskers-Modded`. Your original saves stay in
> `Documents/My Games/Duskers`. The API blocks Steam leaderboard, statistics
> and achievement writes while it is loaded.

## Installation

[Download the source from main](https://github.com/ayayrom/DuskersAPI/archive/refs/heads/main.zip)
and extract it outside the game folder, or clone this repository.
The development build still reports **0.2.1**. Earlier builds with that
version lack terminal commands and automatic save isolation.
Use the API and patcher from the [same build](docs/compatibility.md)
and keep just one copy of each.

### Building from source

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
install the [Locator example](examples/Locator/Locator.cs) after installing
the API. Close Duskers and run this from the repository root.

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

Start with a [working template](docs/starters.md). Read `Mission.Current`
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

All 370 items on the [detailed checklist](docs/unsupported-systems.md) are
implemented in the development build. The API may change before 1.0.
See the [verification guide](docs/verification.md) for platform setup and
memory measurements.

- [x] Verify installation and full campaign scenarios in Duskers on Windows.
- [x] Build and test separate loader, API and example mod ZIPs locally.
- [ ] Verify installation and live gameplay on native Linux, Proton and Steam Deck.

The ZIPs are local builds. They have not been published to Thunderstore
or tested through a mod manager.
