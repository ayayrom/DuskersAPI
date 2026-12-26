# Start a Duskers mod

Want to see a mod work first? [Try Locator](#try-a-working-mod).
Ready to write code? [Create ShipNotes](#generate-a-project), a plugin that
counts deployed drones in the mission terminal.

First [install DuskersAPI 1.2.2](../INSTALL.md) and BepInEx 5. Close the
game before installing or replacing a plugin. Loading the API starts a
[separate modded profile](modded-runs.md).

## Try a working mod

Copy the `BepInEx` folder from `Locator-1.0.0.zip` into the game folder.
Start a mission and type `whereis 1 2` to find the two drones.

To build an example yourself, install the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).
Open a terminal in the folder containing `DuskersAPI.csproj` and run one of
these commands. Each installs a separate plugin in `BepInEx/plugins`.

| Build and install | What to try after restarting |
| --- | --- |
| `dotnet build examples/Locator -c Release -p:InstallMod=true` | In a mission, enter `whereis 1 2`. You'll see one location per drone. |
| `dotnet build examples/HazardWatch -c Release -p:InstallMod=true` | When radiation reaches a discovered room, look for a notice and a yellow outline on the schematic. |
| `dotnet build examples/HoldPosition -c Release -p:InstallMod=true` | Select a moving drone. Leave the command line and press **Shift+F7**. The drone stops following its route. |

Check **F3** at the main menu. If you use a [named load profile](modded-runs.md#choose-which-plugins-load),
enable the new plugin in **F3 → L** and restart. The API supplies the hooks.
Removing Locator removes `whereis`.

## Generate a project

Already installed the templates? Skip to step 2. If you're reading this in
the package, [open this guide on GitHub](https://github.com/ayayrom/DuskersAPI/blob/main/docs/starters.md)
for links to the source and other guides.

**1. Install the project templates.** With the .NET 10 SDK installed,
open a terminal in the folder containing the downloaded template package.

```sh
dotnet new install ./DuskersAPI.Templates.1.2.2.nupkg
```

If you have the source instead, run these two commands from the
DuskersAPI repository root.

```sh
dotnet pack examples/DuskersAPI.Templates.csproj -c Release -o obj/templates
dotnet new install ./obj/templates/DuskersAPI.Templates.1.2.2.nupkg
```

**2. Create ShipNotes.** Open a terminal in a folder where you keep your own
projects, outside the game and the API repository. Run the following command.

```sh
dotnet new duskers-command -n ShipNotes --id org.example.shipnotes
```

You should now have `ShipNotes/ShipNotes.csproj` and `ShipNotes/ShipNotes.cs`.
The template starts as a copy of Locator. Replace the C# file in the next
step so it registers its own command. When you release an update, keep
`<Version>` in the project and the version in `BepInPlugin` in sync.
`BepInDependency` gives the minimum API version your mod needs.

## Write your first command

**3. Replace all of `ShipNotes/ShipNotes.cs`** with this code.

```csharp
using System;
using System.IO;
using BepInEx;
using DuskersAPI;
using UnityEngine;

[BepInPlugin("org.example.shipnotes", "ShipNotes", "1.0.0")]
[BepInDependency(DuskersAPI.Plugin.PluginId, "1.0.0")]
public sealed class ShipNotes : BaseUnityPlugin
{
    private ModContext mod;

    private void Awake()
    {
        mod = Mods.Register(this, start: Setup);
    }

    private void Setup(ModContext mod)
    {
        mod.Command("shipnotes", "Count deployed drones", "shipnotes", Run,
            mission => mission.HasStarted && !mission.IsExiting);
    }

    private void Run(CommandContext command)
    {
        command.Reply("Drones on mission: " + command.Mission.Drones.Count);
    }

    private void OnDestroy() => mod?.Dispose();
}
```

## Install and test a change

**4. Build and install.** From the folder that contains the `ShipNotes`
directory, run the command below with the game closed.

```sh
dotnet build ShipNotes -c Release -p:InstallMod=true
```

Check for `BepInEx/plugins/ShipNotes/ShipNotes.dll` in your game folder.
Start the game, check **F3** for ShipNotes, start a mission and enter
`shipnotes` in the terminal. With three drones you'll see this reply.

```text
> shipnotes
Drones on mission: 3
```

**5. Make it yours.** Change the text inside `command.Reply`, rebuild with
the same command and restart. The new text should appear the next time you
enter `shipnotes`. Use `help shipnotes` to check the description and usage.

## How to use the examples

Each [guide](README.md) tells you which part of ShipNotes to edit.
Try one example at a time. Several use the same **Shift+F8** shortcut.
Rebuild and restart after every edit.

- **Setup** runs once when the API is ready. Add code inside `Setup`, after
  `mod.Command(…);`. Use it to register events, keys and content. The map and
  mission may not exist yet.
- **Run** runs each time you enter `shipnotes` during a mission. Replace the
  line containing `command.Reply` with the example. Keep the method and its
  braces. Use `command.Reply` for normal output and `command.Alert` for problems.
- **Log output** goes to `BepInEx/LogOutput.log`. Search for `ShipNotes`
  when an example uses `Logger.LogInfo` or `Logger.LogWarning`.

When you change what `shipnotes` does, update the description and usage in
`mod.Command` too. The player sees them in `help shipnotes`.

For a first change, [print a drone's location](terminal-commands.md#register-the-command)
or [add a shortcut](input-and-menus.md#bind-a-button).

To uninstall the example, close Duskers and move `BepInEx/plugins/ShipNotes`
outside the game folder. On the next launch, a [mods-changed warning](modded-runs.md#what-happens-when-mods-change)
means the game backed up your modded profile.

## Build problems

| Symptom | Fix |
| --- | --- |
| `duskers-command` is missing | Run `dotnet new list duskers`. If the three templates are absent, repeat [step 1](#generate-a-project) with the template package or the source. |
| Game assemblies or BepInEx missing | Set `DUSKERS_GAME_DIR` to the folder containing `BepInEx` and `Duskers_Data`, `Duskers_linux_Data` or `Duskers_mac.app`. On macOS choose the folder beside the app. |
| `DuskersAPI.dll` missing | Install DuskersAPI 1.2.2 in `BepInEx/plugins/DuskersAPI`. For a separate build, set `DUSKERS_API_PATH` to the full DLL path. |
| The build succeeds but the command is missing | [Check the loaded plugin, mission and command name](terminal-commands.md#my-command-is-missing). |

For a one-time override, add `-p:GameDir="D:\Games\Duskers"` or
`-p:DuskersApiPath="D:\Builds\DuskersAPI.dll"` to the build command.
Omit `-p:InstallMod=true` to build only. The output is under
`ShipNotes/bin/Release/net35`. Distribute your own plugin and assets only.

## Start from a different mod

Use a C# class name for `-n` and a unique, stable plugin ID for `--id`
(letters, digits, dots, dashes and underscores). When adapting a template,
give the command or shortcut its own name or key if the original is installed.

```sh
dotnet new duskers-hazards -n RadiationWatch --id org.example.radiationwatch
dotnet new duskers-controls -n BrakeKey --id org.example.brakekey
```

Read the source for [Locator](../examples/Locator/Locator.cs),
[HazardWatch](../examples/HazardWatch/HazardWatch.cs) or
[HoldPosition](../examples/HoldPosition/HoldPosition.cs) to see a complete mod.
