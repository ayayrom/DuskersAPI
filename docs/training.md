# Teach the player a new control

## Add a step to training

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
Start training from the main menu. The new first step asks you to select
a drone. Change the selection to move on. Check `BepInEx/LogOutput.log`
to see the text of each step as it starts.

```csharp
bool selected = false;
World.SelectionChanged.Subscribe(mod, e => selected = e.After != null);
Training.Preparing.Subscribe(mod, plan =>
{
    selected = false;
    plan.Insert(mod, 0, "Select a drone.", () => selected);
});
Training.Started.Subscribe(mod, step => Logger.LogInfo(step.DisplayText));
```

`Training.Launch()` also starts the normal training board from the main
menu. Each restart builds a new plan. Edit the plan inside `Preparing`.
Your completion test runs every frame, so keep it cheap. If the player
is stuck, inspect `Training.Current` and watch `Training.Ended` for jumps.
Before removing a step with `RemoveAt(index)`, check `plan[index]` for
setup that later lessons need.

## Contextual help

Add this in **Setup** to put ShipNotes in the manual's **Mods** section.
The hint appears when the player's scrap balance increases, provided
hints are enabled and training isn't using the display.

```csharp
HelpTopics.Add(mod, "shipnotes", "Type shipnotes in a mission to count your drones.");
Hints.On(mod, Cargo.Changed, change =>
    change.Inventory == Cargo.Native && change.Resource == Supply.Scrap &&
    change.Current > change.Previous ? "Scrap pays for repairs." : null);
```

Choose a unique topic name. Disposing the registration removes the page.
Use `Hints.Show(text, seconds)` for a timed tip and `Hints.Dismiss()` to
clear it.

## Notices and decisions

For a separate example, replace the code inside **Run**. In a mission,
enter `shipnotes`. Select **Yes** to show the number of deployed drones
or **No** to dismiss the question.

```csharp
int count = command.Mission.Drones.Count;
var result = Dialogs.Ask(mod, "ShipNotes", "Show fleet size?", answer =>
{
    if (answer.Button == ModalWindowResult.Yes)
        Screens.Notify(mod, "Deployed drones: " + count);
});
if (!result.Succeeded) command.Alert(result.Reason);
```

The answer arrives after the terminal handler returns. Use a notification
inside the callback because `command.Reply` is only valid during the handler.
If another dialog is open, `Dialogs.Visible` is true and the new request can
fail. Use `ModalWindowType.OKCancelInput` when you need text.

For a simple OK notice, `Dialogs.Warn(title, text)` returns a cancelled
result if suppressed. In `Dialogs.Opening`, check `CanSuppress` before
calling `Suppress()`. Only callback-free OK notices allow suppression.

[Training methods](reference/stories.md#training) · [Dialogs](reference/interface.md#dialogs) · [Guide index](README.md)
