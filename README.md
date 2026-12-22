# DuskersAPI

**Work in progress (WIP).** Features and compatibility may change before the 1.0 release.

DuskersAPI is a shared C# library for [Duskers](https://store.steampowered.com/app/254320/Duskers/)
mods built with BepInEx 5 and HarmonyX. Mods can read mission, drone and room
data and react when a mission starts or a drone changes rooms.

See [what's still missing](#whats-still-missing) for the 1.0 roadmap and other gaps.

## Installation

1. Install BepInEx 5, launch Duskers once, then close the game.
2. Download the API ZIP from [GitHub Releases](https://github.com/ayayrom/DuskersAPI/releases)
   and extract it into the game folder containing `Duskers_Data` and `BepInEx`.
3. Launch Duskers and press **F3** at the main menu to check the loaded plugin count.

Install gameplay mods separately.

## Project layout

- [src/Core](src/Core) starts the plugin. [src/UI](src/UI) and [src/Internal/Patches](src/Internal/Patches) add the F3 menu.
- [src/Missions](src/Missions) tracks mission events and builds snapshots from [drone](src/Drones) and [room](src/Rooms) data.
- [build/Duskers.Game.props](build/Duskers.Game.props) locates the game libraries for the API and example mod.
- [tests](tests) contains the mission checks, allocation benchmark and validation results.

Read `Mission.Current` on Unity's main thread. The API builds immutable
snapshots on demand and caches them for up to 0.2 seconds. It tracks room
changes only while a mod subscribes to `Mission.DroneRoomChanged`.

## Building from source

Install the .NET 10 SDK and BepInEx 5 for Duskers. Run the build from the repository root.

```sh
dotnet build -c Release
```

The build checks common Steam, Epic Games, Heroic and Flatpak installation
paths. For a custom library or Proton setup, point to the game folder
containing `Duskers_Data` and `BepInEx`. Set `DUSKERS_GAME_DIR` for repeated
builds or override it for one build with `-p:GameDir`.

```powershell
dotnet build -c Release -p:GameDir="D:\Games\Duskers"
```

```sh
dotnet build -c Release -p:GameDir="/mnt/games/steamapps/common/Duskers"
```

The build targets .NET Framework 3.5 and writes `bin/Release/net35/DuskersAPI.dll`.
To install the DLL automatically, close Duskers and add `-p:InstallMod=true`
to the command.

## Testing

[GitHub Actions](https://github.com/ayayrom/DuskersAPI/actions/workflows/mission-tests.yml)
runs the mission checks on Windows and Linux for every push and pull request.
The checks simulate game state and need only the .NET 10 SDK.

```sh
dotnet run --project tests/MissionTests.csproj -c Release
```

Add `-- --benchmark` to measure allocations. The [validation report](tests/Validation.md)
also covers live gameplay checks on Windows.

## What's still missing

Checked items are available in the development build. See the
[detailed checklist](docs/unsupported-systems.md) for individual features and tests.

### Planned for 1.0

- [x] Register and remove [terminal commands](docs/terminal-commands.md) across missions, detect name conflicts and isolate handler errors.
- [x] Support command descriptions, arguments, console replies and autocomplete.
- [ ] Move, select, damage and repair drones.
- [ ] Change room power, discovery and exploration state.
- [ ] Inspect and operate doors and airlocks.
- [ ] Read and change scrap, fuel and other resources.
- [ ] Register custom drone upgrades, ship upgrades and modifications.
- [ ] Define content with data files and custom behaviors in C#.
- [ ] Add enemies, AI behaviors, hazards and environmental events.
- [ ] Create ship layouts and customize procedural generation.
- [ ] Provide advanced access to underlying game objects.
- [x] Start a [modded run](docs/modded-runs.md) whenever DuskersAPI loads, even as the only plugin.
- [x] Keep saves in `Duskers-Modded` and show the isolated profile in F3.
- [x] Block Steam leaderboard submissions, statistics updates and achievement changes.
- [ ] Store each mod's data separately and check save compatibility.
- [ ] Expand the F3 plugin count into a mod list with settings, metadata and dependencies.
- [ ] Publish developer templates, API documentation and example mods, including terminal commands.
- [ ] Extend [Windows tutorial checks](tests/Validation.md) to full campaigns and test installation and gameplay on Linux, Proton and Steam Deck.
- [ ] Prepare separate loader, API and mod packages for Thunderstore.

### Other gaps beyond the roadmap

These are possible additions with no target release.

- [ ] Report mission outcomes, drone damage, destruction and selection changes.
- [ ] Capture room transitions that happen between samples.
- [ ] Notify mods when doors, power, airlocks or hazards change.
- [ ] Expose drone positions, room connections, navigation paths and towing.
- [ ] Inspect live enemies, sensor readings, vents, turrets and ship systems.
- [ ] Read and change boarding loadouts, inventory, upgrade charges and wear.
- [ ] Customize crafting recipes, repair costs, trading and salvage rewards.
- [ ] Control docking, ship transfers and commandeering derelicts.
- [ ] Extend galaxy and universe maps, travel routes and campaign progression.
- [ ] Add objectives, ship logs, story events, tutorials and challenges.
- [ ] Run built-in commands and register terminal aliases.
- [ ] Register keyboard shortcuts and controller bindings.
- [ ] Add HUD panels, schematic icons, camera effects and custom sounds.
- [ ] Load custom assets and translations for mods.
