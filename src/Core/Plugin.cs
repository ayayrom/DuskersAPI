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
            ModdedRun.BeginStartup();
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

        private void Start()
        {
            ModdedRun.EndStartup();
            if (ModdedRun.IsActive)
                Logger.LogInfo("Modded profile active. Steam score and achievement writes disabled. " +
                    ModdedRun.ProfileDirectory);
        }

        private void LateUpdate()
        {
            // BepInEx can run Awake on the loader thread in Duskers.
            if (monitor == null) monitor = new MissionMonitor();
            monitor.Update(Time.realtimeSinceStartup);
        }

        private void OnDestroy()
        {
            ModdedRun.EndStartup();
            try { monitor?.Unload(); }
            finally
            {
                Terminal.Shutdown();
                Mission.ReportError = null;
                harmony?.UnpatchSelf();
            }
        }
    }
}
