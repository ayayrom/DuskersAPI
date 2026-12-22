using BepInEx.Bootstrap;
using UnityEngine;

namespace DuskersAPI
{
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
            if (ModdedRun.IsActive)
                MenuPanelUI.Instance.AddMenuItem(new DuskersMenuItem(
                    "Modded profile | Steam scores and achievements disabled", KeyCode.None, null, 1, true));
            base.LoadMenu();
        }
    }
}
