using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    /// <summary>Temporarily open a local, persistent campaign slot from the main menu. The slot is retained
    /// for resumption. Return to the original profile before the main menu reads statistics and history.</summary>
    public sealed class SessionProfile : IDisposable
    {
        private static bool switching;
        private readonly List<DroneUpgradeType> known = GlobalSettings.DiscoveredUpgrades;
        private readonly List<DroneUpgradeType> exploring = GlobalSettings.DiscoveredUpgrades_Exploring;
        private readonly List<string> viewed = GlobalSettings.LogFilesAlreadyViewed;
        private readonly int bestDays = GlobalSettings.BestDaysSurvived;
        private readonly int universeDays = GlobalSettings.UniverseDaysSurvived;
        private readonly bool loaded = GlobalSettings.GameStateIsLoaded;
        private readonly bool commandeering = GlobalSettings.CommandeeringShip;
        private readonly bool preserve = GalaxyMapManager.PreserveData;
        private readonly int galaxy = GalaxySaveFile.CurrentGalaxyID;
        private readonly Dictionary<FieldInfo, object> previous = new Dictionary<FieldInfo, object>();
        private IDisposable root, lease;

        public static SessionProfile Current { get; private set; }
        public static GameEvent<Change<string>> Changed { get; } = new GameEvent<Change<string>>("profile.changed");
        public string OwnerId { get; }
        public string Directory { get; private set; }
        public Guid Slot { get; }
        public bool IsActive => Current == this;

        private SessionProfile(ModContext mod, Guid slot)
        {
            OwnerId = mod.Id;
            Slot = slot;
            Remember(typeof(ConfigFile), "_configFile");
            Remember(typeof(GameSaveFile), "_settingFileInstance");
            Remember(typeof(UniverseSaveFile), "_settingFileInstance", "dataPath");
            Remember(typeof(GalaxySaveFile), "_settingFileInstance", "galaxyPath");
            Remember(typeof(GlobalSettings), "_gameState");
        }

        private void Remember(Type type, params string[] names)
        {
            foreach (string name in names)
            {
                var field = AccessTools.Field(type, name) ?? throw new MissingFieldException(type.FullName, name);
                previous.Add(field, field.GetValue(null));
            }
        }

        /// <summary>Use a local group of letters, digits, hyphens or underscores and a nonempty, locally chosen GUID.</summary>
        public static SessionProfile Open(ModContext owner, string group, Guid slot)
        {
            GameThread.Require();
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            owner.Check();
            if (!Api.Supports("session-profiles") || switching || Current != null || GameMenus.Kind != MenuKind.Main ||
                World.IsLoaded || GlobalSettings.IsTutorial)
                throw new InvalidOperationException("Open one session profile at a time from the main menu.");
            switching = true;
            try
            {
                var profile = new SessionProfile(owner, slot);
                profile.Begin(owner, group);
                return profile;
            }
            finally { switching = false; }
        }

        private void Begin(ModContext mod, string group)
        {
            Equipment.Flush();
            root = ModdedRun.Enter(group, Slot);
            Current = this;
            Directory = ModdedRun.ProfileDirectory;
            try
            {
                lease = mod.OnDispose(Release);
                if (GameFileHelper.GetBaseGameFileLocation() != Directory)
                    throw new IOException("The game did not switch to the session profile.");
                Equipment.OnCampaign(null);
                foreach (var field in previous.Keys) field.SetValue(null, field.FieldType == typeof(string) ? "" : null);
                // The native getter constructs a placeholder player when the backing field is
                // empty. A stale loaded flag would skip actual save loading on the map.
                GlobalSettings.GameStateIsLoaded = false;
                GlobalSettings.CommandeeringShip = false;
                GameFileHelper.EnsureGameFileDirectoriesExist();
                LogManager.DeInitManager();
                GameSaveFile.ReInitSetting();
                GameSaveFile.Save("UNIVERSE_ID", "DEFAULT");
                // Session profiles bypass MainMenu.Reset. Without this stamp the
                // native generator uses pre-0.272 ship classes and unlimited cargo.
                if (GameSaveFile.Get("GAME_VER", 0f) == 0f)
                    GameSaveFile.Save("GAME_VER", GlobalSettings.Constants.GAME_VERSION);
                ProfilePreferences.Load(ModdedRun.RootDirectory);
                DroneNameGenerator.Reset();
                UniverseSaveFile.ReInitSetting();
                GalaxySaveFile.ReInitSetting();
                GlobalSettings.ResetDiscoveredUpgrades();
                var discoveries = GameSaveFile.GetDiscoveredUpgradesList();
                var explored = GameSaveFile.GetDiscoveredUpgradesExploringList();
                if (discoveries.Count > 0) GlobalSettings.DiscoveredUpgrades = discoveries;
                if (explored.Count > 0) GlobalSettings.DiscoveredUpgrades_Exploring = explored;
                GlobalSettings.LogFilesAlreadyViewed = new List<string>(GameSaveFile.GetStoryFilesReadList());
                GlobalSettings.BestDaysSurvived = GameSaveFile.GetBestDaysSurvived();
                GlobalSettings.UniverseDaysSurvived = UniverseSaveFile.Get("GSTATE", "UNIVERSE_DAYS", 0);
                GalaxyMapManager.PreserveData = false;
                ProfileAliases.Load(ModdedRun.RootDirectory, switching: true);
                Api.RefreshCampaign();
                Equipment.OnCampaign(Campaign.Id);
                mod.Check();
                Changed.Raise(new Change<string>(ModdedRun.RootDirectory, Directory));
                mod.Check();
            }
            catch { Restore(); throw; }
        }

        /// <summary>Close at the main menu. In play the slot stays isolated until the main menu returns.</summary>
        public void Dispose()
        {
            if (!IsActive) return;
            GameThread.Require();
            if (switching) throw new InvalidOperationException("A profile transition is in progress.");
            lease.Dispose();
        }

        private void Release()
        {
            // An unloaded controller must never redirect a running mission's next save to solo.
            if (IsActive && !switching && !World.IsLoaded && GameMenus.Kind == MenuKind.Main) Restore();
        }

        internal static void ReturnToMenu()
        {
            if (!switching) Current?.Restore();
        }

        private void Restore()
        {
            switching = true;
            try
            {
                Equipment.Flush();
                Equipment.OnCampaign(null);
                try
                {
                    GalaxyMapManager.hasBoardedDungeon = false;
                    GalaxyProcessor.universeMapManager?.Clear();
                    GalaxyProcessor.universeMapManager = null;
                    StarField.ClearOnMapChange();
                    LogManager.DeInitManager();
                }
                finally
                {
                    root.Dispose();
                    Current = null;
                    lease?.Dispose();
                    foreach (var entry in previous) entry.Key.SetValue(null, entry.Value);
                    AccessTools.PropertySetter(typeof(GalaxySaveFile), "CurrentGalaxyID").Invoke(null, new object[] { galaxy });
                    GlobalSettings.DiscoveredUpgrades = known;
                    GlobalSettings.DiscoveredUpgrades_Exploring = exploring;
                    GlobalSettings.LogFilesAlreadyViewed = viewed;
                    GlobalSettings.BestDaysSurvived = bestDays;
                    GlobalSettings.UniverseDaysSurvived = universeDays;
                    GlobalSettings.GameStateIsLoaded = loaded;
                    GlobalSettings.CommandeeringShip = commandeering;
                    GalaxyMapManager.PreserveData = preserve;
                    DroneNameGenerator.Reset();
                    CommandHelper.ReloadAliasFile(false);
                    Api.RefreshCampaign();
                    Equipment.OnCampaign(Campaign.Id);
                    Changed.Raise(new Change<string>(Directory, ModdedRun.ProfileDirectory));
                }
            }
            finally { switching = false; }
        }
    }

    // On resume the universe processor can load the cached map without ever
    // creating a temporary game state. The boarding panel then wakes before the
    // map reads the saved player. Its image lookup would create a default player
    // and overwrite the saved hull. UpdateData refreshes it after the map loads.
    [HarmonyPatch(typeof(BoardingConfigShipPanel), "RefreshShipImage")]
    internal static class ProfileShipImagePatch
    {
        private static bool Prefix() => SessionProfile.Current == null || GlobalSettings.GameStateIsLoaded;
    }

    [HarmonyPatch(typeof(MainMenu), "Initialize")]
    internal static class SessionProfilePatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix() => SessionProfile.ReturnToMenu();
    }
}
