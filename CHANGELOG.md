# DuskersAPI changelog

## 2.2.4

- Restored button shortcuts after text prompts. Pressing O now dismisses
  the warning after a failed lobby join.

## 2.2.3

- The DuskersAPI ZIP now includes `BepInEx/config/BepInEx.cfg` with the
  `MonoBehaviour` entry point so existing BepInEx installations can load
  the API without reinstalling the loader.

## 2.2.2

- Moved the game's unused asset cleanup to mission loading to prevent a
  brief freeze in the starting room just after the opening log closes.

## 2.2.1

- Fixed queued navigation being dropped while a drone pumps fuel. `gather all`
  also collects scrap discovered during pumping before the next command runs.

## 2.2.0

- Added `CampaignContent.RefreshCargo()` so CoopPlay can restore the cargo
  capacity from a fleet snapshot, including a capacity of zero.

## 2.0.0

- Carry over vanilla options, config settings, custom drone names and XML
  boards. Session slots inherit these preferences from the modded profile.
  Campaigns, challenges and statistics remain separate.
- Removed automatic backups on plugin changes and campaign resets, the F3
  restore screen and all public profile backup and restore members.
  Existing backup folders and pending requests remain untouched.
  [Update affected mods](docs/compatibility.md#upgrade-to-200).

## 1.2.3

- Fixed missing player aliases in modded runs. DuskersAPI imports vanilla
  shortcuts at startup, including when it is the only plugin. Session
  profiles inherit the modded shortcuts when opened or resumed. Local
  edits stay in their own profile, and the vanilla file is never changed.

## 1.2.2

- Fixed upgrades where BepInEx kept reporting an older plugin version.
  This could prevent a profile backup or block mods requiring the new
  version. The ZIP builder now derives DLL timestamps from file contents.
- To upgrade from 1.2.0 or 1.2.1, close Duskers and replace both the API
  and its profile patcher. Confirm `Loading [DuskersAPI 1.2.2]` in
  `BepInEx/LogOutput.log` before opening a campaign.
- Windows now retries brief file locks when updating mod data, plugin
  lists and restore requests. This fixes intermittent failures when
  saving fleet notes and equipment. Persistent errors still stop the write.
- Added compatibility checks for the public API introduced in 1.2.0.

## 1.2.1

- Fixed the optional example ZIP names in all four downloads. Locator,
  HazardWatch and HoldPosition keep their own version, 1.0.0. The build
  checks ZIP names against each platform's installation guide.
- The package builder now identifies each download and retries temporary
  failures up to twice. An incorrect checksum still stops the build.

The 1.2.0 downloads labeled the example ZIPs with `1.2.0`. If you already
installed those examples, you can keep them. The gameplay API is unchanged.

## 1.2.0

- Fixed cancelled ship and system selections spending days or fuel on
  a previous destination. Gate requests now respect each navigation veto.
  Ambiguous room and door commands stop before moving or welding anything.
- Added [drone order queues](docs/drone-control.md#chain-orders), native
  gathering, terminal and pry approaches, loose upgrade towing, equipment
  swaps, upgrade notifications and sensor or trap teleportation.
- Added [workshop purchases](docs/cargo.md#use-the-native-workshop) for
  repairs, refills, permanent modifications, crafting and cargo recycling.
- Added [power routing, group transport and decontamination](docs/ship-systems.md#ship-abilities).
  Transport groups can include disabled drones and salvage.
- Added room flags, sensor outage readings, `MissionSnapshot.GetRoomFor` and read-only
  [investigation progress](docs/stories.md#read-the-games-investigations).
- Extended [mission checkpoints](docs/multiplayer.md#transfer-a-mission) to
  restore linked devices, power grids, vents, transporter trips, disabled
  drones and active upgrades. Use `CaptureForPeer` to write a format 1
  checkpoint for older readers. Seeded generation retries now keep device
  placement repeatable.
- Fixed swarm removal during pause and individual follower removal.
  Removed enemies, scrap and deployable devices stop resolving through
  their mission IDs.
- Restored working upgrades on revival, preserved speed modifiers,
  corrected room change events and reduced the cost of repeated door
  and occupant queries.
- Fixed new session profiles missing the game version. Added bounded
  retries for transient Windows locks during backup and restore.

See the [Duskers 1.205 coverage audit](docs/game-coverage-audit.md) for
reproductions, measurements and remaining limits.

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
