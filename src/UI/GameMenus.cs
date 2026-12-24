using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public enum MenuKind { None, Main, Pause, Options, Other }

    public sealed class MenuOpening
    {
        private List<MenuPanelUI.UITextWithValue> rows;
        public MenuScreenClass Screen { get; }
        public MenuKind Kind => GameMenus.KindOf(Screen);
        internal MenuOpening(MenuScreenClass screen, List<MenuPanelUI.UITextWithValue> items)
        { Screen = screen; rows = items; }
        internal void Close() => rows = null;
        public bool Uses(KeyCode key) => key == KeyCode.Escape || key == KeyCode.B && !Screen.IgnoreCancel ||
            GameMenus.Taken(rows, key);

        /// <summary>Append a selectable row before the game's Back action.</summary>
        public DuskersMenuItem Add(ModContext owner, string text, KeyCode key, Action action, string detail = "")
        {
            if (rows == null) throw new InvalidOperationException("Add rows during GameMenus.Opening.");
            if (owner == null || action == null || string.IsNullOrEmpty(text)) throw new ArgumentException("Supply a menu action.");
            owner.Check();
            if (Uses(key))
                throw new ArgumentException("This menu already uses " + key + ".");
            var item = new DuskersMenuItem(text, key, _ =>
            {
                if (!owner.IsDisposed) owner.Invoke("menu.select", GameMenus.Run, action);
            }, rows.Count, false) { Description = detail ?? "" };
            GameMenus.FitLabel(MenuPanelUI.Instance.AddMenuItem(item));
            return item;
        }
    }

    public static class GameMenus
    {
        private static readonly FieldInfo stack = AccessTools.Field(typeof(MenuPanelUI), "screenStack");
        private static readonly FieldInfo items = AccessTools.Field(typeof(MenuPanelUI), "menuItems");
        private static MenuPanelUI Panel => GameThread.IsCurrent ? MenuPanelUI.Instance : null;
        public static GameEvent<MenuOpening> Opening { get; } = new GameEvent<MenuOpening>("menu.opening");
        public static GameEvent<MenuScreenClass> Opened { get; } = new GameEvent<MenuScreenClass>("menu.opened");
        internal static void Run(Action callback) => callback();

        internal static void FitLabel(MenuPanelUI.UITextWithValue row)
        {
            // The game gives each row a fixed height and clips wrapped text.
            var label = row.Text.label;
            label.resizeTextMaxSize = label.fontSize;
            label.resizeTextMinSize = 10;
            label.resizeTextForBestFit = true;
        }

        public static MenuScreenClass Current
        {
            get
            {
                var panel = Panel;
                if (panel == null || !panel.gameObject.activeInHierarchy) return null;
                var list = (List<MenuScreenClass>)stack.GetValue(panel);
                return list == null || list.Count == 0 ? null : list[list.Count - 1];
            }
        }

        public static MenuKind Kind => KindOf(Current);
        internal static MenuKind KindOf(MenuScreenClass menu) => menu == null ? MenuKind.None :
            menu is MainMenu ? MenuKind.Main : menu is PauseMenu ? MenuKind.Pause :
            menu is OptionsMenu ? MenuKind.Options : MenuKind.Other;

        internal static bool Taken(List<MenuPanelUI.UITextWithValue> rows, KeyCode key)
        {
            if (key == KeyCode.None || rows == null) return false;
            foreach (var row in rows)
            {
                var item = row?.Text?.underlyingMenuItem;
                if (item != null && (item.ShortcutKey == key || item.ShortcutKeyIncrease == key ||
                    item.ShortcutKeyDecrease == key)) return true;
            }
            return false;
        }

        public static bool Uses(KeyCode key) => Current != null &&
            Taken((List<MenuPanelUI.UITextWithValue>)items.GetValue(Panel), key);

        public static ActionResult Back() => GameActions.Run("menu.back", null, () =>
        {
            var current = Current;
            if (current == null || current.IgnoreCancel || Panel.IgnoreCancel || Dialogs.Visible) return World.Blocked("No menu to go back from.");
            Panel.PopMenu(current);
            return ActionResult.Success;
        });

        public static ActionResult Options() => GameActions.Run("menu.options", null, () =>
        {
            if (Kind != MenuKind.Main && Kind != MenuKind.Pause || Dialogs.Visible)
                return World.Blocked("Open options from the main or pause menu.");
            Panel.Clear();
            new OptionsMenu();
            return ActionResult.Success;
        });

        public static ActionResult Pause() => GameActions.Run("menu.pause", null, () =>
        {
            if (Current != null || Dialogs.Visible || PauseMenu.Instance != null || GlobalSettings.GameIsOver ||
                (Controls.Focus & InputLayer.Gameplay) == 0)
                return World.Blocked("A menu is already open.");
            if (World.IsLoaded && GameplayManager.Instance != null && GameplayManager.Instance.WindowState == GameWindowStates.None)
                GameplayManager.Instance.ShowPauseMenuPostDeath(false);
            else if (GalaxyMapManager.Instance != null && !Travel.IsMoving && !GalaxyMapManager.ShowingUI)
                AccessTools.Method(typeof(GalaxyMapManager), "ShowPauseMenu").Invoke(GalaxyMapManager.Instance, null);
            else return World.Blocked("Wait for the map or mission.");
            return Kind == MenuKind.Pause ? ActionResult.Success : World.Blocked("Could not open the pause menu.");
        });
    }

    [HarmonyPatch(typeof(MenuPanelUI), "PushMenu")]
    internal static class OpenMenuPatch
    {
        private static void Prefix(MenuScreenClass __0, List<MenuPanelUI.UITextWithValue> ___menuItems)
        {
            if (GameMenus.Opening.Count == 0 || ___menuItems == null) return;
            var menu = new MenuOpening(__0, ___menuItems);
            try { GameMenus.Opening.Raise(menu); }
            finally { menu.Close(); }
        }
        private static void Postfix(MenuScreenClass __0) => GameMenus.Opened.Raise(__0);
    }
}
