using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    [BepInPlugin(PluginId, "DuskersAPI", "0.1.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        private const string PluginId = "ayayrom.duskers.api";
        private Harmony harmony;

        private void Awake()
        {
            harmony = Harmony.CreateAndPatchAll(typeof(ModsMenuPatch), PluginId);
            Logger.LogInfo("Mods menu patch loaded (F3).");
        }

        private void OnDestroy()
        {
            harmony?.UnpatchSelf();
        }
    }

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

    internal sealed class ModsMenu : MenuScreenClass
    {
        protected override void Initialize()
        {
            ActiveText = "Mods (WIP)";
            IgnoreCancel = false;
            base.Initialize();
        }

        public override void LoadMenu()
        {
            string status = "BepInEx plugins loaded (" + Chainloader.PluginInfos.Count + ")";
            MenuPanelUI.Instance.AddMenuItem(new DuskersMenuItem(status, KeyCode.None, null, 0, true));
            base.LoadMenu();
        }
    }
}
