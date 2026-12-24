using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    [HarmonyPatch(typeof(MenuPanelUI), nameof(MenuPanelUI.AddMenuItem))]
    internal static class ModsMenuPatch
    {
        private static void Prefix(ref DuskersMenuItem menuItem,
            List<MenuPanelUI.UITextWithValue> ___menuItems, out bool __state)
        {
            __state = false;
            // MainMenu.LoadMenu adds a null spacer after Stats. Reuse its index
            // so the keyboard highlights for every subsequent row stay aligned.
            if (menuItem != null || ___menuItems == null || ___menuItems.Count == 0)
                return;

            var previous = ___menuItems[___menuItems.Count - 1]?.Text?.underlyingMenuItem;
            var action = previous?.SelectAction;
            if (action?.Target is MainMenu && action.Method.Name == "ShowStats")
            {
                string label = ModdedRun.BackupDirectory == null
                    ? "[F3] Mods (isolated profile)" : "[F3] Mods changed (backup saved)";
                menuItem = new DuskersMenuItem(label, KeyCode.F3, Open, ___menuItems.Count, false);
                __state = true;
            }
        }

        private static void Postfix(bool __state, MenuPanelUI.UITextWithValue __result)
        {
            if (__state) GameMenus.FitLabel(__result);
        }

        private static void Open(DuskersMenuItem item)
        {
            MenuPanelUI.Instance.Clear();
            // MenuScreenClass constructs and pushes the screen automatically.
            new ModsMenu();
        }
    }
}
