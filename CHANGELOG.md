# DuskersAPI changelog

## 1.1.0

- Added [multiplayer hooks](docs/multiplayer.md) for session profiles,
  shared generation, independent drone steering and simulation control.
- Added stable mission identities and versioned checkpoints for live
  entities, routes, equipment, projectiles, pending events and mod state.
- Added opt-in mod compatibility declarations and campaign content sync.
- Exposed native navigation and fleet requests, terminal output, effects
  and projectile launches. Added validated, masked input prompts.

## 1.0.0

The first stable API for mods targeting Duskers 1.205 on Windows x86.
See the [installation guide](INSTALL.md) to get started.

### For players

- Loading DuskersAPI automatically uses a separate modded profile. Steam
  leaderboard, statistics and achievement writes are disabled.
- Press **F3** to find installed mods, choose a load profile, edit supported
  settings, review errors or restore a backup.
- Removing a plugin or changing its version triggers a full profile backup
  and a warning. Play continues with the current mods after a successful backup.
- Choose the loader, API and example mods separately. Install Locator for
  `whereis`, HazardWatch for radiation warnings or HoldPosition for a stop key.

### For mod authors

- Require DuskersAPI 1.0.0 in BepInEx. The plugin and profile patcher carry
  the same version. The [1.x compatibility policy](https://github.com/ayayrom/DuskersAPI/blob/main/docs/compatibility.md#the-1x-compatibility-policy)
  covers the documented public API.
- Register terminal commands, aliases and shortcuts. Work with mission
  snapshots, live drones, rooms, devices, hazards, combat and extraction.
- Add equipment, maps, ships, objectives, challenges, menus and audio.
  Store data by profile, campaign or mission.
- Start from one of three C# templates. The [guides](https://github.com/ayayrom/DuskersAPI/tree/main/docs)
  include runnable examples and a reference for 209 public types.
- Repeated mission snapshots reuse unchanged room and drone data to reduce
  allocations. A new snapshot still records the current mission state.

### Platform packages

Each archive includes an installation guide and the BepInEx 5.4.23.6 loader
for that game build. The API, profile patcher and example plugins are shared
AnyCPU assemblies.

- Windows x86 is the verified manual installation.
- The generic Linux archive includes separate x64 and x86 loaders. Install
  the one that matches the executable.
- The macOS archive includes the universal loader.
- Proton and Steam Deck use the Windows game's x86 loader with a Steam
  launch option. Use the Linux archive for the native game on Steam Deck.

Live gameplay on native Linux, macOS, Proton and Steam Deck and installation
through a mod manager remain unverified.
