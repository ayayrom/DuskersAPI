using System;
using System.IO;
using System.Linq;
using DuskersAPI;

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
    public static string GetBaseGameFileLocation() => Root;
}

static class RunProtection
{
    public static int Attempts;
    public static bool Fail;
    public static void Install()
    {
        if (ModdedRun.IsActive) throw new Exception("Profile published before protection was ready");
        Attempts++;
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
    static void RejectActivation()
    {
        try { ModdedRun.Enable(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Switched profiles outside safe startup");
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
            RejectActivation();
            ModdedRun.BeginStartup();
            ModdedRun.EndStartup();
            RejectActivation();
            ModdedRun.BeginStartup();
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
            if (RunProtection.Attempts != 0 || !SteamWrites.Allow())
                throw new Exception("Vanilla session changed before opt-in");

            RunProtection.Fail = true;
            try { ModdedRun.Enable(); throw new Exception("Skipped missing protection"); }
            catch (MissingMethodException) { }
            if (ModdedRun.ProfileDirectory != null || !SteamWrites.Allow())
                throw new Exception("Partial activation after patch failure");

            RunProtection.Fail = false;
            ModdedRun.Enable();
            ModdedRun.Enable();
            ModdedRun.EndStartup();
            if (RunProtection.Attempts != 2 || SteamWrites.Allow() ||
                ModdedRun.ProfileDirectory != original + "-Modded")
                throw new Exception("Protection did not persist across startup");
            string moddedSave = Path.Combine(ModdedRun.ProfileDirectory, "gamesave.txt");
            if (File.Exists(moddedSave)) throw new Exception("Copied a vanilla save into the modded profile");
            File.WriteAllText(moddedSave, "modded");
            if (File.ReadAllText(save) != "vanilla") throw new Exception("Overwrote vanilla save");
        }
        finally { scratch.Delete(true); }
        Console.WriteLine("Profile and Steam write checks passed.");
    }
}
