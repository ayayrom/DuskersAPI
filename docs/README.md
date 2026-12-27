# DuskersAPI guides

## I want to play with mods

1. [Choose your platform](../README.md#installation) or [build from source](../README.md#building-from-source).
   Press **F3** at the main menu and check the modded profile and API version.
2. [Install Locator](starters.md#try-a-working-mod). In a mission, enter
   `whereis 1 2` to find both drones.
3. [Choose which mods load](modded-runs.md#choose-which-plugins-load).
   Restart after changing the list.

**Where did my campaign go?** Mods use `Duskers-Modded`. Original saves
stay in `Duskers`. [Switch back to vanilla](../INSTALL.md#saves-and-removal).

**What carries over?** DuskersAPI 2.0.0 imports vanilla settings, aliases,
custom drone names and boards on launch. [See how solo and session edits
work](modded-runs.md#what-carries-over).

## I want to make a mod

[Build ShipNotes](starters.md) and enter `shipnotes` in a mission to count
deployed drones. Then [try an example](starters.md#how-to-use-the-examples).

| I want to… | Start here |
| --- | --- |
| Add a command or target drones | [Terminal commands](terminal-commands.md) |
| Handle mission start and end | [Plugin setup and events](plugin-lifecycle.md) · [Extraction and results](mission-control.md) |
| Move, scan or tow | [Drone controls](drone-control.md) · [Chained orders](drone-control.md#chain-orders) · [Abilities](drone-abilities.md) |
| Control doors, power or docking | [Rooms and airlocks](rooms-and-doors.md) · [Ship systems](ship-systems.md) |
| Warn about radiation or show a camera overlay | [Hazards](hazards.md) · [Schematic and cameras](views.md) |
| Bind a key or add a translated menu | [Input and menus](input-and-menus.md) · [Tutorials and prompts](training.md) |
| Add an image or play a sound | [Visual assets](assets.md) · [Sound](sound.md) |
| Save settings or track a drone | [Mod storage](storage.md) · [Fleet notes and travel](fleet-and-travel.md) |
| Manage fuel, repair equipment or trade | [Cargo](cargo.md) · [Workshop](cargo.md#use-the-native-workshop) · [Trading](trading.md) |
| Add an item, upgrade or recipe | [Equipment](equipment.md) · [Load definitions from XML](content.md#load-a-file) |
| Create an enemy, place loot or change damage | [Enemies and salvage](enemies.md) · [Combat](combat.md) |
| Design a ship or change procedural layouts | [Handmade boards](boards.md) · [Generation](generation.md) |
| Deploy drones or take over a ship | [Boarding](boarding.md) · [Commandeering](takeover.md) |
| Change a campaign, map or difficulty setting | [Campaigns](campaign.md) · [Star systems](maps.md) |
| Write objectives, logs or a daily challenge | [Stories](stories.md) · [Challenges and records](challenges.md) |
| Build a co-op mod or resume a shared mission | [Multiplayer](multiplayer.md) · [Checkpoints](multiplayer.md#transfer-a-mission) |

## I have a problem

| Symptom | First thing to check |
| --- | --- |
| F3 does nothing | Check [the loader settings](../INSTALL.md#1-set-up-the-loader) and `BepInEx/LogOutput.log`. |
| An upgrade still shows the old version | [Check the installed DLLs and refresh the plugin cache](compatibility.md#an-upgrade-still-shows-the-old-version). |
| A plugin is missing | Press **F3 → L** to check the active list, then **F3 → D** for startup errors. [Load profiles](modded-runs.md#choose-which-plugins-load) |
| A command is missing | [Check the mission, command name and aliases](terminal-commands.md#my-command-is-missing). |
| My mod uses the old backup API | [Check the members removed in 2.0.0](compatibility.md#upgrade-to-200) and rebuild the mod. |
| A method or type is missing | [Check the installed API version](compatibility.md#choose-the-right-build) and look for duplicate DLLs. |
| A lookup is null or an action failed | [Check when your code runs and whether the object still exists](plugin-lifecycle.md#when-to-use-game-objects). |
| I need an older save | Version 2.0.0 leaves existing backups untouched. [Restore a copy manually](modded-runs.md#restore-a-backup). |

[API reference](api-reference.md) · [Compatibility](compatibility.md) ·
[Feature coverage](unsupported-systems.md) · [Testing](verification.md) · [Build ZIPs](packaging.md)
