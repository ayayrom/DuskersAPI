using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DuskersAPI;
using UnityEngine;

// Simulate game file caches and the patch installation boundary. The game and
// Steam client are not loaded by the portable tests.
static class GameSaveFile { public static object Instance; }
static class UniverseSaveFile { public static object Instance; }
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
            GameSaveFile.Instance = new object();
            RejectActivation();
            GameSaveFile.Instance = null;
            UniverseSaveFile.Instance = new object();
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
            var api = new Plugin();
            Invoke(api, "Awake");
            if (api.Logger.Fatal || !ModdedRun.IsActive || SteamWrites.Allow() ||
                ModdedRun.ProfileDirectory != original + "-Modded")
                throw new Exception("Loading DuskersAPI alone did not activate protection in Awake");
            Invoke(api, "Start");
            if (Application.QuitRequested) throw new Exception("Exited a protected session");
            // Older plugins may still call Enable after DuskersAPI has loaded.
            ModdedRun.Enable();
            Invoke(api, "OnDestroy");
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
