using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace DuskersAPI
{
    public static class Api
    {
        private static readonly HashSet<string> features = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<string> recent = new Queue<string>();
        private static readonly List<string> failures = new List<string>();
        private static string scene;
        private static string campaign;
        private static bool training;
        private static volatile bool campaignDirty;
        internal static volatile bool Accepting;

        public static Version Version { get; } = typeof(Plugin).Assembly.GetName().Version;
        public static string GameVersion { get; private set; }
        public static bool IsReady { get; private set; }
        public static bool Supports(string feature) => feature != null && features.Contains(feature);
        public static string[] Features
        {
            get
            {
                var result = new string[features.Count];
                features.CopyTo(result);
                Array.Sort(result, StringComparer.Ordinal);
                return result;
            }
        }
        public static string[] Errors => failures.ToArray();
        public static bool TraceEvents { get; set; }
        public static bool MeasureHandlers { get; set; }
        public static string[] RecentEvents => recent.ToArray();

        public static GameEvent<Version> Ready { get; } = new GameEvent<Version>("api.ready");
        public static GameEvent<Version> ShuttingDown { get; } = new GameEvent<Version>("api.shutdown");
        public static GameEvent<Change<string>> SceneChanged { get; } = new GameEvent<Change<string>>("scene.changed");
        public static GameEvent<Change<string>> CampaignChanged { get; } = new GameEvent<Change<string>>("campaign.changed");
        public static GameEvent<MissionSnapshot> MissionLoaded { get; } = new GameEvent<MissionSnapshot>("mission.loaded");
        public static GameEvent<MissionSnapshot> MissionStarted { get; } = new GameEvent<MissionSnapshot>("mission.started");
        public static GameEvent<MissionSnapshot> MissionUnloaded { get; } = new GameEvent<MissionSnapshot>("mission.unloaded");

        public static bool IsCompatible(Version minimum, string gameVersion = null) =>
            (minimum == null || Version >= minimum) && (gameVersion == null || gameVersion == GameVersion);

        internal static void Trace(string owner, string name)
        {
            if (recent.Count == 128) recent.Dequeue();
            recent.Enqueue(name + " -> " + owner);
        }

        internal static void Report(string owner, string operation, Exception error)
        {
            string message = owner + " [" + operation + "] " + error.Message;
            if (failures.Count == 64) failures.RemoveAt(0);
            failures.Add(message);
            Mission.ReportError?.Invoke(new InvalidOperationException(message, error));
        }

        internal static void Initialize()
        {
            failures.Clear();
            recent.Clear();
            Accepting = true;
            // Read the runtime field. A direct reference to a game const would
            // bake the build machine's game version into every plugin binary.
            var field = typeof(GlobalSettings.Constants).GetField("GAME_VERSION");
            GameVersion = field == null ? "unknown" :
                ((float)field.GetRawConstantValue()).ToString("0.000", CultureInfo.InvariantCulture);
            features.UnionWith(new[] { "missions", "terminal", "storage", "events", "scheduler", "content", "multiplayer" });
        }

        internal static void Install(Harmony harmony, string feature, params Type[] patches)
        {
            try
            {
                foreach (var patch in patches)
                {
#if NET35
                    if (Environment.GetEnvironmentVariable("DUSKERS_API_TRACE_PATCHES") == "1")
                        UnityEngine.Debug.Log("Installing DuskersAPI patch " + patch.Name);
#endif
                    harmony.PatchAll(patch);
                }
                features.Add(feature);
            }
            catch (Exception error) { Report(Plugin.PluginId, feature, error); }
        }

        internal static void Start()
        {
            GameThread.Start();
            IsReady = true;
            foreach (var context in Mods.Registered) context.Start();
            Ready.Raise(Version);
            SceneLoaded();
        }

        internal static void SceneLoaded()
        {
            if (!IsReady) return;
            var before = scene;
            scene = SceneManager.GetActiveScene().name;
            SceneChanged.Raise(new Change<string>(before, scene));
            campaignDirty = true;
        }

        internal static void CampaignDirty() => campaignDirty = true;

        internal static void RefreshCampaign()
        {
            if (!IsReady || !GameThread.IsCurrent)
            {
                campaignDirty = true;
                return;
            }
            campaignDirty = false;
            training = GlobalSettings.IsTutorial;
            string before = campaign;
            campaign = Campaign.Id;
            if (before != campaign)
            {
                GameHooks.Campaign(campaign);
                CampaignChanged.Raise(new Change<string>(before, campaign));
            }
        }

        internal static void Update()
        {
            if (!IsReady) return;
            Mods.RemoveDestroyed();
            GameThread.Update();
            if (campaignDirty || training != GlobalSettings.IsTutorial) RefreshCampaign();
        }

        internal static void Shutdown()
        {
            Accepting = false;
            if (IsReady) ShuttingDown.Raise(Version);
            Mods.Shutdown();
            IsReady = false;
            GameThread.Shutdown();
            features.Clear();
            scene = campaign = null;
        }
    }
}
