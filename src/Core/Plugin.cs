using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    [BepInPlugin(PluginId, "DuskersAPI", BuildVersion.Number)]
    public sealed partial class Plugin : BaseUnityPlugin
    {
        public const string PluginId = LoadProfileStore.ApiId;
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
                FailureLog.Flush();
                return;
            }

            Mission.ReportError = error => Logger.LogError(error);
            harmony = new Harmony(PluginId);
            Api.Initialize();
            FailureLog.Listen();
            Api.Install(harmony, "crash-reports", typeof(CrashReport));
            Api.Install(harmony, "mods-menu", typeof(ModsMenuPatch), typeof(TextPrompt));
            Api.Install(harmony, "profile-preferences", typeof(ProfilePreferences));
            Api.Install(harmony, "save-events", typeof(LoadPatch), typeof(SavePatch), typeof(SeedPatch));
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
                try
                {
                    Logger.LogFatal("Cannot safely open the modded profile. Duskers will exit.");
                    Logger.LogFatal(error);
                    FailureLog.Flush();
                }
                finally { Application.Quit(); }
                return;
            }
            // Compiling gameplay patches can run GlobalSettings' type initializer,
            // which reads a save. Wait for the complete BepInEx plugin list.
            GameHooks.Install(harmony);
            Api.Start();
            GameHooks.Started();
        }

        private void OnLevelWasLoaded(int level) => Api.SceneLoaded();

        private void LateUpdate()
        {
            if (!ModdedRun.IsActive || !Api.IsReady) return;
            Api.Update();
            if (monitor == null) monitor = new MissionMonitor();
            monitor.Update(Time.realtimeSinceStartup);
            GameHooks.Update();
        }

        private void OnDestroy()
        {
            try { monitor?.Unload(); }
            finally
            {
                GameHooks.Stop();
                Api.Shutdown();
                FailureLog.Stop();
                Terminal.Shutdown();
                Mission.ReportError = null;
                harmony?.UnpatchSelf();
            }
        }
    }
}
