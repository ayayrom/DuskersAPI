# DuskersAPI 1.0.0 guides

## I want to play with mods

1. [Install the Windows ZIPs](../INSTALL.md) or [build from source](../README.md#building-from-source).
   Press **F3** at the main menu. Look for the modded profile and **DuskersAPI 1.0.0**.
2. [Install Locator](starters.md#try-a-working-mod). In a mission, type
   `whereis 1 2` to see the rooms those drones are in. DuskersAPI itself
   adds no gameplay commands.
3. [Choose which mods load](modded-runs.md#choose-which-plugins-load).
   Restart after changing the list.

**Where did my campaign go?** Loading the API starts a separate game in
`Duskers-Modded`. Your original saves stay in `Duskers`. [Switch back, check a
mods-changed warning or restore a backup](modded-runs.md).

## I want to make a mod

[Build ShipNotes](starters.md) to get a working plugin. In a mission, type
`shipnotes` to count deployed drones. Then pick one change below. Each example
shows [where to paste the code](starters.md#how-to-use-the-examples) and
what to look for after you rebuild and restart.

| I want to… | Start here |
| --- | --- |
| Add a command, target drones or ask for confirmation | [Terminal commands](terminal-commands.md) |
| Run code when a mission starts or ends | [Plugin setup and events](plugin-lifecycle.md) · [Extraction and results](mission-control.md) |
| Move a drone, use a scanner or tow a wreck | [Drone controls](drone-control.md) · [Abilities](drone-abilities.md) |
| Find a door, turn on power or change docks | [Rooms and airlocks](rooms-and-doors.md) · [Ship systems](ship-systems.md) |
| Warn about radiation or show a camera overlay | [Hazards](hazards.md) · [Schematic and cameras](views.md) |
| Bind a key or add a translated menu | [Input and menus](input-and-menus.md) · [Tutorials and prompts](training.md) |
| Add an image or play a sound | [Visual assets](assets.md) · [Sound](sound.md) |
| Save a setting or remember a drone across missions | [Mod storage](storage.md) · [Fleet notes and travel](fleet-and-travel.md) |
| Read fuel, change inventory or make a trade | [Cargo](cargo.md) · [Trading](trading.md) |
| Add an item, upgrade or recipe | [Equipment](equipment.md) · [Load definitions from XML](content.md#load-a-file) |
| Create an enemy, place loot or change damage | [Enemies and salvage](enemies.md) · [Combat](combat.md) |
| Design a ship or change procedural layouts | [Handmade boards](boards.md) · [Generation](generation.md) |
| Check the crew before departure or take over a ship | [Boarding](boarding.md) · [Commandeering](takeover.md) |
| Change a campaign, map or difficulty setting | [Campaigns](campaign.md) · [Star systems](maps.md) |
| Write objectives, logs or a daily challenge | [Stories](stories.md) · [Challenges and records](challenges.md) |

## I have a problem

| Symptom | First thing to check |
| --- | --- |
| F3 does nothing | Check [the loader settings](../INSTALL.md#1-set-up-the-loader) and `BepInEx/LogOutput.log`. |
| A plugin is missing | Press **F3 → L** to check the active list, then **F3 → D** for startup errors. [Load profiles](modded-runs.md#choose-which-plugins-load) |
| A command is missing | [Check the mission, command name and aliases](terminal-commands.md#my-command-is-missing). |
| A method or type is missing | [Check the installed API version](compatibility.md#choose-the-right-build) and look for duplicate DLLs. |
| A lookup is null or an action failed | [Check when your code runs and whether the object still exists](plugin-lifecycle.md#when-to-use-game-objects). |
| My save needs recovery | [Restore a backup](modded-runs.md#restore-a-backup) before playing further. |

See the [API reference](api-reference.md) for exact method signatures and
the [1.x compatibility policy](compatibility.md#the-1x-compatibility-policy)
for what can change.
For project work, see [feature coverage](unsupported-systems.md),
[testing](verification.md) and [building local ZIPs](packaging.md).
