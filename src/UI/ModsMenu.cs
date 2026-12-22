// Last edited: 2026-12-22T09:13:39Z by Aaron Ba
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
            base.LoadMenu();
        }
    }
}
