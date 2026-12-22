// Last edited: 2026-12-22T09:13:39Z by Aaron Ba
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    [HarmonyPatch(typeof(MenuPanelUI), nameof(MenuPanelUI.AddMenuItem))]
    internal static class ModsMenuPatch
    {
        private static void Prefix(ref DuskersMenuItem menuItem,
            List<MenuPanelUI.UITextWithValue> ___menuItems)
        {
            // MainMenu.LoadMenu adds a null spacer after Stats. Reuse its index
            // so the keyboard highlights for every subsequent row stay aligned.
            if (menuItem != null || ___menuItems == null || ___menuItems.Count == 0)
                return;

            var previous = ___menuItems[___menuItems.Count - 1]?.Text?.underlyingMenuItem;
            var action = previous?.SelectAction;
            if (action?.Target is MainMenu && action.Method.Name == "ShowStats")
                menuItem = new DuskersMenuItem("[F3] Mods (WIP)", KeyCode.F3, Open, ___menuItems.Count, false);
        }

        private static void Open(DuskersMenuItem item)
        {
            MenuPanelUI.Instance.Clear();
            // MenuScreenClass constructs and pushes the screen automatically.
            new ModsMenu();
        }
    }
}
