using System.Diagnostics;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Never run the original executable or load the player's plugin directory.
// Only the COPY gets a fixed profile path, independent of DuskersAPI startup.
static string Metadata(string key) => Path.GetFullPath(Assembly.GetExecutingAssembly()
    .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value!);

if (args is ["--list"] or ["--help"])
{
    Console.WriteLine("Use --suite to run all scenarios, or choose one of the following.");
    foreach (var line in Scenario.Suite()) Console.WriteLine("  " + (line == "" ? "(no arguments) tutorial and reload" : line));
    Console.WriteLine("  --tutorial-only");
    Console.WriteLine("  --packages (after building local Windows x86 packages)");
    Console.WriteLine("  --release-packages (after building the manual release for your platform)");
    Console.WriteLine("Optional flags are --keep, --graphics and --proton.");
    return 0;
}

Scenario[] plans;
try { plans = Scenario.Parse(args); }
catch (ArgumentException error) { Console.Error.WriteLine(error.Message); return 2; }
string game = Metadata("Game");
string parent = Path.Combine(Metadata("Root"), "obj", "validation");
var launch = GameLaunch.Detect(game, plans[0].Proton);
var failed = new List<string>();
int index = 0;
foreach (var plan in plans)
{
    Console.WriteLine($"[{++index}/{plans.Length}] {launch.Host} {plan.Label}");
    try { Test(plan); }
    catch (Exception error)
    {
        Console.Error.WriteLine($"FAIL {plan.Label} {error}");
        failed.Add(plan.Label);
    }
}
Console.WriteLine($"{plans.Length - failed.Count}/{plans.Length} {launch.Host} scenarios passed.");
if (failed.Count != 0) Console.Error.WriteLine("Failed scenarios " + string.Join(", ", failed));
return failed.Count == 0 ? 0 : 1;

void Test(Scenario plan)
{
    string scratch = Path.Combine(parent, Guid.NewGuid().ToString("N")[..10]);
    string copy = Path.Combine(scratch, "game");
    string vanilla = Path.Combine(scratch, "Duskers");
    string sentinel = Path.Combine(vanilla, "gamesave.txt");
    string plugins = Path.Combine(copy, "BepInEx", "plugins");
    string log = Path.Combine(copy, "BepInEx", "LogOutput.log");
    string report = Path.Combine(copy, "probe.log");
    bool blocked = plan.Name == "blocked";
    bool apiOnly = plan.ApiOnly;
    bool preferences = plan.Name is "api-only" or "campaign-cooperation";
    string source = "begin=status\nvanillacheck=info\ncustom=info\nremoved=time\n";
    string modded = vanilla + "-Modded";
    string shortcuts = Path.Combine(vanilla, "alias.txt");
    string options = "UNIVERSE_ID=never-copy\nST_TTL_DAYS=8675309\nO_UI_SCALE=3\nHNT_DISABLE=True\n" +
        "DIFF_SLIME=0\nVOL_MASTER=0.7\nQ_NOISE=corrupt\n+O_CB=True\n";
    string config = "ConsoleFontSize=16\nShowFullStats=True\n";
    string board = "<board name='first'/>";
    const string drones = "# test names\nRobin\nSpindle\nFinch\n";
    Dictionary<string, string> OriginalFiles() => Directory.GetFiles(vanilla, "*", SearchOption.AllDirectories)
        .ToDictionary(path => Path.GetRelativePath(vanilla, path), File.ReadAllText);
    Dictionary<string, string> original = null!;

    void SeedPreferences()
    {
        File.WriteAllText(sentinel, options);
        File.WriteAllText(shortcuts, source);
        File.WriteAllText(Path.Combine(vanilla, "config.txt"), config);
        File.WriteAllText(Path.Combine(vanilla, "dronenames.txt"), drones);
        File.WriteAllText(Path.Combine(vanilla, "gamesave_ch_dly.txt"), "challenge-progress");
        string boards = Directory.CreateDirectory(Path.Combine(vanilla, "GameBoards")).FullName;
        File.WriteAllText(Path.Combine(boards, "Test.xml"), board);
        File.WriteAllText(Path.Combine(boards, "Private.xml"), board);
        File.WriteAllText(Path.Combine(boards, "notes.txt"), "never-copy");
        original = OriginalFiles();
    }

    void CheckPreferences(bool reload)
    {
        var settings = File.ReadAllLines(Path.Combine(modded, "gamesave.txt"));
        var cfg = File.ReadAllLines(Path.Combine(modded, "config.txt"));
        var names = File.ReadAllLines(Path.Combine(modded, "dronenames.txt"));
        string boards = Path.Combine(modded, "GameBoards");
        if (!settings.Contains("O_UI_SCALE=" + (reload ? "1" : "3")) || !settings.Contains("HNT_DISABLE=True") ||
            !settings.Contains("DIFF_SLIME=0") || !settings.Contains("VOL_MASTER=" + (reload ? "0.4" : "0.7")) ||
            settings.Any(s => s.Contains("never-copy") || s.Contains("8675309") || s.Contains("corrupt") || s == "O_CB=True") ||
            File.Exists(Path.Combine(modded, "gamesave_ch_dly.txt")) || Directory.Exists(modded + "-Backups"))
            throw new Exception("Unexpected preferences or campaign data in modded save: " + string.Join(", ", settings.Take(25)));
        if (!cfg.Contains("ConsoleFontSize=" + (plan.Patcher ? "18" : reload ? "14" : "16")) ||
            !cfg.Contains("ShowFullStats=True") || names.Count(n => n == "Robin") != 1 ||
            names.Contains("Spindle") == reload || plan.Patcher && !names.Contains("Local"))
            throw new Exception("Config or drone names lost local changes.");
        if (File.ReadAllText(Path.Combine(boards, "Test.xml")) != board ||
            File.ReadAllText(Path.Combine(boards, "Private.xml")) != (reload || plan.Patcher ? "local" : board) ||
            File.Exists(Path.Combine(boards, "notes.txt"))) throw new Exception("Custom board import failed.");
    }
    bool packaged = plan.Name == "campaign-packages";

    void Copy(string relative)
    {
        var source = Path.Combine(game, relative);
        var target = Path.Combine(copy, relative);
        if (File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Test fixture cannot include a link: " + source);
        if (Directory.Exists(source))
        {
            Directory.CreateDirectory(target);
            foreach (string child in Directory.EnumerateFileSystemEntries(source))
                Copy(Path.Combine(relative, Path.GetFileName(child)));
        }
        else File.Copy(source, target);
    }

    void Prepare()
    {
        if (Directory.Exists(scratch)) throw new IOException("Test directory already exists.");
        Directory.CreateDirectory(vanilla);
        File.WriteAllText(sentinel, "vanilla-sentinel");
        if (preferences) SeedPreferences();
        else original = OriginalFiles();
        if (plan.Name == "api-only" && plan.Patcher)
        {
            var existing = Directory.CreateDirectory(vanilla + "-Modded");
            File.WriteAllText(Path.Combine(modded, "config.txt"), "ConsoleFontSize=18\n");
            File.WriteAllText(Path.Combine(modded, "dronenames.txt"), "# existing\nRobin\nLocal\n");
            existing.CreateSubdirectory("GameBoards");
            File.WriteAllText(Path.Combine(modded, "GameBoards", "Private.xml"), "local");
            File.WriteAllText(Path.Combine(existing.FullName, "alias.txt"),
                "begin=open a1;navigate 1 2 a1; generator 2; status\ncustom=time\n");
        }
        Directory.CreateDirectory(plugins);
        // On macOS the entire app bundle, including Data, is copied as the executable below.
        if (launch.Host != GameHost.MacOS) Copy(launch.DataDirectory(game));
        if (packaged)
        {
            var (target, loader) = launch.Host switch
            {
                GameHost.MacOS => (ReleaseTarget.Mac, Loader.Mac),
                GameHost.Linux => (ReleaseTarget.Linux, launch.Executable.EndsWith(".x86_64", StringComparison.Ordinal)
                    ? Loader.Linux64 : Loader.Linux32),
                GameHost.Proton => (ReleaseTarget.Proton, Loader.Windows),
                _ => (ReleaseTarget.Windows, Loader.Windows)
            };
            if (!plan.ReleasePackages && loader != Loader.Windows)
                throw new PlatformNotSupportedException("Use --release-packages with the native Linux or macOS archives.");
            Copy(launch.Executable);
            if (loader == Loader.Windows)
            {
                using var exe = new System.Reflection.PortableExecutable.PEReader(File.OpenRead(Path.Combine(copy, launch.Executable)));
                if (exe.PEHeaders.CoffHeader.Machine != System.Reflection.PortableExecutable.Machine.I386)
                    throw new PlatformNotSupportedException("The packaged Windows loader needs the 32-bit game.");
            }
            PackageSet.InstallFixture(Metadata("Root"), copy, plan.ReleasePackages, target, loader);
            if (loader != Loader.Windows) launch.PrepareScript(copy);
        }
        else
        {
            Copy(Path.Combine("BepInEx", "core"));
            string config = Path.Combine(copy, "BepInEx", "config");
            Directory.CreateDirectory(config);
            File.WriteAllText(Path.Combine(config, "BepInEx.cfg"),
                "[Preloader.Entrypoint]\nAssembly = UnityEngine.dll\nType = MonoBehaviour\nMethod = .cctor\n");
            launch.CopyLauncher(copy, Copy);
        }
        string profilePath = launch.GamePath(vanilla);

        string assembly = Path.Combine(copy, launch.DataDirectory(copy), "Managed", "Assembly-CSharp.dll");
        using (var module = ModuleDefinition.ReadModule(assembly, new ReaderParameters { InMemory = true }))
        {
            var method = module.GetType("GameFileHelper").Methods.Single(m => m.Name == "GetBaseGameFileLocation");
            method.Body = new Mono.Cecil.Cil.MethodBody(method);
            var il = method.Body.GetILProcessor();
            il.Emit(OpCodes.Ldstr, profilePath);
            il.Emit(OpCodes.Ret);
            if (apiOnly && !blocked)
            {
                // No probe plugin. Let BepInEx's two-second disk logger run before leaving the copied boot screen.
                var boot = module.GetType("BootScreen").Methods.Single(m => m.Name == "Update");
                var quit = module.GetMemberReferences().OfType<MethodReference>().First(m =>
                    m.DeclaringType.FullName == "UnityEngine.Application" && m.Name == "Quit" && !m.HasParameters);
                var time = module.GetTypeReferences().First(t => t.FullName == "UnityEngine.Time");
                var now = new MethodReference("get_realtimeSinceStartup", module.TypeSystem.Single, time) { HasThis = false };
                var end = new FieldDefinition("isolatedTestExitTime", Mono.Cecil.FieldAttributes.Private, module.TypeSystem.Single);
                boot.DeclaringType.Fields.Add(end);
                boot.Body = new Mono.Cecil.Cil.MethodBody(boot);
                var body = boot.Body.GetILProcessor();
                var check = body.Create(OpCodes.Call, now);
                var done = body.Create(OpCodes.Ret);
                body.Emit(OpCodes.Ldarg_0);
                body.Emit(OpCodes.Ldfld, end);
                body.Emit(OpCodes.Ldc_R4, 0f);
                body.Emit(OpCodes.Bgt, check);
                body.Emit(OpCodes.Ldarg_0);
                body.Emit(OpCodes.Call, now);
                body.Emit(OpCodes.Ldc_R4, 2.5f);
                body.Emit(OpCodes.Add);
                body.Emit(OpCodes.Stfld, end);
                body.Append(check);
                body.Emit(OpCodes.Ldarg_0);
                body.Emit(OpCodes.Ldfld, end);
                body.Emit(OpCodes.Blt, done);
                body.Emit(OpCodes.Call, quit);
                body.Append(done);
            }
            module.Write(assembly);
        }
        using (var module = ModuleDefinition.ReadModule(assembly))
        {
            var body = module.GetType("GameFileHelper").Methods.Single(m => m.Name == "GetBaseGameFileLocation").Body;
            if (body.Instructions.Count != 2 || body.Instructions[0].OpCode != OpCodes.Ldstr ||
                body.Instructions[0].Operand as string != profilePath || body.Instructions[1].OpCode != OpCodes.Ret)
                throw new IOException("Could not verify the disposable game path.");
        }
        if (blocked) File.WriteAllText(vanilla + "-Modded", "blocked");
        void Install(string name) =>
            File.Copy(Path.Combine(AppContext.BaseDirectory, "validation", name), Path.Combine(plugins, name));
        if (!apiOnly) Install("Probe.dll");
        if (!packaged) Install("DuskersAPI.dll");
        if (plan.Patcher && !packaged)
        {
            var patchers = Path.Combine(copy, "BepInEx", "patchers", "DuskersAPI");
            Directory.CreateDirectory(patchers);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "validation", "DuskersAPI.Profiles.dll"),
                Path.Combine(patchers, "DuskersAPI.Profiles.dll"));
        }
    }

    void Run(string scenario)
    {
        File.WriteAllText(report, "");
        File.WriteAllText(Path.Combine(copy, "scenario.txt"), scenario);
        var start = launch.Start(copy, scratch, plan.Graphics);
        int seconds = plan.Proton ? 180 : 90;
        var clock = Stopwatch.StartNew();
        using var process = Process.Start(start)!;
        while (!process.WaitForExit(500))
        {
            if (clock.Elapsed.TotalSeconds < seconds && !Directory.EnumerateDirectories(copy, "20??-??-??_*").Any()) continue;
            process.Kill(true);
            process.WaitForExit();
            if (clock.Elapsed.TotalSeconds < seconds) throw new Exception("Unity crash report in test directory.");
            throw new TimeoutException("Test exceeded " + seconds + " seconds.");
        }
        var after = OriginalFiles();
        if (after.Count != original.Count || original.Any(pair => after.GetValueOrDefault(pair.Key) != pair.Value))
            throw new Exception("Vanilla test profile was changed.");
        if (apiOnly)
        {
            var lines = File.ReadAllLines(log);
            if (process.ExitCode != 0 || lines.Count(s => s.Contains("Loading [")) != 1 ||
                !lines.Any(s => s.Contains("Loading [DuskersAPI ")))
                throw new Exception("Expected only DuskersAPI to load.");
            if (blocked)
            {
                if (!lines.Any(s => s.Contains("Cannot safely open the modded profile")) ||
                    lines.Any(s => s.Contains("Modded profile active")) || File.ReadAllText(vanilla + "-Modded") != "blocked")
                    throw new Exception("Expected a controlled exit for a blocked modded directory.");
            }
            else
            {
                var files = vanilla + "-Modded";
                var saved = File.ReadAllLines(Path.Combine(files, "DuskersAPI.mods"));
                if (!lines.Any(s => s.Contains("Modded profile active")) || saved.Length != 3 ||
                    !saved[1].StartsWith("ayayrom.duskers.api=") || !File.Exists(Path.Combine(files, "gamesave.txt")) ||
                    lines.Any(s => s.StartsWith("[Error") || s.StartsWith("[Fatal")))
                    throw new Exception("DuskersAPI alone did not activate isolated native saves.");
            }
            Console.WriteLine(scenario + " isolated vanilla sentinel intact, API loaded alone, PASS");
            return;
        }
        string result = File.ReadAllText(report);
        if (process.ExitCode != 0 || !result.TrimEnd().EndsWith("PASS", StringComparison.Ordinal) ||
            !Directory.Exists(vanilla + "-Modded") || !File.Exists(log) ||
            File.ReadLines(log).Any(s => s.StartsWith("[Error") || s.StartsWith("[Fatal")))
            throw new Exception("Failed scenario " + scenario + " (exit " + process.ExitCode + ").");
        Console.WriteLine(scenario + " " + result.TrimEnd());
    }

    Console.WriteLine("Isolated game in " + scratch);
    try
    {
        Prepare();
        if (plan.Name == "api-only")
        {
            Run(plan.Name);
            CheckPreferences(false);
            string path = Path.Combine(modded, "alias.txt");
            var lines = File.ReadAllLines(path);
            if (!lines.Contains("begin=status") || !lines.Contains("vanillacheck=info") ||
                !lines.Contains(plan.Patcher ? "custom=time" : "custom=info") || !lines.Contains("removed=time"))
                throw new Exception("Missing vanilla alias or lost a modded override.");
            // Simulate changes in each editor between game launches.
            File.WriteAllLines(path, lines.Where(line => line != "removed=time")
                .Select(line => line == "begin=status" ? "begin=info" : line));
            source = "begin=time\nvanillacheck=status\ncustom=info\nremoved=time\nadded=info\n";
            string save = Path.Combine(modded, "gamesave.txt");
            File.WriteAllText(save, File.ReadAllText(save).Replace("O_UI_SCALE=3", "O_UI_SCALE=1"));
            string names = Path.Combine(modded, "dronenames.txt");
            File.WriteAllLines(names, File.ReadAllLines(names).Where(n => n != "Spindle"));
            File.WriteAllText(Path.Combine(modded, "GameBoards", "Private.xml"), "local");
            options = options.Replace("SCALE=3", "SCALE=2").Replace("0.7", "0.4");
            config = config.Replace("16", "14");
            board = "<board name='second'/>";
            SeedPreferences();
            Run("api-only-reload");
            CheckPreferences(true);
            lines = File.ReadAllLines(path);
            if (!lines.Contains("begin=info") || !lines.Contains("vanillacheck=status") ||
                !lines.Contains("added=info") || lines.Any(line => line.StartsWith("removed=")) ||
                lines.Count(line => line.StartsWith("vanillacheck=")) != 1)
                throw new Exception("Alias refresh lost local edits or missed upstream changes.");
        }
        else if (apiOnly) Run(plan.Name);
        else if (plan.Name == "profiles")
        {
            foreach (var name in new[] { "Supplier.dll", "Choices.dll" })
                File.Copy(Path.Combine(AppContext.BaseDirectory, "validation", name), Path.Combine(plugins, name));
            Run("profile-create");
            Run("profile-dependencies");
            Run("profile-minimal");
            Run("profile-all");
            File.WriteAllText(Path.Combine(copy, "BepInEx", "config", "DuskersAPI-profiles", "set-Clean.list"), "partial");
            Run("profile-corrupt");
        }
        else if (plan.Campaign)
        {
            string supplier = Path.Combine(plugins, "Supplier.dll");
            string removed = Path.Combine(scratch, "Supplier.disabled");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "validation", "Supplier.dll"), supplier);
            if (plan.Name == "campaign-examples") StarterProjects.Generate(Metadata("Root"), game, scratch, plugins);
            Run(plan.Name);
            if (plan.Reload) Run(plan.Name + "-reload");
            if (plan.Restore)
            {
                File.Move(supplier, removed);
                Run("campaign-missing");
                File.Move(removed, supplier);
                Run("campaign-restored");
            }
        }
        else Run("tutorial");
        if (plan.Name == "tutorial")
        {
            string manifest = Path.Combine(vanilla + "-Modded", "DuskersAPI.mods");
            File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("end", "removed.plugin=1.0\nend"));
            Run("reload");
        }
    }
    catch
    {
        foreach (var file in new[] { report, log, Path.Combine(copy, "unity.log") })
            if (File.Exists(file)) Console.Error.WriteLine(string.Join(Environment.NewLine, File.ReadLines(file).TakeLast(20)));
        throw;
    }
    if (!plan.Keep && Path.GetDirectoryName(Path.GetFullPath(scratch)) == parent &&
        !File.GetAttributes(scratch).HasFlag(FileAttributes.ReparsePoint))
        Directory.Delete(scratch, true);
}
