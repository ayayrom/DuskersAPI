# Training and help

Call `Training.Launch()` at the main menu. It starts the game's training
mission with the normal training board. Change lessons in `Training.Preparing`.
The game builds a new plan on every restart.

```csharp
bool selected = false;
World.SelectionChanged.Subscribe(mod, e => selected = e.After != null);
Training.Preparing.Subscribe(mod, plan => {
    selected = false;
    plan.Insert(mod, 0, "Select a drone.", () => selected);
});
Training.Started.Subscribe(mod, step => Logger.LogInfo(step.DisplayText));
```

The completion test runs every frame.
`plan[index]` exposes a native step, and `plan.RemoveAt(index)` removes
one. Avoid removing steps with setup actions that later steps depend on.
`Training.Current` is the displayed step. `Training.Ended` reports a step
as the game switches to the next one, including jumps.

## Contextual help

```csharp
HelpTopics.Add(mod, "survey", "Use survey to check nearby rooms.");
Hints.On(mod, Cargo.Changed, e => e.Resource == Supply.Scrap && e.Current > e.Previous
    ? "Scrap pays for repairs." : null);
```

The manual gains a **Mods** section. Use a distinct topic name. Disposing
the registration removes the page. `Hints.Show(text, seconds)` respects
the hints setting and leaves the training display to the tutorial.
`Hints.Dismiss()` dismisses an API tip.

## Notices and decisions

```csharp
Dialogs.Opening.Subscribe(mod, e => {
    if (e.Title == "Survey complete" && e.CanSuppress) e.Suppress();
});
Dialogs.Ask(mod, "Survey", "Scan again?", answer => {
    if (answer.Button == ModalWindowResult.Yes) ScanAgain();
});
```

`Dialogs.Warn(title, text)` returns a cancelled result if suppressed.
Only OK notices with no callback can be suppressed. Check `Dialogs.Visible`
or handle an unavailable result if a prompt is already open. Use
`ModalWindowType.OKCancelInput` for a native input field.
