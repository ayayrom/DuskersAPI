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
            try
            {
                ModdedRun.Initialize();
            }
            catch (System.Exception error)
            {
                Logger.LogFatal("Could not isolate the modded run. Duskers will exit to protect vanilla progress.");
                Logger.LogFatal(error);
                return;
            }

            Logger.LogInfo("Modded profile active. Steam score and achievement writes disabled. " +
                ModdedRun.ProfileDirectory);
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
            // Awake can run on the loader thread. Request a clean exit on Unity's main thread.
            if (!ModdedRun.IsActive) Application.Quit();
        }

        private void LateUpdate()
        {
            if (!ModdedRun.IsActive) return;
            if (monitor == null) monitor = new MissionMonitor();
            monitor.Update(Time.realtimeSinceStartup);
        }

        private void OnDestroy()
        {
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
