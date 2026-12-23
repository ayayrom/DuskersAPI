using System;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using DuskersAPI;
using UnityEngine;

[BepInPlugin(Id, "API integration probe", "1.0.0")]
[BepInDependency(Plugin.PluginId)]
public sealed partial class Probe : BaseUnityPlugin
{
    [HarmonyPatch(typeof(GameFileHelper), nameof(GameFileHelper.AliasFullPath))]
    private static class ProbePatch
    {
        private static void Postfix() { }
    }
    private const string Id = "test.duskers.integration";
    private string scenario;
    private int phase, frames, saves, loads, commands;
    private bool done;
    private string unityFailure;
    private ModStorage mission;
    private ModContext mod;
    private bool ready;
    private bool started;
    private int scenes;
    private int campaigns;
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
        if (message == "PASS" && unityFailure != null) message = "FAIL " + unityFailure;
        if (message == "PASS" && Api.Errors.Length > 0) message = "FAIL API errors " + string.Join(" / ", Api.Errors);
        Log(message);
        Application.Quit();
    }

    private void Awake()
    {
        Application.logMessageReceived += OnUnityMessage;
        scenario = File.ReadAllText(Path.Combine(Root, "scenario.txt"));
        var report = AccessTools.Field(typeof(Mission), "ReportError");
        Action<Exception> logger = (Action<Exception>)report.GetValue(null);
        logger += error => Log("API error " + error);
        report.SetValue(null, logger);
        gain = Config.Bind("Audio", "Gain", 0.25f,
            new ConfigDescription("Test gain", new AcceptableValueRange<float>(0, 1)));
        Campaign.Loaded += e => loads++;
        Campaign.Saved += e => saves++;
        mod = Mods.Register(this, "Probe", "Exercises API features", start: context => started = true);
        Api.Ready.Subscribe(mod, version => ready = true);
        Api.SceneChanged.Subscribe(mod, change => scenes++);
        Api.CampaignChanged.Subscribe(mod, change => campaigns++);
        mod.Command("apiprobe", "Integration test", "apiprobe", c => commands++);
        if (scenario == "tutorial" || scenario == "campaign-screens") HookScreens();
    }

    private void OnUnityMessage(string condition, string trace, LogType type)
    {
        if (unityFailure == null && (type == LogType.Exception || condition.StartsWith("CrashHandler.ShowDialog FATAL")))
            unityFailure = condition + Environment.NewLine + trace;
    }

    private void OnDestroy() => Application.logMessageReceived -= OnUnityMessage;

    private void Update()
    {
        if (done) return;
        if (unityFailure != null) { Finish("FAIL " + unityFailure); return; }
        try { Step(); }
        catch (Exception error) { Finish("FAIL " + error); }
    }

    private void Step()
    {
        frames++;
        if (phase == 0 && frames == 5 && MainMenu.Instance == null)
        {
            var boot = FindObjectOfType<BootScreen>();
            if (scenario == "tutorial" && boot != null) Ok(Screens.SkipBoot(), "boot");
            else if (boot != null)
                typeof(BootScreen).GetMethod("PostScreen", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(boot, null);
        }
        if (scenario.StartsWith("campaign")) { CampaignStep(); return; }
        switch (phase)
        {
            case 0:
                if (MainMenu.Instance == null || MenuPanelUI.Instance == null || frames < 80) return;
                Check(ModdedRun.IsActive && ModdedRun.ProfileDirectory.EndsWith("Duskers-Modded"), "profile");
                Check(ready && started && scenes > 0 && Api.IsReady && GameThread.IsCurrent, "startup");
                Check(Api.IsCompatible(new Version(1, 0, 0), "1.205") && Api.Supports("save-events"), "versions");
                if (scenario.StartsWith("profile-"))
                {
                    CheckProfiles();
                    Finish("PASS");
                    return;
                }
                var plugins = ModDiagnostics.Plugins();
                Check(plugins.Length == 2 && plugins[0].Id == Plugin.PluginId &&
                    plugins[0].Version.ToString() == Api.Version.ToString(3) && plugins[1].Id == Id && plugins[1].UsesApi &&
                    plugins[1].Issues.Length == 0 && plugins[1].Dependencies.Length == 1 &&
                    ModDiagnostics.Report().Contains(Id), "loader metadata");
                var method = typeof(GameFileHelper).GetMethod(nameof(GameFileHelper.AliasFullPath));
                using (mod.Patch(typeof(ProbePatch)))
                    Check(ModDiagnostics.PatchOwners(method).Length == 1, "owned patch missing");
                Check(ModDiagnostics.PatchOwners(method).Length == 0, "owned patch left installed");
                var profile = ModStorage.Open(Id, SaveScope.Profile);
                CheckContent();
                if (scenario == "restore")
                {
                    Check(ModdedRun.RestoredFrom != null && ModdedRun.PendingRestore == null, "startup restore");
                    Check(ModdedRun.Backups.Length >= 2 && ModStorage.Open(Id, SaveScope.Campaign).Read("pilot") == "Ada",
                        "restored campaign storage");
                    Finish("PASS");
                    return;
                }
                if (scenario == "reload")
                {
                    Check(gain.Value == 0.5f, "setting did not persist");
                    QueueRestore();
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
                CheckMenus();
                CheckMenu();
                profile.Write("value", "pilot");
                Check(profile.Read("value", 2, (n, s) => s + n) == "pilot1", "migration");
                Log("profile saved, native loads " + loads + ", saves " + saves);
                Check(loads > 0 && saves > 0, "native hooks");
                UniverseSaveFile.Save("UNIVERSE_SEED", 42);
                ModStorage.Open(Id, SaveScope.Campaign).Write("pilot", "Ada");
                mod.Storage(SaveScope.Campaign).Write("slot", new ContentState(mod.ContentIdFor("tool")).Serialize());
                SetupLessons();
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
                CheckLessons();
                CheckConsole();
                CheckRooms();
                CheckDoors();
                CheckDrones();
                CheckRoutes();
                ConsoleWindow3.Instance.InjectCommandText("apiprobe");
                break;
            case 3:
                if (frames < 100 || !LessonFinished() || !RoutesComplete() || !DoorsComplete()) return;
                Check(commands == 1, "native terminal call");
                Check(Terminal.Available, "terminal restored after editor input cooldown");
                CheckPauseMenu();
                Check(lessonsDone == 1, "lesson completion");
                attempt = Mission.Id;
                Ok(MissionControl.Restart(), "restart");
                break;
            case 4:
                if (frames < 120 || !World.IsLoaded || Mission.Id == attempt || ConsoleWindow3.Instance == null) return;
                Check(!mission.IsCurrent && MissionControl.Last.Outcome == MissionOutcome.Restarted,
                    "restart outcome " + MissionControl.Last.Outcome + " current " + mission.IsCurrent);
                ConsoleWindow3.Instance.InjectCommandText("apiprobe");
                break;
            case 5:
                if (frames < 45) return;
                Check(commands == 2, "command restored after restart");
                Ok(MissionControl.Abort("probe"), "abort");
                break;
            case 6:
                if (Mission.Current != null || MainMenu.Instance == null || frames < 50) return;
                Check(MissionControl.Last.Outcome == MissionOutcome.Aborted && MissionControl.Last.Reason == "probe",
                    "abort outcome");
                Check(!mission.IsCurrent, "mission storage should expire");
                CheckStale();
                Check(scenes >= 3, "only " + scenes + " scene events");
                Check(campaigns >= 2, "only " + campaigns + " campaign events");
                Finish("PASS");
                return;
        }
        Log("phase " + ++phase);
        frames = 0;
    }

    private void CheckContent()
    {
        string path = Path.Combine(Root, "content.xml");
        File.WriteAllText(path, "<content schema=\"1\"><entry id=\"tool\" charges=\"3\"/></content>");
        var tools = new ContentRegistry<Func<int>>();
        var schema = new ContentSchema().Integer("charges", 1, 5);
        var state = scenario == "tutorial" ? new ContentState(mod.ContentIdFor("tool")) :
            ContentState.Parse(mod.Storage(SaveScope.Campaign).Read("slot"));
        var tool = state.Resolve(tools, () => -1);
        Check(tool.IsMissing && tool.Value() == -1, "missing content fallback");
        using (tools.Load(mod, path, schema, row => () => row.Integer("charges")))
            Check(tool.Value() == 3 && !tool.IsMissing, "content resolution");
        Check(tool.IsMissing, "stale content");
    }
}
