# Add a terminal command

**Just want to type `whereis`?** [Install Locator](starters.md#try-a-working-mod)
and start a mission. The API lets plugins add commands. Locator supplies
`whereis`.

To write your own, [create ShipNotes](starters.md) and open `ShipNotes.cs`.
You'll add `locate` alongside `shipnotes` and teach it to read drone targets.

[Add a command](#register-the-command) · [Ask for confirmation](#ask-before-stopping-a-drone) ·
[Run a command from code](#run-an-existing-command) · [Fix a missing command](#my-command-is-missing)

## Register the command

Paste this inside [Setup](starters.md#how-to-use-the-examples), after the
existing `mod.Command` call. Register once. The API reconnects the command
when you board another ship and removes it when your mod unloads.

```csharp
mod.Command("locate", "Show drone locations", "locate 1 2", command =>
{
    if (!command.CheckArgumentCount(0, 0)) return;
    if (!command.TryGetDrones(out var drones)) return;

    foreach (var drone in drones)
        command.Reply(drone.Name + " " + (drone.RoomLabel ?? "in transit"));
}, mission => mission.HasStarted && !mission.IsExiting);
```

[Rebuild and restart](starters.md#install-and-test-a-change). In a mission,
enter `help locate` to check the description. With drones named Ada and Bo
you might see this in the terminal.

```text
> locate 1 2
Ada r1
Bo r3
```

### Why does the command accept zero arguments?

Duskers separates drone targets from ordinary words before calling your
handler. `CheckArgumentCount(0, 0)` rejects extra words. It still lets you
target several drones.

| Try this | What happens |
| --- | --- |
| `locate` | Uses the selected drone. With none selected, you get `Select a drone or specify its number.` |
| `locate 1 2` | Two targets and zero ordinary arguments. Each drone gets one reply. |
| `locate 1 99` | If drone 99 is missing, you get `Unknown drone: 99` and no partial list. |
| `locate extra 1` | One ordinary argument. The handler shows `Usage: locate 1 2`. |

Recognized drone names also become targets. Read `command.Arguments` for
ordinary words, `command.DroneNumbers` for explicit targets or
`command.RawCommandLine` for the original order. Call `Reply`, `Alert` and
`Confirm` while the handler is running. For later updates use a
[notification](input-and-menus.md#add-a-panel-to-inventory).

## Ask before stopping a drone

This second command **cancels a drone's route**. Add it to `Setup`. Select
a moving drone and enter `holdhere` once. You should see a question. Enter
the same line again to stop the drone.

```csharp
mod.Command("holdhere", "Cancel one route", "holdhere 1", command =>
{
    if (!command.CheckArgumentCount(0, 0)) return;
    if (!command.TryGetDrones(out var targets)) return;
    if (targets.Count != 1) { command.Alert("Choose one drone."); return; }

    var drone = World.Resolve(targets[0]);
    if (drone == null) { command.Alert("Drone unavailable."); return; }
    if (!command.Confirm("Repeat to stop " + drone.Name + ".")) return;
    var result = drone.CancelMovement();
    if (result.Succeeded) command.Reply(drone.Name + " stopped");
    else command.Alert(result.Reason);
}, mission => mission.HasStarted && !mission.IsExiting);
```

The API checks the command, arguments and drone identities again on repeat.
Try switching drones between two `holdhere` calls. You'll get a fresh prompt.
With `holdhere 1` the target stays drone 1 even if you change selection.
A replacement drone using that number still needs its own confirmation.

A sequence can't confirm an action. A failed handler clears the pending
request. For an on-screen prompt use `Terminal.PendingConfirmation`,
`Terminal.Confirm()` and `Terminal.CancelConfirmation()`.

## Run an existing command

After adding `locate`, bind **Shift+F8** in `Setup`. Press it in a mission
while the terminal input is closed to see the help for your new command.

```csharp
Controls.Bind(mod, "locatehelp", KeyCode.F8, key =>
{
    var result = Terminal.Execute("help locate");
    if (!result.Succeeded) Logger.LogWarning(result.Reason);
}, InputLayer.Mission, KeyModifiers.Shift);
```

`Terminal.Execute` reports whether Duskers received the line. A command
can still be queued or need confirmation. Check `Terminal.Executed` for
`Handled`, `Queued` and `ConfirmationRequested`. Submitting another line
from inside a command handler, while typing or with a window in focus can fail.

`Terminal.Sequence("locate 1", "locate 2")` sends one line. The limit is
100 characters including separators.

## Intercept a line or a single command

Use `Terminal.Sending` to inspect the full line before aliases expand.
You can edit `e.Text` or cancel the whole line with `e.Cancel(reason)`.
To skip just one command in a sequence, add this to `Setup`.

```csharp
Terminal.Executing.Subscribe(mod, e =>
{
    if (e.Name == "locate" && e.IsPartOfSequence)
        e.Cancel("Use locate separately.");
});
```

Try `locate 1; shipnotes`. You'll see `Use locate separately.` followed
by the drone count. When you send this line from code, `Terminal.Execute`
returns `Cancelled` even though `shipnotes` ran. Check `Terminal.Executed`
for each command before retrying a sequence.

## Aliases and prediction

At startup DuskersAPI imports shortcuts from the vanilla `alias.txt` into
the modded profile. Opening a session imports the modded shortcuts into
that slot. New definitions and updates to unchanged imports carry over.
Local edits and deletions stay local. DuskersAPI never writes to the
vanilla file. Use `alias` in a mission to edit the current profile.

Add this after registering `locate` in `Setup`. Then `findcrew 1 2` expands
to `locate 1 2`. Removing the mod leaves the player's alias file untouched.

```csharp
var shortcut = Aliases.Register(mod, "findcrew", "locate $*");
```

- `$*` forwards all words. Use `shortcut.Set("locate $1")` to require the
  first word. `$1` through `$9` select individual words. Missing words,
  loops or oversized expansions reject the entire line.
- `shortcut.Dispose()` removes the alias early. `Aliases.Player` lists
  the player's aliases. `Aliases.OpenEditor()` opens the game's editor.
- `Terminal.Predict("loc")` returns suggestions. Subscribe to
  `Terminal.Predicting` and call `e.Suggest(word)` to add one.

## My command is missing

1. Check **F3**. Is the plugin that supplies the command loaded? If it is
   disabled in **F3 → L**, enable it and restart.
2. Enter a mission. The last argument to `mod.Command` controls when the
   command is available for help, completion and execution. Keep it fast.
3. Check the name. Use 1–100 ASCII letters, digits or underscores, starting
   with a letter. Names ignore case. Duskers reserves `h`, `he`, `hel`,
   `help`, `clear` and shortcuts like `d1` and `a2`.
4. Search `BepInEx/LogOutput.log` for the command and plugin ID. Duplicate
   registrations throw. Native commands, unequipped upgrades and player
   aliases take priority. Change the mod's command name and try again.

## History and layout

| Goal | Call |
| --- | --- |
| Read recall history, oldest first | `Terminal.History`. Repeats move to the end. |
| Count uses during this mission | `Terminal.Uses("locate")` excludes vetoes and pending confirmations. |
| Enlarge the console | `Terminal.Layout(true, 16)` uses 16-point text. The third argument sets the position. |
| Scroll the console | `Terminal.Scroll(new Vector2(0, 1))` sets horizontal and vertical values from 0 to 1. |

If you use `Terminal.Register` directly, dispose its return value yourself.
`mod.Command` handles that cleanup for you.

[All terminal methods](reference/terminal.md) · [Guide index](README.md)
