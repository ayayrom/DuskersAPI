// Last edited: 2026-12-22T09:13:39Z by Aaron Ba
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    [BepInPlugin(PluginId, "DuskersAPI", "0.2.1")]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginId = "ayayrom.duskers.api";
        private MissionMonitor monitor;
        private Harmony harmony;

        private void Awake()
        {
            Mission.ReportError = error => Logger.LogError(error);
            harmony = new Harmony(PluginId);
            try
            {
                harmony.PatchAll(typeof(ModsMenuPatch));
                Logger.LogInfo("Mods menu patch loaded (F3).");
            }
            catch (System.Exception error)
            {
                Logger.LogError(error);
            }
        }

        private void LateUpdate()
        {
            // BepInEx can run Awake on the loader thread in Duskers.
            if (monitor == null) monitor = new MissionMonitor();
            monitor.Update(Time.realtimeSinceStartup);
        }

        private void OnDestroy()
        {
            try { monitor?.Unload(); }
            finally
            {
                Mission.ReportError = null;
                harmony?.UnpatchSelf();
            }
        }
    }
}
