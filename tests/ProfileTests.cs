using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using DuskersAPI;
using UnityEngine;

// Simulate game file caches and the patch installation boundary. The game and
// Steam client are not loaded by the portable tests.
enum GameModeEnum { Normal, WeeklyChallenge, DailyChallenge }
class GameSaveFile
{
    public static GameSaveFile Instance;
    public GameModeEnum CurrentMode;
}
class UniverseSaveFile
{
    public static UniverseSaveFile Instance;
    public readonly System.Collections.Generic.Dictionary<string, string> Data = new();
    public void SaveSetting(string key, string value) => Data[key] = value;
    public string GetSetting(string key, string missing) => Data.TryGetValue(key, out var value) ? value : missing;
}
static class GalaxySaveFile
{
    private static object _settingFileInstance;
    public static void Set(object instance) => _settingFileInstance = instance;
}
static class ConfigFile
{
    private static object _configFile;
    public static void Set(object instance) => _configFile = instance;
}
static class GameFileHelper
{
    public static string Root;
    public static string GetBaseGameFileLocation() =>
        RunProtection.Installed ? ModdedRun.RequireProfile() : Root;
}

static class RunProtection
{
    public static bool Installed;
    public static bool Fail;
    public static void Install()
    {
        if (ModdedRun.IsActive) throw new Exception("Profile published before protection was ready");
        if (Installed) throw new Exception("Protection installed twice");
        Installed = true;
        if (Fail) throw new MissingMethodException();
    }
}

static class TestStats
{
    public static void GetStat() { }
    public static void DownloadLeaderboardEntries() { }
    public static void UploadLeaderboardScore() { }
    public static void AttachLeaderboardUGC() { }
    public static void SetAchievement() { }
    public static void ClearAchievement() { }
    public static void IndicateAchievementProgress() { }
    public static void SetStat(int value) { }
    public static void SetStat(float value) { }
    public static void UpdateAvgRateStat() { }
    public static void ResetAllStats() { }
    public static void StoreStats() { }
}

static class ProfileTests
{
    static void Invoke(Plugin plugin, string message) =>
        typeof(Plugin).GetMethod(message, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(plugin, null);

    static void RejectActivation()
    {
        var plugin = new Plugin();
        Invoke(plugin, "Awake");
        // Duskers opens its settings before Unity can process a quit request.
        try
        {
            GameFileHelper.GetBaseGameFileLocation();
            throw new Exception("Vanilla path exposed during failed startup");
        }
        catch (InvalidOperationException) { }
        Invoke(plugin, "Start");
        if (!plugin.Logger.Fatal || !Application.QuitRequested || ModdedRun.IsActive)
            throw new Exception("Continued startup without profile protection");
        Invoke(plugin, "OnDestroy");
        // The next test simulates a fresh process.
        RunProtection.Installed = false;
        Application.QuitRequested = false;
    }

    public static void Run()
    {
        var methods = SteamWrites.Find(typeof(TestStats)).Select(m => m.Name).ToArray();
        if (methods.Length != 10 || methods.Count(m => m == "SetStat") != 2 ||
            !methods.Contains("UploadLeaderboardScore") || methods.Contains("GetStat") ||
            methods.Contains("DownloadLeaderboardEntries"))
            throw new Exception("Incorrect Steam write targets");

        var scratch = Directory.CreateTempSubdirectory("DuskersAPI-");
        try
        {
            string original = GameFileHelper.Root = scratch.CreateSubdirectory("Duskers").FullName;
            string save = Path.Combine(original, "gamesave.txt");
            File.WriteAllText(save, "vanilla");
            GameSaveFile.Instance = new GameSaveFile();
            RejectActivation();
            GameSaveFile.Instance = null;
            UniverseSaveFile.Instance = new UniverseSaveFile();
            RejectActivation();
            UniverseSaveFile.Instance = null;
            GalaxySaveFile.Set(new object());
            RejectActivation();
            GalaxySaveFile.Set(null);
            ConfigFile.Set(new object());
            RejectActivation();
            ConfigFile.Set(null);

            // A file occupying the profile path prevents directory creation.
            File.WriteAllText(original + "-Modded", "blocked");
            RejectActivation();
            File.Delete(original + "-Modded");
            RunProtection.Fail = true;
            RejectActivation();

            RunProtection.Fail = false;
            var root = original + "-Modded";
            Directory.CreateDirectory(root);
            // Upgrading from 1.x must ignore even a valid queued restore.
            string backups = root + "-Backups";
            const string dated = "20000101-000000-00000000";
            string oldSave = Path.Combine(Directory.CreateDirectory(Path.Combine(backups, dated)).FullName, "gamesave.txt");
            string marker = Path.Combine(backups, "restore.txt");
            File.WriteAllText(oldSave, "previous campaign");
            File.WriteAllText(marker, dated);
            var manifest = Path.Combine(root, ProfileMods.FileName);
            var metadata = typeof(Plugin).GetCustomAttribute<BepInPlugin>();
            if (metadata.GUID != Plugin.PluginId || metadata.Version.ToString() != Api.Version.ToString(3) ||
                !Api.IsCompatible(new Version(1, 0, 0)))
                throw new Exception("The BepInEx plugin and assembly must advertise the same 1.0+ release");
            var dependency = typeof(Locator).GetCustomAttribute<BepInDependency>();
            if (dependency.Id != Plugin.PluginId || dependency.MinimumVersion != new Version(1, 0, 0))
                throw new Exception("Locator must require DuskersAPI 1.0.0");
            File.WriteAllText(manifest, "DuskersAPI mods v1\n" + Plugin.PluginId + "=" + metadata.Version + "\nmissing=1.0\nend\n");
            Chainloader.PluginInfos.Add(Plugin.PluginId, new(metadata));
            var api = new Plugin();
            Invoke(api, "Awake");
            LifecycleTests.Awake();
            if (api.Logger.Fatal || !ModdedRun.IsActive || SteamWrites.Allow() ||
                ModdedRun.ProfileDirectory != null)
                throw new Exception("Loading DuskersAPI alone did not activate protection in Awake");
            ModdedRun.Enable();
            try
            {
                GameFileHelper.GetBaseGameFileLocation();
                throw new Exception("Opened the campaign with only a partial list of plugins");
            }
            catch (InvalidOperationException) { }
            Chainloader.PluginInfos.Add("late", new(new BepInPlugin("late", "Late plugin", "1.0")));
            Chainloader.Finish();
            // Native file access can precede Unity Start.
            if (GameFileHelper.GetBaseGameFileLocation() != root || !File.ReadAllText(manifest).Contains("late=1.0") ||
                Directory.GetFileSystemEntries(backups).Length != 2 || File.ReadAllText(marker) != dated ||
                File.ReadAllText(oldSave) != "previous campaign" || File.Exists(Path.Combine(root, "gamesave.txt")))
                throw new Exception("Plugin list was not updated or a legacy backup was used");
            if (api.Logger.Warning == null || !api.Logger.Warning.Contains("missing 1.0"))
                throw new Exception("Missing plugin did not warn before opening the profile");
            Invoke(api, "Start");
            LifecycleTests.Start();
            StorageTests.Run(root);
            MultiplayerTests.Profiles(root);
            if (Application.QuitRequested) throw new Exception("Exited after checking the plugin list");
            // Older plugins may still call Enable after DuskersAPI has loaded.
            ModdedRun.Enable();
            Invoke(api, "OnDestroy");
            LifecycleTests.Shutdown();
            if (!RunProtection.Installed || SteamWrites.Allow() ||
                GameFileHelper.GetBaseGameFileLocation() != original + "-Modded")
                throw new Exception("Protection was reinstalled or removed during shutdown");
            string moddedSave = Path.Combine(ModdedRun.ProfileDirectory, "gamesave.txt");
            if (File.Exists(moddedSave)) throw new Exception("Copied a vanilla save into the modded profile");
            File.WriteAllText(moddedSave, "modded");
            if (File.ReadAllText(save) != "vanilla") throw new Exception("Overwrote vanilla save");
        }
        finally { scratch.Delete(true); }
        Console.WriteLine("Profile and Steam write checks passed.");
    }
}
