# Show scrap on a key press or in a menu

## Bind a button

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
Open the campaign map and press **F7** or joystick button 2. A notice
shows the ship's scrap balance. Open a text field and try again. The
shortcut should stay quiet while you type.

```csharp
Action<Shortcut> showStock = key =>
{
    if (Cargo.Available) Screens.Notify(mod, "Scrap: " + Cargo.Get(Supply.Scrap));
};
var stockKey = Controls.Bind(mod, "stock", KeyCode.F7, showStock, InputLayer.Map);
Controls.Bind(mod, "stockpad", KeyCode.JoystickButton2, showStock, InputLayer.Map);
```

**Nothing happens?** Check `Controls.Focus`. The map, mission, terminal,
inventory and dialogs have different input layers. `stockKey.Conflicts` lists
other mod bindings that overlap. The first eligible handler wins, by priority
then registration order. A menu can reserve a key.

To change the binding, add `stockKey.Rebind(KeyCode.F8, KeyModifiers.Shift);`.
It now requires exactly **Shift+F8**. Several other guides use that combination.
Try those examples separately or assign different keys.

- `Controls.Press` routes another device's input through the same checks.
- `Controls.Capture(mod)` reserves mod shortcuts for your plugin until you
  dispose the returned handle. Native game controls keep working.

## Add a native menu action

For a pause-menu entry, add this in **Setup**. Pause a campaign mission.
Choose **F7 – Supplies** to see the balance in a dialog.

```csharp
GameMenus.Opening.Subscribe(mod, menu =>
{
    if (menu.Kind != MenuKind.Pause || menu.Uses(KeyCode.F7) || !Cargo.Available) return;
    menu.Add(mod, "[F7] Supplies", KeyCode.F7, () =>
    {
        var result = Dialogs.Warn("Ship scrap", Cargo.Get(Supply.Scrap).ToString());
        if (!result.Succeeded) Logger.LogWarning(result.Reason);
    });
});
```

Add rows during `Opening`. Inspect the finished screen in `Opened`.
Use `MenuKind.Main` or `MenuKind.Options` for other menus. A row is
skipped here if F7 is taken or no campaign inventory is available.

## Add a panel to inventory

Add this to **Setup**. Open the modifications screen from the map.
A high-contrast `Supplies` label should appear near the top left and
disappear when you close the screen.

```csharp
Campaign.MapReady.Subscribe(mod, player =>
{
    var box = new Rect(24, 48, 200, 58);
    var panel = Screens.Panel(mod, InputLayer.Inventory, box, "Supplies",
        PanelStyle.HighContrast);
    panel.Translate(mod.ContentIdFor("stock"), "Supplies");
});
```

The four numbers are left, top, width and height in pixels. Panels let clicks
pass through. They disappear when their scene or mod unloads. Use
`InputLayer.Boarding` or `Trade` for those screens. `InputLayer.None` keeps
a panel visible throughout its scene.

Use `Screens.Tooltip` for hover text, `Screens.Notify` for a timed notice or
`Screens.Status` for a mission status line. For a choice, use a
[dialog](training.md#notices-and-decisions) or `Screens.Window`.

## Supply translations

Create `es.txt` beside `ShipNotes.dll` with this UTF-8 text.

```text
stock=Recursos
```

Add these lines in **Setup**, before the panel code. Selecting a language
affects all API translations. Use the second line only to test the fallback.

```csharp
Localization.Load(mod, "es", Path.Combine(Path.GetDirectoryName(Info.Location), "es.txt"));
Localization.Select("es-MX");
```

The same panel should now say `Recursos`. The API checks `es-MX`, then `es`,
English and finally the fallback text or key. Use one `key=value` per line.
Use `\n` within a value for a line break. Keys belong to the registering mod.

## Boot and loading

`Screens.Booting` exposes the game's logo, labels and progress canvas.
`SkipBoot()` runs the normal finish step. `BootFinished` fires when it
begins. During universe generation, `Screens.Loading` reports a fraction
from 0 to 1 and lets you change the status text. For scene changes,
including training, use `Api.SceneChanged`.

[Input and screen methods](reference/interface.md) · [Guide index](README.md)
