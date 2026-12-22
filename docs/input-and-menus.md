# Input, menus and translated panels

Register hooks once in your plugin's `Awake` after `mod = Mods.Register(this)`.
Create scene objects when the relevant scene is ready.

## Bind a button

```csharp
var key = Controls.Bind(mod, "stock", KeyCode.F7, _ =>
    Screens.Notify(mod, "Scrap " + Cargo.Get(Supply.Scrap)), InputLayer.Map);
Controls.Bind(mod, "stockpad", KeyCode.JoystickButton2, _ =>
    Screens.Notify(mod, "Scrap " + Cargo.Get(Supply.Scrap)), InputLayer.Map);
```

`Controls.Focus` identifies the current input layer. Default bindings run during
map and mission play. Text fields, the command line, dialogs and other panels
have separate layers. Subscribe to `FocusChanged` to follow transitions.

- `key.Rebind(KeyCode.F8, KeyModifiers.Shift)` requires that exact combination.
- `key.Conflicts` lists other mod bindings with overlapping layers. Higher priority
  runs first, then registration order. Only the first eligible handler runs.
- `Controls.Capture(mod)` returns a lease that limits mod shortcuts to the owner.
  Dispose it when finished. Native game controls keep working. Menu shortcuts
  take precedence. Avoid keys already used by gameplay.
- `Controls.Press(keyCode, modifiers)` routes a press from another input device.

## Add a native menu action

```csharp
GameMenus.Opening.Subscribe(mod, menu => {
    if (menu.Kind != MenuKind.Pause || menu.Uses(KeyCode.F7)) return;
    menu.Add(mod, "[F7] Supplies", KeyCode.F7, () => {
        Screens.Window(mod, "Supplies", new WindowAction("Scrap", () =>
            Dialogs.Warn("Scrap", Cargo.Get(Supply.Scrap).ToString())));
    });
});
```

`MenuKind.Main` and `MenuKind.Options` use the same hook. Add rows during
`Opening`. Read the finished screen in `Opened`. Use `GameMenus.Pause()`,
`Options()` and `Back()` to navigate. Check each action result.
See [training and help](training.md) for hints and confirmation dialogs.

## Add a panel to inventory

```csharp
var box = new Rect(24, 48, 200, 58);
var panel = Screens.Panel(mod, InputLayer.Inventory, box, "Supplies",
    PanelStyle.HighContrast);
panel.Translate(mod.ContentIdFor("stock"), "Supplies");
```

`Screens.Inventory(true)` opens modifications from the map. Pass false to close.
`BoardingPanel`, `TradingPanel`, `InventoryPanel` and `SwapPanel` expose native
controls in their scenes. Choose `InputLayer.Boarding` or `Trade` for other
panels. Use `InputLayer.None` to display a panel throughout its scene.

Coordinates are pixels from the top left. `Screens.Tooltip` adds a hover
rectangle. `Screens.Notify` stacks timed notices. `Screens.Status` writes a
mission status line. Panels ignore clicks and expire when their mod or scene
unloads. Set `panel.Style` for font, scale, foreground and background, or use
`panel.Label` for direct access to the Unity text control.

## Supply translations

```csharp
Localization.Load(mod, "es", System.IO.Path.Combine(directory, "es.txt"));
Localization.Select("es-MX");
```

Use UTF-8 text with one `key=value` per line, such as `stock=Recursos`.
Use `\n` inside a value for a new line. Keys are scoped to the mod.
`Localization.Text(id, fallback)` checks the selected language, its parents,
English, then the fallback or key. Selecting a language affects all API
translations. Translated panels refresh on the next frame.

## Boot and loading

`Screens.Booting` supplies the native logo, labels and progress canvas.
`Screens.SkipBoot()` runs the normal finish step. `BootFinished` fires as
that step starts. During universe generation, `Screens.Loading` reports
`Fraction` from 0 to 1 and lets you replace `Status`. For every scene,
including training, use `Api.SceneChanged`.
