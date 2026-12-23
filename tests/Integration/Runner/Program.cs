using System.Diagnostics;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Never run the original executable or load the player's plugin directory.
// Only the COPY gets a fixed profile path, independent of DuskersAPI startup.
static string Metadata(string key) => Path.GetFullPath(Assembly.GetExecutingAssembly()
    .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value!);

string game = Metadata("Game");
string parent = Path.Combine(Metadata("Root"), "obj", "validation");
string scratch = Path.Combine(parent, Guid.NewGuid().ToString("N")[..10]);
string copy = Path.Combine(scratch, "game");
string vanilla = Path.Combine(scratch, "Duskers");
string sentinel = Path.Combine(vanilla, "gamesave.txt");
string plugins = Path.Combine(copy, "BepInEx", "plugins");
string log = Path.Combine(copy, "BepInEx", "LogOutput.log");
string report = Path.Combine(copy, "probe.log");
bool blocked = args.Contains("--blocked");
bool apiOnly = args.Contains("--api-only") || blocked;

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
    Directory.CreateDirectory(plugins);
    Copy("Duskers_Data");
    Copy(Path.Combine("BepInEx", "core"));
    string config = Path.Combine(copy, "BepInEx", "config");
    Directory.CreateDirectory(config);
    File.WriteAllText(Path.Combine(config, "BepInEx.cfg"),
        "[Preloader.Entrypoint]\nAssembly = UnityEngine.dll\nType = MonoBehaviour\nMethod = .cctor\n");
    if (OperatingSystem.IsWindows())
    {
        Copy("Duskers.exe");
        Copy("winhttp.dll");
        Copy("doorstop_config.ini");
    }
    else
    {
        Copy("run_bepinex.sh");
        Copy("doorstop_libs");
        Copy(File.Exists(Path.Combine(game, "Duskers.x86_64")) ? "Duskers.x86_64" : "Duskers.x86");
    }

    string assembly = Path.Combine(copy, "Duskers_Data", "Managed", "Assembly-CSharp.dll");
    using (var module = ModuleDefinition.ReadModule(assembly, new ReaderParameters { InMemory = true }))
    {
        var method = module.GetType("GameFileHelper").Methods.Single(m => m.Name == "GetBaseGameFileLocation");
        method.Body = new Mono.Cecil.Cil.MethodBody(method);
        var il = method.Body.GetILProcessor();
        il.Emit(OpCodes.Ldstr, vanilla);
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
            body.Instructions[0].Operand as string != vanilla || body.Instructions[1].OpCode != OpCodes.Ret)
            throw new IOException("Could not verify the disposable game path.");
    }
    if (blocked) File.WriteAllText(vanilla + "-Modded", "blocked");
    foreach (string name in apiOnly ? new[] { "DuskersAPI.dll" } : new[] { "Probe.dll", "DuskersAPI.dll" })
        File.Copy(Path.Combine(AppContext.BaseDirectory, "validation", name), Path.Combine(plugins, name));
    if (!args.Contains("--no-patcher"))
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
    var start = new ProcessStartInfo
    {
        FileName = Path.Combine(copy, OperatingSystem.IsWindows() ? "Duskers.exe" : "run_bepinex.sh"),
        WorkingDirectory = copy,
        Arguments = "-batchmode " + (args.Contains("--graphics") ? "" : "-nographics ") +
            "-silent-crashes -logFile unity.log",
        UseShellExecute = false,
        CreateNoWindow = true,
        WindowStyle = ProcessWindowStyle.Hidden
    };
    start.Environment["DUSKERS_API_TRACE_PATCHES"] = "1";
    var clock = Stopwatch.StartNew();
    using var process = Process.Start(start)!;
    while (!process.WaitForExit(500))
    {
        if (clock.Elapsed.TotalSeconds < 90 && !Directory.EnumerateDirectories(copy, "20??-??-??_*").Any()) continue;
        process.Kill(true);
        process.WaitForExit();
        if (clock.Elapsed.TotalSeconds < 90) throw new Exception("Unity crash report in test directory.");
        throw new TimeoutException("Test exceeded 90 seconds.");
    }
    if (File.ReadAllText(sentinel) != "vanilla-sentinel" || Directory.GetFileSystemEntries(vanilla).Length != 1)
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
    if (apiOnly) Run(blocked ? "blocked" : "api-only");
    else if (args.Contains("--profiles"))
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
    else if (args.Contains("--campaign-only") || args.Contains("--examples"))
    {
        string supplier = Path.Combine(plugins, "Supplier.dll");
        string removed = Path.Combine(scratch, "Supplier.disabled");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "validation", "Supplier.dll"), supplier);
        if (args.Contains("--examples")) StarterProjects.Generate(Metadata("Root"), game, scratch, plugins);
        Run(args.Contains("--allocations") ? "campaign-allocations" : args.Contains("--examples") ? "campaign-examples" :
            args.Contains("--assets") ? "campaign-assets" : args.Contains("--views") ? "campaign-views" :
            args.Contains("--screens") ? "campaign-screens" : args.Contains("--records") ? "campaign-records" :
            args.Contains("--story") ? "campaign-story" : args.Contains("--takeover") ? "campaign-takeover" :
            args.Contains("--boarding") ? "campaign-boarding" : args.Contains("--maps") ? "campaign-maps" :
            args.Contains("--progression") ? "campaign-progress" : args.Contains("--trade") ? "campaign-trade" :
            args.Contains("--abilities") ? "campaign-abilities" : args.Contains("--drops") ? "campaign-drops" :
            args.Contains("--systems") ? "campaign-systems-" +
            (args.Contains("--overload") ? "overload" : args.Contains("--collector") ? "collector" :
             args.Contains("--soder") ? "soder" : "cannon") :
            args.Contains("--travel") ? "campaign-travel" : args.Contains("--board") ? "campaign-board" :
            args.Contains("--generated") ? "campaign-generated" : "campaign");
        if (args.Contains("--progression")) Run("campaign-progress-reload");
        if (args.Contains("--maps")) Run("campaign-maps-reload");
        if (args.Contains("--story")) Run("campaign-story-reload");
        if (args.Contains("--records")) Run("campaign-records-reload");
        if (args.Contains("--restore-campaign"))
        {
            File.Move(supplier, removed);
            Run("campaign-missing");
            File.Move(removed, supplier);
            Run("campaign-restored");
        }
    }
    else Run("tutorial");
    if (!apiOnly && !args.Contains("--tutorial-only") && !args.Contains("--campaign-only") &&
        !args.Contains("--profiles") && !args.Contains("--examples"))
    {
        string manifest = Path.Combine(vanilla + "-Modded", "DuskersAPI.mods");
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("end", "removed.plugin=1.0\nend"));
        Run("reload");
        Run("restore");
    }
}
catch
{
    foreach (var file in new[] { report, log, Path.Combine(copy, "unity.log") })
        if (File.Exists(file)) Console.Error.WriteLine(string.Join(Environment.NewLine, File.ReadLines(file).TakeLast(20)));
    throw;
}
if (!args.Contains("--keep") && Path.GetDirectoryName(Path.GetFullPath(scratch)) == parent &&
    !File.GetAttributes(scratch).HasFlag(FileAttributes.ReparsePoint))
    Directory.Delete(scratch, true);
