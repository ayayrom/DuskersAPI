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
                ModdedRun.Initialize(message => Logger.LogWarning(message));
            }
            catch (System.Exception error)
            {
                Logger.LogFatal("Could not isolate the modded run. Duskers will exit to protect vanilla progress.");
                Logger.LogFatal(error);
                return;
            }

            Mission.ReportError = error => Logger.LogError(error);
            harmony = new Harmony(PluginId);
            try
            {
                harmony.PatchAll(typeof(ModsMenuPatch));
                harmony.PatchAll(typeof(LoadPatch));
                harmony.PatchAll(typeof(SavePatch));
                harmony.PatchAll(typeof(SeedPatch));
                Logger.LogInfo("Mods menu patch loaded (F3).");
            }
            catch (System.Exception error)
            {
                Logger.LogError(error);
            }
        }

        private void Start()
        {
            try
            {
                string directory = ModdedRun.RequireProfile();
                Logger.LogInfo("Modded profile active. Steam score and achievement writes disabled. " + directory);
            }
            catch (System.Exception error)
            {
                Logger.LogFatal("Cannot safely open the modded profile. Duskers will exit.");
                Logger.LogFatal(error);
                Application.Quit();
            }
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
