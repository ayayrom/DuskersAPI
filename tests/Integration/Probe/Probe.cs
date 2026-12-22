using System;
using System.IO;
using System.Reflection;
using BepInEx;
using DuskersAPI;
using UnityEngine;

[BepInPlugin(Id, "API integration probe", "1.0.0")]
[BepInDependency(Plugin.PluginId)]
public sealed partial class Probe : BaseUnityPlugin
{
    private const string Id = "test.duskers.integration";
    private string scenario;
    private int phase, frames, saves, loads, commands;
    private bool done;
    private ModStorage mission;
    private static string Root => Paths.GameRootPath;

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static void Log(string message) =>
        File.AppendAllText(Path.Combine(Root, "probe.log"), message + Environment.NewLine);

    private void Finish(string message)
    {
        done = true;
        Log(message);
        Application.Quit();
    }

    private void Awake()
    {
        scenario = File.ReadAllText(Path.Combine(Root, "scenario.txt"));
        Campaign.Loaded += e => loads++;
        Campaign.Saved += e => saves++;
        Terminal.Register(Id, "apiprobe", "Integration test", "apiprobe", c => commands++);
    }

    private void OnLevelWasLoaded(int level)
    {
        // Training can create salvage drones before initializing universe
        // settings on a first launch. Exercise a fresh disposable profile.
        if (!GlobalSettings.IsTutorial || UniverseSaveFile.Instance != null) return;
        GlobalSettings.IsTutorial = false;
        try { UniverseSaveFile.ReInitSetting(); }
        finally { GlobalSettings.IsTutorial = true; }
    }

    private void Update()
    {
        if (done) return;
        try { Step(); }
        catch (Exception error) { Finish("FAIL " + error); }
    }

    private void Step()
    {
        frames++;
        switch (phase)
        {
            case 0:
                if (frames == 5 && MainMenu.Instance == null)
                {
                    var boot = FindObjectOfType<BootScreen>();
                    if (boot != null)
                        typeof(BootScreen).GetMethod("PostScreen", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(boot, null);
                }
                if (MainMenu.Instance == null || MenuPanelUI.Instance == null || frames < 80) return;
                Check(ModdedRun.IsActive && ModdedRun.ProfileDirectory.EndsWith("Duskers-Modded"), "profile");
                var profile = ModStorage.Open(Id, SaveScope.Profile);
                if (scenario == "reload")
                {
                    Check(profile.Read("value", 2) == "pilot1", "profile migration after restart");
                    var campaign = ModStorage.Open(Id, SaveScope.Campaign);
                    Check(campaign.Read("pilot") == "Ada", "campaign data after restart");
                    UniverseSaveFile.EraseFile();
                    UniverseSaveFile.Save("UNIVERSE_SEED", 42);
                    Check(!campaign.IsCurrent && ModStorage.Open(Id, SaveScope.Campaign).Read("pilot") == null,
                        "replaying seed should start a new campaign");
                    Finish("PASS");
                    return;
                }
                profile.Write("value", "pilot");
                Check(profile.Read("value", 2, (n, s) => s + n) == "pilot1", "migration");
                Log("profile saved, native loads " + loads + ", saves " + saves);
                Check(loads > 0 && saves > 0, "native hooks");
                UniverseSaveFile.Save("UNIVERSE_SEED", 42);
                ModStorage.Open(Id, SaveScope.Campaign).Write("pilot", "Ada");
                typeof(MainMenu).GetMethod("MenuPlayTutorial", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(MainMenu.Instance, new object[] { null });
                break;
            case 1:
                if (Mission.Current == null || ConsoleWindow3.Instance == null || frames < 100) return;
                mission = ModStorage.Open(Id, SaveScope.Mission);
                mission.Write("name", "training");
                DungeonManager.Instance.StartMission(true);
                break;
            case 2:
                if (Mission.Current == null || !Mission.Current.HasStarted || frames < 400) return;
                Check(mission.Read("name") == "training" && Mission.Current.Id == mission.ScopeId, "mission");
                Check(Mission.Current.Drones.Count == 2 && Mission.Current.Rooms.Count == 5, "training snapshot");
                ConsoleWindow3.Instance.InjectCommandText("apiprobe");
                break;
            case 3:
                if (frames < 100) return;
                Check(commands == 1, "native terminal call");
                ConsoleWindow3.Instance.InjectCommandText("exit");
                break;
            case 4:
                if (frames < 80) return;
                UnityEngine.SceneManagement.SceneManager.LoadScene("MenuScene");
                break;
            case 5:
                if (Mission.Current != null || MainMenu.Instance == null || frames < 50) return;
                Check(!mission.IsCurrent, "mission storage should expire");
                Finish("PASS");
                return;
        }
        Log("phase " + ++phase);
        frames = 0;
    }
}
