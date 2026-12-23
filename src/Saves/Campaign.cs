using System;

namespace DuskersAPI
{
    /// <summary>The active game save. Read on Unity's main thread.</summary>
    public static partial class Campaign
    {
        private const string Marker = "DUSKERSAPI_CAMPAIGN";
        private static GameModeEnum lastMode;
        private static string lastMarker;
        private static string lastId;

        // Normal campaigns share the DEFAULT slot. Even the same seed can
        // be reused after a reset. Let the game erase/clone the ID with the universe.
        internal static void Identify(UniverseSaveFile universe)
        {
            Api.CampaignDirty();
            if (universe == null || universe.GetSetting("UNIVERSE_SEED", "") == "" ||
                universe.GetSetting(Marker, "") != "") return;
            universe.SaveSetting(Marker, Guid.NewGuid().ToString("N"));
        }

        /// <summary>Null in training or before a universe has been generated.</summary>
        public static string Id
        {
            get
            {
                var game = GameSaveFile.Instance;
                var universe = UniverseSaveFile.Instance;
                if (game == null || universe == null || GlobalSettings.IsTutorial) return null;
                string marker = universe.GetSetting(Marker, "");
                if (string.IsNullOrEmpty(marker)) return null;
                var mode = game.CurrentMode;
                if (mode != lastMode || marker != lastMarker)
                {
                    lastId = mode + "/" + marker;
                    lastMarker = marker;
                    lastMode = mode;
                }
                return lastId;
            }
        }

        /// <summary>Successful native save writes. Avoid triggering another save from this callback.</summary>
        public static event Action<SaveEvent> Saved;
        /// <summary>Successful native file loads, including newly created files.</summary>
        public static event Action<SaveEvent> Loaded;

        [ThreadStatic] private static bool reporting;

        internal static void Notify(string type, string path, bool loading)
        {
            if (type == "UniverseSaveFile" || type == "GameSaveFile") Api.CampaignDirty();
            var handlers = loading ? Loaded : Saved;
            if (handlers == null || reporting || string.IsNullOrEmpty(path)) return;

            reporting = true;
            try { Mission.Raise(handlers, new SaveEvent(type, path)); }
            finally { reporting = false; }
        }
    }

    public sealed class SaveEvent
    {
        /// <summary>GameSaveFile, UniverseSaveFile or GalaxySaveFile.</summary>
        public string Kind { get; }
        public string Path { get; }

        internal SaveEvent(string kind, string path)
        {
            Kind = kind;
            Path = path;
        }
    }
}
