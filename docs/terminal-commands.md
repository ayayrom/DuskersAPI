# Add a terminal command

DuskersAPI supplies the registration and execution hooks. Your mod supplies
the commands. The [Locator starter](../examples/Locator/Locator.cs) adds
`whereis` to the mission console. [Build or generate it](starters.md).

```text
> whereis 1 2
Ada r1
Bo r3
```

## Register the command

Build against the [development DLL](../README.md#building-from-source).
The published 0.2.1 DLL predates these hooks. Put both DLLs in
`BepInEx/plugins`, start a mission and try `help whereis`.

```csharp
using BepInEx;
using DuskersAPI;

[BepInPlugin("example.locator", "Locator", "1.0.0")]
[BepInDependency(DuskersAPI.Plugin.PluginId)]
public sealed class Locator : BaseUnityPlugin
{
    private ModContext mod;

    private void Awake()
    {
        mod = Mods.Register(this);
        mod.Command("whereis", "Show drone locations", "whereis 1 2", command =>
        {
            if (!command.CheckArgumentCount(0, 0)) return;
            if (!command.TryGetDrones(out var drones)) return;
            foreach (var drone in drones)
                command.Reply(drone.Name + " " + (drone.RoomLabel ?? "in transit"));
        }, mission => mission.HasStarted);
    }

    private void OnDestroy() => mod?.Dispose();
}
```

| Player input | How Duskers parses it |
| --- | --- |
| `whereis` | No targets. `TryGetDrones` uses the selected drone or alerts the player. |
| `whereis 1 2` | Two targets, zero ordinary arguments. Recognized drone names also become targets. |
| `whereis 1 99` | An unknown number stops the whole lookup. |
| `whereis extra 1` | One ordinary argument triggers the command's usage message. |

Use `command.RawCommandLine` for original argument order. Call `Reply`,
`Alert` and `Confirm` during the handler. For manual ownership,
`Terminal.Register(pluginId, name, description, example, handler)` returns
an `IDisposable` you must release.

## Run an existing command

```csharp
var result = Terminal.Execute("help whereis");
if (!result.Succeeded) Logger.LogWarning(result.Reason);
```

`Terminal.Sequence("whereis 1", "whereis 2")` sends a single semicolon-separated
line. The limit is 100 characters, including separators. Submission can fail
when a window has focus, the player is typing or a handler is already running.
Success means the game received the line. Check `Terminal.Executed` for each
command's `Handled`, `Queued` and `ConfirmationRequested` flags.

## Intercept or confirm

```csharp
Terminal.Executing.Subscribe(mod, e => {
    if (e.Name == "whereis" && e.IsPartOfSequence)
        e.Cancel("Use whereis separately.");
});
```

`Terminal.Sending` receives the full line before alias expansion. Edit
`e.Text` or call `e.Cancel(reason)`. `Terminal.Executing` runs before each
parsed command. A veto skips only that command.

For an action that needs confirmation, resolve the targets first.

```csharp
if (!command.TryGetDrones(out var targets)) return;
if (!command.Confirm("Repeat to proceed with " + targets.Count + " drone(s).")) return;
// Apply the action to targets here.
```

The API refreshes the fleet at execution. Repeating the same line confirms
only the same command, arguments and drone identities. Switching the selected
drone prompts again when you omitted the drone number. An explicit `1`
keeps targeting drone 1 if the selection changes, but a replacement drone
with that number needs a new prompt. Failed handlers and sequences cannot
leave a confirmation pending. UI mods can use `Terminal.PendingConfirmation`,
`Terminal.Confirm()` and `Terminal.CancelConfirmation()`.

## Aliases and prediction

```csharp
var shortcut = Aliases.Register(mod, "locate", "whereis $1");
shortcut.Set("whereis $*");
var matches = Terminal.Predict("loc");
```

`$1` through `$9` require a positional argument and `$*` forwards all arguments.
Missing words, loops and oversized expansions reject the whole line. Disposing
the shortcut or unloading its owner removes it. The player's file stays intact.
`Aliases.Player` lists native definitions. `Aliases.OpenEditor()` opens the
game's editor. `Terminal.Predicting` lets mods suggest matching words with
`e.Suggest(word)`.

## History and layout

| Call | Result |
| --- | --- |
| `Terminal.History` | Native recall history, oldest first. Repeats move to the end. |
| `Terminal.Uses("whereis")` | Handled uses this mission, excluding vetoes and pending confirmations. |
| `Terminal.Layout(true, 16)` | Large console, 16-point type. The optional third argument sets the position. |
| `Terminal.Scroll(new UnityEngine.Vector2(0, 1))` | Set horizontal and vertical scrollbar values from 0 to 1. |

If your command is missing, check its availability predicate and
`BepInEx/LogOutput.log`. Commands use ASCII letters, digits and underscores,
begin with a letter and ignore case. Native commands, unequipped upgrades,
player aliases and reserved inputs such as `help`, `clear` and `d1` take priority.
