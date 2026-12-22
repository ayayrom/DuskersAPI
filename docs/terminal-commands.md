# Add commands to the mission terminal

The plugin below adds `fleet` and `health` to Duskers. In this example,
drone 1 (Ada) is selected.

```text
> fleet
Drones: 2
> health
Ada 80/100
> health 1 2
Ada 80/100
Bo 45/90
```

## Build and try it

1. [Build DuskersAPI from source](../README.md#building-from-source). The
   published 0.2.1 DLL lacks `Terminal`.
2. Use the class below in a BepInEx 5 `net35` plugin. Reference the API's
   `bin/Release/net35/DuskersAPI.dll` and build your plugin.
3. With Duskers closed, put both DLLs in `BepInEx/plugins`. DuskersAPI
   [uses a separate save folder](modded-runs.md). Start a mission.
   `help health` should show `Show drone health` and `health 1 2`.

```csharp
using System;
using BepInEx;
using DuskersAPI;

[BepInPlugin(Id, "Drone reports", "1.0.0")]
[BepInDependency(DuskersAPI.Plugin.PluginId)]
public sealed class DroneReports : BaseUnityPlugin
{
    private const string Id = "example.dronereports";
    private IDisposable fleet;
    private IDisposable health;

    private void Awake()
    {
        fleet = Terminal.Register(Id, "fleet", "Count drones", "fleet", ShowFleet);
        health = Terminal.Register(
            ownerId: Id,
            name: "health",
            description: "Show drone health",
            example: "health 1 2",
            handler: ShowHealth,
            availableWhen: mission => mission.HasStarted);
    }

    private static void ShowFleet(CommandContext command)
    {
        if (command.Arguments.Count != 0 || command.DroneNumbers.Count != 0)
            command.Alert("Usage: fleet");
        else
            command.Reply("Drones: " + command.Mission.Drones.Count);
    }

    private static void ShowHealth(CommandContext command)
    {
        if (!command.CheckArgumentCount(0, 0)) return;
        if (!command.TryGetDrones(out var drones)) return;

        foreach (var drone in drones)
            command.Reply(drone.Name + " " + drone.Health + "/" + drone.MaxHealth);
    }

    private void OnDestroy()
    {
        health?.Dispose();
        fleet?.Dispose();
    }
}
```

## Why does `health 1 2` pass `CheckArgumentCount(0, 0)`?

Duskers puts drone numbers and recognized drone names in `DroneNumbers`.
`CheckArgumentCount` counts only the remaining words in `Arguments`.
To reject all input, `fleet` checks both lists.

| Input | `Arguments` | `DroneNumbers` | Result |
| --- | --- | --- | --- |
| `health` | `[]` | `[]` | Selected drone's health, or `Select a drone or specify its number.` |
| `health 1 2` | `[]` | `[1, 2]` | One line per drone |
| `health 1 99` | `[]` | `[1, 99]` | `Unknown drone: 99` with no partial report |
| `health extra 1` | `["extra"]` | `[1]` | `Usage: health 1 2` |

For one required word, check `CheckArgumentCount(1, 1)` before reading
`command.Arguments[0]`. Use `command.RawCommandLine` if order matters.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| `fleet` works but `health` is missing | `availableWhen` hides `health` from help, completion and execution until `mission.HasStarted` is true. |
| `ArgumentException` for the command name | Use 1–100 ASCII letters, digits or underscores, starting with a letter. Avoid reserved inputs like `help`, `clear` and `d1`. |
| `already registered by` | If the log names your plugin, register once in `Awake`. Commands survive mission changes until disposed. If it names another plugin, pick a new name. Names ignore case. |
| The log says `conflicts with a game command or alias` | Rename your command or edit and reload the alias. Unequipped upgrades reserve names too. |
| A delayed reply throws | Call `Reply` or `Alert` before the handler returns. |

Check `BepInEx/LogOutput.log` for the plugin ID, command name and exception.
