# Input, menus and screens

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Show scrap on a key press or in a menu](../input-and-menus.md)

[`Controls`](#controls) · [`InputLayer`](#inputlayer) · [`KeyModifiers`](#keymodifiers) · [`Shortcut`](#shortcut) · [`GameMenus`](#gamemenus) · [`MenuKind`](#menukind) · [`MenuOpening`](#menuopening) · [`Dialogs`](#dialogs) · [`DialogAnswer`](#dialoganswer) · [`DialogRequest`](#dialogrequest) · [`LoadingProgress`](#loadingprogress) · [`Screens`](#screens) · [`PanelStyle`](#panelstyle) · [`ScreenMarker`](#screenmarker) · [`ScreenPanel`](#screenpanel) · [`WindowAction`](#windowaction) · [`Localization`](#localization)

## Controls

```csharp
public static class Controls
{
    public static Shortcut[] Bindings { get; }
    public static string CapturedBy { get; }
    public static InputLayer Focus { get; }
    public static GameEvent<Change<InputLayer>> FocusChanged { get; }

    public static Shortcut Bind(ModContext owner, string name, KeyCode key,
        Action<Shortcut> pressed, InputLayer layers = InputLayer.Gameplay,
        KeyModifiers modifiers = KeyModifiers.None, int priority = 0);
    // Limit mod shortcuts to one owner until disposal. Native controls keep their normal behavior.
    public static IDisposable Capture(ModContext owner);
    // Feed a press from another input device through the same routing as Unity buttons.
    public static bool Press(KeyCode key, KeyModifiers modifiers = KeyModifiers.None);
}
```

[Controls.cs](../../src/UI/Controls.cs)

## InputLayer

```csharp
[Flags]
public enum InputLayer
{
    None = 0,
    Boot = 1,
    Loading = 2,
    MainMenu = 4,
    Pause = 8,
    Options = 16,
    Menu = 32,
    Map = 64,
    Mission = 128,
    Boarding = 256,
    Trade = 512,
    Inventory = 1024,
    Dialog = 2048,
    Text = 4096,
    Overlay = 8192,
    Window = 16384,
    Gameplay = 192,
    Menus = 60,
}
```

[Controls.cs](../../src/UI/Controls.cs)

## KeyModifiers

```csharp
[Flags]
public enum KeyModifiers
{
    None = 0,
    Shift = 1,
    Control = 2,
    Alt = 4,
    Command = 8,
}
```

[Controls.cs](../../src/UI/Controls.cs)

## Shortcut

```csharp
public sealed class Shortcut : IDisposable
{
    public Shortcut[] Conflicts { get; }
    public bool Enabled { get; set; }
    public string Id { get; }
    public KeyCode Key { get; }
    public InputLayer Layers { get; }
    public KeyModifiers Modifiers { get; }
    public int Priority { get; }
    public bool Registered { get; }

    public void Dispose();
    public void Rebind(KeyCode key, KeyModifiers modifiers = KeyModifiers.None);
}
```

[Controls.cs](../../src/UI/Controls.cs)

## GameMenus

```csharp
public static class GameMenus
{
    public static MenuScreenClass Current { get; }
    public static MenuKind Kind { get; }
    public static GameEvent<MenuScreenClass> Opened { get; }
    public static GameEvent<MenuOpening> Opening { get; }

    public static ActionResult Back();
    public static ActionResult Options();
    public static ActionResult Pause();
    public static bool Uses(KeyCode key);
}
```

[GameMenus.cs](../../src/UI/GameMenus.cs)

## MenuKind

```csharp
public enum MenuKind
{
    None = 0,
    Main = 1,
    Pause = 2,
    Options = 3,
    Other = 4,
}
```

[GameMenus.cs](../../src/UI/GameMenus.cs)

## MenuOpening

```csharp
public sealed class MenuOpening
{
    public MenuKind Kind { get; }
    public MenuScreenClass Screen { get; }

    // Append a selectable row before the game's Back action.
    public DuskersMenuItem Add(ModContext owner, string text, KeyCode key, Action action,
        string detail = "");
    public bool Uses(KeyCode key);
}
```

[GameMenus.cs](../../src/UI/GameMenus.cs)

## Dialogs

```csharp
public static class Dialogs
{
    public static GameEvent<ModalWindowResult> Answered { get; }
    public static GameEvent<DialogRequest> Opening { get; }
    public static bool Visible { get; }

    public static ActionResult Ask(ModContext owner, string title, string message,
        Action<DialogAnswer> callback, ModalWindowType kind = ModalWindowType.YesNo,
        string initial = "");
    // Focus a single-line text field, including at the main menu. The filter runs on initial,
    // typed, pasted and submitted text. Only an OK answer contains input. Passwords use a blank
    // placeholder.
    public static ActionResult Prompt(ModContext owner, string title, string message,
        Action<DialogAnswer> callback, int characterLimit = 128, bool password = false,
        string initial = "", Func<char, bool> accepts = null);
    public static ActionResult Warn(string title, string message);
}
```

[Dialogs.cs](../../src/UI/Dialogs.cs) · [InputPrompt.cs](../../src/UI/InputPrompt.cs)

## DialogAnswer

```csharp
public sealed class DialogAnswer
{
    public ModalWindowResult Button { get; }
    public string Input { get; }
}
```

[Dialogs.cs](../../src/UI/Dialogs.cs)

## DialogRequest

```csharp
public sealed class DialogRequest
{
    public bool CanSuppress { get; }
    public ModalWindowType Kind { get; }
    public bool Suppressed { get; }
    public string Text { get; }
    public string Title { get; }

    public bool Suppress();
}
```

[Dialogs.cs](../../src/UI/Dialogs.cs)

## LoadingProgress

```csharp
public sealed class LoadingProgress
{
    public float Fraction { get; }
    public LoadingUI Native { get; }
    public string Status { get; set; }
}
```

[Screens.cs](../../src/UI/Screens.cs)

## Screens

```csharp
public static class Screens
{
    public static BoardingConfigUi BoardingPanel { get; }
    public static BootScreen Boot { get; }
    public static GameEvent<BootScreen> BootFinished { get; }
    public static GameEvent<BootScreen> Booting { get; }
    public static float FractionLoaded { get; }
    public static ModificationUI InventoryPanel { get; }
    public static GameEvent<LoadingProgress> Loading { get; }
    public static DroneSwapUi2 SwapPanel { get; }
    public static TradeUI TradingPanel { get; }

    public static ActionResult Inventory(bool open);
    public static ScreenPanel Notify(ModContext owner, string text, float seconds = 4,
        PanelStyle style = null);
    public static ScreenPanel Panel(ModContext owner, InputLayer layers, Rect bounds, string text,
        PanelStyle style = null);
    public static ActionResult SkipBoot();
    public static ActionResult Status(string text,
        ConsoleMessageType type = ConsoleMessageType.Info);
    public static ScreenPanel Tooltip(ModContext owner, InputLayer layers, Rect trigger,
        Rect bounds, string text, PanelStyle style = null);
    public static ActionResult Window(ModContext owner, string title,
        params WindowAction[] actions);
}
```

[ScreenPanel.cs](../../src/UI/ScreenPanel.cs) · [Screens.cs](../../src/UI/Screens.cs)

## PanelStyle

Colors, font and pixel scale for a mod surface. Does not edit game preferences.

```csharp
public sealed class PanelStyle
{
    public PanelStyle(Color background, Color foreground, int size = 15, float scale = 1,
        Font font = null);

    public Color Background { get; }
    public static PanelStyle Default { get; }
    public Font Font { get; }
    public Color Foreground { get; }
    public static PanelStyle HighContrast { get; }
    public float Scale { get; }
    public int Size { get; }
}
```

[ScreenPanel.cs](../../src/UI/ScreenPanel.cs)

## ScreenMarker

A scene-local, click-through label and optional texture. Repositioned in LateUpdate.

```csharp
public sealed class ScreenMarker : IDisposable
{
    public RawImage Icon { get; }
    public bool IsCurrent { get; }
    public Text Label { get; }
    public Vector2 Offset { get; set; }
    public Vector2 Position { get; }
    public bool Visible { get; }

    public void Dispose();
}
```

[ScreenMarker.cs](../../src/UI/ScreenMarker.cs)

## ScreenPanel

Non-interactive, scene-local Unity UI. Screen rectangles use top-left coordinates.

```csharp
public sealed class ScreenPanel : IDisposable
{
    public Image Background { get; }
    public Rect Bounds { get; set; }
    public bool Enabled { get; set; }
    public bool IsCurrent { get; }
    public Text Label { get; }
    public PanelStyle Style { get; set; }
    public string Text { get; set; }
    public CameraMode? View { get; set; }
    public bool Visible { get; }

    public void Dispose();
    public void Translate(string id, string missing = null);
}
```

[ScreenPanel.cs](../../src/UI/ScreenPanel.cs)

## WindowAction

```csharp
public sealed class WindowAction
{
    public WindowAction(string label, Action selected);

    public string Label { get; }
}
```

[Screens.cs](../../src/UI/Screens.cs)

## Localization

Translations for mod content, independent of the operating system locale.

```csharp
public static class Localization
{
    public static GameEvent<Change<string>> Changed { get; }
    public static string Language { get; }

    // One key=value per line. Blank lines and lines starting with # are ignored.
    public static IDisposable Load(ModContext owner, string locale, string path);
    public static IDisposable Register(ModContext owner, string locale,
        IDictionary<string, string> entries);
    public static void Select(string locale);
    public static string Text(string id, string fallback = null);
}
```

[Localization.cs](../../src/Content/Localization.cs)
