using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using DuskersAPI;

// Portable campaign, using the actual plugin, example command and content logic.
// Game objects, Unity's clock, disk-backed universe settings and power are test inputs.
static class GameplayTests
{
    const string Gear = "test.gear";
    const string Scanner = Gear + ":scanner";
    private static readonly string[] Phases = { "new", "missing", "restored", "upgrade", "continue" };

    static void Check(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }

    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("Duskers portable ");
        try
        {
            var vanilla = root.CreateSubdirectory("Duskers");
            string sentinel = Path.Combine(vanilla.FullName, "gamesave.txt");
            File.WriteAllText(sentinel, "untouched");
            foreach (var phase in Phases)
            {
                // Each phase gets fresh statics, just like relaunching the game.
                var start = new ProcessStartInfo("dotnet")
                {
                    WorkingDirectory = root.FullName, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                start.ArgumentList.Add(typeof(GameplayTests).Assembly.Location);
                start.ArgumentList.Add("--play-phase");
                start.ArgumentList.Add(phase);
                using var process = Process.Start(start);
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(30000))
                {
                    process.Kill(true);
                    process.WaitForExit();
                    throw new TimeoutException(phase);
                }
                Console.Write(output.Result);
                Console.Error.Write(errors.Result);
                Check(process.ExitCode == 0 && output.Result.TrimEnd().EndsWith("Gameplay phase " + phase + " passed",
                    StringComparison.Ordinal), "Failed gameplay phase " + phase);
                Check(File.ReadAllText(sentinel) == "untouched" && vanilla.GetFileSystemInfos().Length == 1,
                    "Campaign modified the original profile");
            }
        }
        finally { root.Delete(true); }
        Console.WriteLine("Portable campaign passed across five launches on " + Environment.OSVersion.Platform);
    }

    static void Invoke(BaseUnityPlugin instance, string name) =>
        instance.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(instance, null);

    static T Load<T>(BepInPlugin metadata = null) where T : BaseUnityPlugin, new()
    {
        metadata ??= typeof(T).GetCustomAttribute<BepInPlugin>();
        Chainloader.PluginInfos.Add(metadata.GUID, new(metadata));
        return new T { Info = new(metadata) };
    }

    internal static void Play(string phase)
    {
        string root = Directory.GetCurrentDirectory();
        Check(Phases.Contains(phase) && Path.GetFileName(root).StartsWith("Duskers portable ", StringComparison.Ordinal)
            && File.ReadAllText(Path.Combine(root, "Duskers", "gamesave.txt")) == "untouched", "Invalid test directory");
        GameFileHelper.Root = Path.Combine(root, "Duskers");
        var api = Load<Plugin>();
        Invoke(api, "Awake");
        Check(ModdedRun.IsActive && ModdedRun.ProfileDirectory == null, "Protection must precede plugin discovery");
        var locator = Load<Locator>();
        Invoke(locator, "Awake");
        if (phase != "missing")
        {
            var version = phase is "upgrade" or "continue" ? "2.0" : "1.0";
            var provider = Mods.Register(Load<BaseUnityPlugin>(new BepInPlugin(Gear, "Test gear", version)));
            Equipment.Items.Register(provider, "wire", new ItemSpec("Wire"));
            Equipment.Items.Register(provider, "scanner", new ItemSpec("Scanner", ItemKind.DroneUpgrade,
                upgrade: new UpgradeSpec(capacity: 3)));
            Equipment.Recipes.Register(provider, "build", new Recipe(new[] { new Ingredient(Gear + ":wire", 2) },
                new[] { new Ingredient(Scanner) }));
        }
        Chainloader.Finish();
        Invoke(api, "Start");
        Check(Api.IsReady && !UnityEngine.Application.QuitRequested && !SteamWrites.Allow(), "Unsafe startup");
        bool changed = phase is "missing" or "upgrade";
        Check((ModdedRun.BackupDirectory != null) == changed && (ModdedRun.CompatibilityWarning != null) == changed,
            "Unexpected backup or missing warning");
        if (changed)
        {
            string reason = phase == "missing" ? "Missing test.gear 1.0" : "test.gear changed from 1.0 to 2.0";
            Check(api.Logger.Warning.Contains(reason) && api.Logger.Warning.Contains(ModdedRun.BackupDirectory) &&
                File.ReadAllText(Path.Combine(ModdedRun.BackupDirectory, ProfileMods.FileName)).Contains(Gear + "=1.0"),
                "Backup did not precede the changed mod list");
        }
        Check((ModdedRun.RestoredFrom != null) == (phase == "restored"), "Restore ran on the wrong launch");
        GameSaveFile.Instance = new GameSaveFile();
        var universe = UniverseSaveFile.Instance = new UniverseSaveFile();
        string marker = Path.Combine(ModdedRun.ProfileDirectory, "universe.txt");
        universe.SaveSetting("UNIVERSE_SEED", "53121");
        if (phase != "new") universe.SaveSetting("DUSKERSAPI_CAMPAIGN", File.ReadAllText(marker));
        Campaign.Identify(universe);
        if (phase == "new") File.WriteAllText(marker, universe.GetSetting("DUSKERSAPI_CAMPAIGN", ""));
        var save = ModStorage.Open(Plugin.PluginId, SaveScope.Campaign);
        Check(save.Read("during-removal") == null, "Restore kept edits from the missing-provider run");
        if (phase == "new") save.Write("ship", new ShipLayout().Generate(53121).ToXml());
        var layout = ShipBoard.FromXml(save.Read("ship"));
        Check(layout.Validate().Length == 0, "Invalid derelict after reload");
        Fly(api, phase, save, layout);
        if (phase == "missing")
        {
            save.Write("during-removal", "continued");
            ModdedRun.ScheduleRestore(ModdedRun.Backups.Single());
        }
        Check(Api.Errors.Length == 0, "Unhandled mod error");
        Invoke(locator, "OnDestroy");
        Invoke(api, "OnDestroy");
        Check(!Api.IsReady && Mods.Registered.Length == 0 && Terminal.Commands.Count == 0, "Incomplete shutdown");
        Console.WriteLine("Gameplay phase " + phase + " passed");
    }

    static void Fly(Plugin api, string phase, ModStorage save, ShipBoard layout)
    {
        void Tick()
        {
            UnityEngine.Time.realtimeSinceStartup += 0.25f;
            Invoke(api, "LateUpdate");
        }
        var rooms = layout.Parts.Where(p => p.Kind == BoardKind.Room).ToDictionary(p => p.Id,
            p => new Room { LabelSimple = p.Id, isPowered = false });
        var link = layout.Parts.First(p => p.Kind == BoardKind.Corridor && !p.IsAirlock);
        var origin = rooms[link.First];
        var destination = rooms[link.Second];
        var drone = new Drone { Id = 2, DroneNumber = 1, InternalID = 42, DroneName = "Ada", CurrentRoom = origin };
        var console = ConsoleWindow3.Instance = new ConsoleWindow3();
        var dungeon = DungeonManager.Instance = new DungeonManager { rooms = rooms.Values.ToArray() };
        DroneManager.Instance = new DroneManager { dronesList = new() { drone }, CurrentDrone = drone };
        int moves = 0, starts = 0, ends = 0;
        Mission.DroneRoomChanged += change => { if (change.After.RoomLabel == link.Second) moves++; };
        Mission.Started += _ => starts++;
        Mission.Unloaded += _ => ends++;
        Tick();
        var terminal = console.Providers.Single();
        Check(terminal.QueryAvailableCommands().Count == 0, "Locator was active before mission start");
        GlobalSettings.MissionStarted = true;
        Tick();
        var mission = ModStorage.Open(Plugin.PluginId, SaveScope.Mission);
        Check(mission.Read("route") == null && starts == 1, "Stale mission state");
        mission.Write("route", link.Id);
        var definition = terminal.QueryAvailableCommands().Single();
        Check(definition.CommandName == "whereis", "Expected only the mod's command");
        void Locate(string label)
        {
            int before = console.Replies.Count;
            var command = new ExecutedCommand(definition) { RawCommandLine = "whereis" };
            terminal.ExecuteCommand(command, false);
            Check(command.Handled && console.Replies.Count == before + 1 &&
                console.Replies.Last() == ("Ada " + label, ConsoleMessageType.Info), "Stale location " + label);
        }
        Locate(link.First);
        drone.CurrentRoom = null;
        Tick();
        Locate("in transit");
        drone.CurrentRoom = destination;
        Tick();
        Locate(link.Second);
        Check(moves == 1 && Mission.Current.CampaignId == save.ScopeId, "Movement event or campaign identity");

        var bag = new Loadout(new Host(save), save.Read("loadout"));
        if (phase == "new")
        {
            Check(bag.Grant(Gear + ":wire", 2).Succeeded && bag.Craft(Gear + ":build").Succeeded &&
                bag.Install(bag.First(Scanner), drone.InternalID, 0).Succeeded, "Crafting and installation");
            save.Write("scanner", bag.First(Scanner).Key);
        }
        var scanner = bag.Find(save.Read("scanner"));
        Check(scanner != null, "Lost the crafted scanner");
        int charges = phase switch { "new" => 3, "missing" or "restored" => 2, "upgrade" => 1, _ => 0 };
        Check(scanner.Charges == charges && scanner.HostId == drone.InternalID && scanner.Uses == 3 - charges &&
            scanner.IsMissing == (phase == "missing"), "Scanner state lost on launch");
        Check(!bag.Activate(scanner).Succeeded && scanner.Charges == charges, "Unpowered activation");
        destination.isPowered = true;
        Tick();
        bool allowed = phase != "missing" && charges != 0;
        Check(bag.Activate(scanner).Succeeded == allowed && scanner.Charges == charges - (allowed ? 1 : 0) &&
            (!allowed || scanner.LastMission == Mission.Id), "Scanner activation or missing provider fallback");
        dungeon.IsExiting = true;
        Tick();
        Check(console.Providers.Count == 0, "Command provider stayed attached during exit");
        DungeonManager.Instance = null;
        Tick();
        Check(!mission.IsCurrent && ends == 1 && Mission.Current == null && save.IsCurrent, "Mission cleanup");
    }

    sealed class Host(ModStorage storage) : IItemHost
    {
        public bool Current => storage.IsCurrent;
        public string MissionId => Mission.Id;
        public bool CanMount(ItemKind kind, int id, int slot) =>
            kind == ItemKind.DroneUpgrade && Mission.Current.GetDroneById(id) != null && slot == 0;
        public bool Powered(ItemKind kind, int id, int slot) =>
            CanMount(kind, id, slot) && Mission.Current.GetRoom(Mission.Current.GetDroneById(id).RoomLabel).IsPowered;
        public double Roll() => 0.5;
        public ActionResult Commit(string payload, int scrap)
        {
            Check(scrap == 0, "Unexpected scrap charge");
            storage.Write("loadout", payload);
            return ActionResult.Success;
        }
    }
}
