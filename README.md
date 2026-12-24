# DuskersAPI 1.1.0

DuskersAPI is a C# library for [Duskers](https://store.steampowered.com/app/254320/Duskers/)
mods built with BepInEx 5 and HarmonyX. Mods can add terminal commands,
control drones, create ships and equipment, and change how campaigns play.

[Downloads and installation](#installation) · [Try a terminal command](#try-a-terminal-command) ·
[Create a mod](docs/starters.md) · [All guides](docs/README.md) ·
[API reference](docs/api-reference.md) · [Changelog](CHANGELOG.md)

**New in 1.1.0** · [Multiplayer hooks](docs/multiplayer.md) let mods use
separate session saves, generate the same campaign from a shared seed,
steer drones independently and restore mission checkpoints. A separate
mod handles connections and player permissions.

**Want to play co-op on Windows?** Follow the
[CoopPlay installation guide](https://github.com/ayayrom/DuskersCoopPlay/blob/0.12.0/INSTALL.md).
The [CoopPlay 0.12.0 ZIP](https://github.com/ayayrom/DuskersCoopPlay/releases/tag/0.12.0)
already includes DuskersAPI and its patcher. Install BepInEx 5 x86 first
and skip the separate API ZIP below.

> **Loading DuskersAPI starts a modded run**, even when it is the only plugin.
> On Windows, the first launch creates a fresh profile in
> `Documents/My Games/Duskers-Modded`. Your original saves stay in
> `Documents/My Games/Duskers`. The API blocks Steam leaderboard, statistics
> and achievement writes while it is loaded.

## Installation

Choose the download that matches the **Duskers 1.205** executable you run.
On Steam Deck, use the Linux ZIP for the native game or the Proton ZIP for
`Duskers.exe`. Each download includes BepInEx 5.4.23.6, the API, its profile
patcher, three optional mods and project templates. Playing requires no SDK.

| Game build | Download | Instructions |
| --- | --- | --- |
| Windows, including 64-bit PCs | [Windows x86 ZIP](https://github.com/ayayrom/DuskersAPI/releases/download/1.1.0/DuskersAPI-1.1.0-Windows-x86.zip) | [Windows](INSTALL.md) |
| Native Linux | [Linux ZIP](https://github.com/ayayrom/DuskersAPI/releases/download/1.1.0/DuskersAPI-1.1.0-Linux.zip) | [Choose the x64 or x86 loader](docs/install-linux.md) |
| macOS | [macOS ZIP](https://github.com/ayayrom/DuskersAPI/releases/download/1.1.0/DuskersAPI-1.1.0-macOS.zip) | [macOS](docs/install-macos.md) |
| Windows game through Proton | [Proton and Steam Deck ZIP](https://github.com/ayayrom/DuskersAPI/releases/download/1.1.0/DuskersAPI-1.1.0-Proton-SteamDeck.zip) | [Proton launch options](docs/install-proton.md) |

Manual installation and gameplay have been verified on Windows x86.
Native Linux, macOS, Proton and Steam Deck still need in-game verification.
Installation through a mod manager also remains unverified.

1. Close Duskers and extract the download **outside the game folder**.
2. Follow the included `INSTALL.md` to set up the loader for your platform.
   Merge the `BepInEx` folder from `DuskersAPI-1.1.0.zip` into the game
   folder to install the API and patcher together.
3. Launch the game using your platform's instructions. Press **F3** at the
   main menu and look for **Modded profile** and **DuskersAPI 1.1.0**.

[Release notes and checksums](https://github.com/ayayrom/DuskersAPI/releases/tag/1.1.0) ·
[Build from source](#building-from-source)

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

The optional [Locator](examples/Locator/Locator.cs) mod adds `whereis`.
Close Duskers, open `Locator-1.0.0.zip` inside your extracted download and
merge its `BepInEx` folder into the game folder. If you're building Locator
from source, run this from the repository root after installing the API.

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

Start with a [working template](docs/starters.md). Declare the minimum API
version above your plugin class. For [multiplayer hooks](docs/multiplayer.md),
use `[BepInDependency(DuskersAPI.Plugin.PluginId, "1.1.0")]`. Mods that only
use the [1.0.0 API](docs/compatibility.md#the-1x-compatibility-policy) can
keep their existing dependency and run on 1.1.0 without a rebuild.

Read `Mission.Current` on Unity's main thread for a snapshot, or use `World`
for live controls. `Mission.DroneRoomChanged` samples movement every 0.2 seconds. Use
`World.DroneMoved` to catch a drone leaving and entering a room in the same frame.

| Goal | Guides |
| --- | --- |
| Register a plugin or command | [Lifecycle and events](docs/plugin-lifecycle.md) · [Terminal commands](docs/terminal-commands.md) · [Mod storage](docs/storage.md) |
| Control a mission | [Drones](docs/drone-control.md) · [Rooms and doors](docs/rooms-and-doors.md) · [Ship systems](docs/ship-systems.md) · [Mission outcomes](docs/mission-control.md) |
| Build a co-op mod | [Simulation controls](docs/multiplayer.md#register-a-controller) · [Shared campaigns](docs/multiplayer.md#start-a-shared-campaign) · [Mission checkpoints](docs/multiplayer.md#transfer-a-mission) · [Mod compatibility](docs/multiplayer.md#declare-mod-compatibility-and-state) |
| Add content | [Data files](docs/content.md) · [Equipment and crafting](docs/equipment.md) · [Enemies](docs/enemies.md) · [Hazards](docs/hazards.md) |
| Build ships and campaigns | [Layouts](docs/boards.md) · [Generation](docs/generation.md) · [Maps](docs/maps.md) · [Stories](docs/stories.md) · [Challenges](docs/challenges.md) |
| Change the interface | [Input and menus](docs/input-and-menus.md) · [Cameras and overlays](docs/views.md) · [Assets](docs/assets.md) · [Sound](docs/sound.md) |

Browse the [feature checklist](docs/unsupported-systems.md) for the full
1.0.0 baseline and the [changelog](CHANGELOG.md) for additions in 1.1.0.

## Building from source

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
API alone. See [packaging](docs/packaging.md) to build all four platform
archives or local Thunderstore packages.

## Project layout

| Where to look | What you'll find |
| --- | --- |
| [Core](src/Core) · [Preloader](src/Preloader) · [Saves](src/Saves) | Plugin startup, load profiles, backups and per-mod storage |
| [Missions](src/Missions) · [Gameplay](src/Gameplay) · [Content](src/Content) | Snapshots, live game controls and custom content |
| [Simulation](src/Simulation) | Shared generation, drone steering, mission identities and checkpoints |
| [Commands](src/Commands) · [UI](src/UI) | Terminal commands, menus, input and display controls |
| [Examples](examples) · [Tests](tests) · [Game paths](build/Duskers.Game.props) | Starter mods, test runners and game library discovery |

## Testing

The [Mission tests workflow](https://github.com/ayayrom/DuskersAPI/actions/workflows/mission-tests.yml)
runs on Windows, Ubuntu and macOS. It checks API compatibility, templates
and packaging, and runs a portable campaign with stand-ins for game objects.
To run the mission checks and portable campaign locally, use the .NET 10 SDK.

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

Use `--cooperation` in place of `--suite` to check session profiles,
steering and mission recovery. See the [verification guide](docs/verification.md)
for platform setup, individual scenarios and memory measurements.

## Releases

When a push to `main` increases the [API version](build/DuskersAPI.Version.props)
and all three test jobs pass, GitHub Actions tags the tested commit and
publishes the four platform ZIPs and `SHA256SUMS.txt`. See the
[release guide](docs/packaging.md#automatic-github-releases) to preview
the packages without publishing.
