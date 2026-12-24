using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private int boots, bootDone, loading, mainActions, pauseActions, optionActions;
    private void HookScreens()
    {
        Screens.Booting.Subscribe(mod, screen => boots++);
        Screens.BootFinished.Subscribe(mod, screen => bootDone++);
        Screens.Loading.Subscribe(mod, load =>
        {
            Check(load.Fraction >= 0 && load.Fraction <= 1, "progress");
            loading++;
        });
        GameMenus.Opening.Subscribe(mod, page =>
        {
            if (page.Kind == MenuKind.Main)
            {
                page.Add(mod, "[F7] Probe integration settings and controls", KeyCode.F7, () => mainActions++);
                try { page.Add(mod, "Duplicate", KeyCode.F7, () => mainActions++); throw new Exception("duplicate key"); }
                catch (ArgumentException) { }
            }
            if (page.Kind == MenuKind.Pause) page.Add(mod, "[F7] Pause", KeyCode.F7, () => pauseActions++);
            if (page.Kind == MenuKind.Options) page.Add(mod, "[F7] Settings", KeyCode.F7, () => optionActions++);
        });
    }

    private void CheckMenus()
    {
        Log("menus " + GameMenus.Kind + " focus " + Controls.Focus + " boots " + boots + "/" + bootDone + " loading " + loading);
        Check(Api.Supports("menus") && GameMenus.Kind == MenuKind.Main && Controls.Focus == InputLayer.MainMenu, "main menu");
        Check(boots == 1 && bootDone == 1, "boot events");
        CheckLabelFits("[F7] Probe integration settings and controls");
        Select(KeyCode.F7);
        Check(mainActions == 1, "main menu action");
        int first = 0, other = 0;
        using (var primary = Controls.Bind(mod, "primary", KeyCode.F6, _ => first++, InputLayer.Menus, priority: 5))
        using (var later = Controls.Bind(mod, "later", KeyCode.F6, _ => other++, InputLayer.MainMenu))
        using (Controls.Bind(mod, "game", KeyCode.F8, _ => first++))
        {
            Check(primary.Conflicts.Length == 1 && Controls.Press(KeyCode.F6) && first == 1 && other == 0,
                "priority and conflict");
            primary.Enabled = false;
            Check(Controls.Press(KeyCode.F6) && other == 1, "binding disabled");
            later.Rebind(KeyCode.JoystickButton2, KeyModifiers.Shift);
            Check(!Controls.Press(KeyCode.F8) && !Controls.Press(KeyCode.JoystickButton2) &&
                Controls.Press(KeyCode.JoystickButton2, KeyModifiers.Shift) && other == 2, "gamepad and modifiers");
            using (Controls.Capture(mod))
                Check(Controls.CapturedBy == mod.Id && !Controls.Press(KeyCode.F7), "menu collision");
            later.Rebind(KeyCode.F7);
            Check(!Controls.Press(KeyCode.F7) && Controls.CapturedBy == null, "native shortcut priority");
            Ok(GameMenus.Options(), "options");
            Check(GameMenus.Kind == MenuKind.Options && Controls.Focus == InputLayer.Options, "options focus");
            Select(KeyCode.F7);
            Ok(GameMenus.Back(), "back");
            Check(optionActions == 1 && GameMenus.Kind == MenuKind.Main, "options action");
            int actions = 0;
            Ok(Screens.Window(mod, "Window", new WindowAction("Test", () => actions++)), "native window");
            Select(KeyCode.Alpha1);
            Check(actions == 1 && Controls.Focus == InputLayer.Window, "custom window actions");
            Ok(GameMenus.Back(), "close window");
        }
        Check(GameMenus.Kind == MenuKind.Main && !Controls.Press(KeyCode.F6), "shortcut disposal");
    }

    private void CheckPauseMenu()
    {
        Log("mission focus " + Controls.Focus + " progress events " + loading);
        Ok(GameMenus.Pause(), "pause menu");
        Check(GameMenus.Kind == MenuKind.Pause && Controls.Focus == InputLayer.Pause && GlobalSettings.IsGamePaused, "paused");
        Select(KeyCode.F7);
        Ok(GameMenus.Back(), "resume");
        Check(pauseActions == 1 && !GlobalSettings.IsGamePaused, "resumed");
        Ok(Screens.Status("Probe ready"), "mission status message");
    }

    private ScreenPanel inventoryPanel, boardingPanel, tooltip, notice, olderNotice;
    private int focusEvents;
    private void OpenPanels()
    {
        if (LogUI.Instance.IsShowing) LogUI.Instance.CloseWindow();
        Log("loading " + loading + " focus " + Controls.Focus + " inventory " + (Screens.InventoryPanel != null));
        Check(loading > 0 && Controls.Focus == InputLayer.Map, "loading and map");
        Controls.FocusChanged.Subscribe(mod, e => focusEvents++);
        Localization.Register(mod, "en", new System.Collections.Generic.Dictionary<string, string> { ["supply"] = "Supplies" });
        Localization.Register(mod, "es", new System.Collections.Generic.Dictionary<string, string> { ["supply"] = "Recursos" });
        Localization.Select("en");
        var bounds = new Rect(20, 40, 220, 54);
        inventoryPanel = Screens.Panel(mod, InputLayer.Inventory, bounds, "", PanelStyle.HighContrast);
        boardingPanel = Screens.Panel(mod, InputLayer.Boarding, bounds, "Loadout");
        inventoryPanel.Translate(mod.ContentIdFor("supply"));
        olderNotice = Screens.Notify(mod, "Opening inventory");
        notice = Screens.Notify(mod, "Inventory");
        tooltip = Screens.Tooltip(mod, InputLayer.Inventory, new Rect(-5000, -5000, 10000, 10000), bounds, "Hover");
        Ok(Screens.Inventory(true), "open mods");
    }

    private void CheckInventoryPanel()
    {
        Log("inventory focus " + Controls.Focus + " panel " + inventoryPanel.Visible + " tip " + tooltip.Visible);
        Check(Screens.InventoryPanel.IsShowing && inventoryPanel.Visible && !boardingPanel.Visible && tooltip.Visible &&
            inventoryPanel.Text == "Supplies" && inventoryPanel.Label.color == Color.white &&
            inventoryPanel.Background.rectTransform.localScale.x == 1.25f, "visible panel");
        Check(olderNotice.Visible && notice.Visible && olderNotice.Bounds.y > notice.Bounds.yMax, "stacked notifications");
        olderNotice.Dispose();
        notice.Dispose();
        notice = Screens.Notify(mod, "Updated", 0.1f);
        Localization.Select("es-MX");
        inventoryPanel.Style = PanelStyle.Default;
        tooltip.Dispose();
    }

    private void CheckLanguage()
    {
        Check(inventoryPanel.Text == "Recursos" && inventoryPanel.Label.fontSize == 15 && !tooltip.IsCurrent,
            "language and theme switch");
        Ok(Screens.Inventory(false), "close mods");
    }

    private void CheckPanelClosed()
    {
        Check(!Screens.InventoryPanel.IsShowing && !inventoryPanel.Visible && !notice.IsCurrent, "panel and notice closed");
    }

    private void CheckBoardingPanel()
    {
        Log("boarding focus " + Controls.Focus + " changed " + focusEvents);
        Check(Screens.BoardingPanel.IsVisible && boardingPanel.Visible && focusEvents >= 3, "boarding visibility");
    }
}
