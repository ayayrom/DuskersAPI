using System.Diagnostics;
using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Text.Json;

string root = Directory.GetCurrentDirectory();
if (!File.Exists(Path.Combine(root, "DuskersAPI.csproj")))
    throw new DirectoryNotFoundException("Run from the DuskersAPI repository root.");

if (args is ["--self-test"])
{
    await PackageTests.Run(root, Dotnet);
    return 0;
}
string? team = null;
string? path = null;
bool all = args is ["--release-all"];
if (args is ["--team", var nameSpace, "--loader", var localLoader])
{
    team = nameSpace;
    path = localLoader;
}
else if (args is ["--release", "--loader", var releaseLoader])
{
    path = releaseLoader;
}
else if (!all)
{
    Console.WriteLine("Use --release-all, --self-test, or --release / --team Local followed by --loader <official Windows x86 BepInEx 5.4.23.6 zip>.");
    return 2;
}

string cache = Directory.CreateDirectory(PackageSet.Cache(root)).FullName;
if (path != null)
{
    var loader = PackageSet.Verified(path, File.ReadAllBytes(path), Loader.Windows.Hash);
    var cached = Path.Combine(cache, Loader.Windows.Archive);
    if (!File.Exists(cached)) File.WriteAllBytes(cached, loader);
}

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("DuskersAPI-package-builder/1.0");
ReleaseTarget[] targets = all ? ReleaseTarget.All : [ReleaseTarget.Windows];
var loaders = targets.SelectMany(t => t.Loaders).Distinct().Select(l => (l.Archive, l.Hash, l.Url));
foreach (var (file, hash, url) in PackageSet.Sources(root).Concat(loaders))
{
    string local = Path.Combine(cache, file);
    if (File.Exists(local))
    {
        PackageSet.Verified(file, File.ReadAllBytes(local), hash);
        continue;
    }
    var bytes = await PackageDownload.Fetch(http, file, hash, url);
    File.WriteAllBytes(local, bytes);
}

static async Task Dotnet(params string[] arguments)
{
    var command = new ProcessStartInfo("dotnet")
    {
        UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
    };
    foreach (var arg in arguments) command.ArgumentList.Add(arg);
    using var build = Process.Start(command)!;
    await build.WaitForExitAsync();
    if (build.ExitCode != 0) throw new InvalidOperationException("Failed dotnet " + string.Join(" ", arguments));
}

var plugin = PackageSet.PluginPath(root, "DuskersAPI");
await Dotnet("build", "DuskersAPI.csproj", "-c", "Release", "-v", "quiet", "-p:InstallMod=false");
if (team == null)
    await Dotnet("run", "--project", "tools/ApiChecks", "-c", "Release", "--", "--assembly", plugin);
foreach (string name in Package.Names.Skip(2))
    await Dotnet("build", Path.Combine("examples", name), "-c", "Release", "-v", "quiet",
        "-p:InstallMod=false", "-p:DuskersApiPath=" + plugin);
if (team == null)
{
    var staging = Directory.CreateTempSubdirectory("DuskersAPI-release-");
    try
    {
        await Dotnet("pack", "examples/DuskersAPI.Templates.csproj", "-c", "Release", "-o", staging.FullName);
        var templates = staging.GetFiles("*.nupkg").Single();
        var builds = new List<Distribution>();
        foreach (var target in targets)
        {
            var directory = staging.CreateSubdirectory(target.Name);
            templates.CopyTo(Path.Combine(directory.FullName, templates.Name));
            var packages = PackageSet.Create(root, null, target: target);
            Distribution.CheckGuide(File.ReadAllText(Path.Combine(root, target.Guide)), packages);
            var build = new Distribution(root, packages, target);
            build.Write(directory.FullName);
            builds.Add(build);
        }
        if (all) Distribution.BundleAll(root, builds);
    }
    finally { staging.Delete(true); }
}
else
{
    string output = Directory.CreateDirectory(PackageSet.Output(root)).FullName;
    foreach (var package in PackageSet.Create(root, team)) package.Write(output);
    File.WriteAllText(Path.Combine(output, "team.txt"), team);
}
return 0;

static partial class PackageTests
{
    internal static async Task Run(string root, Func<string[], Task> dotnet)
    {
        var scratch = Directory.CreateTempSubdirectory("Duskers package ");
        try
        {
            CheckReleaseGuides(root);
            await TestDownloads();
            var packages = PackageSet.Create(root, "Local", test: true);
            if (!packages.Select(p => p.Name).SequenceEqual(Package.Names))
                throw new Exception("Unexpected package order.");
            var game = scratch.CreateSubdirectory("game").FullName;
            foreach (var package in packages)
            {
                package.Write(scratch.FullName);
                string path = Path.Combine(scratch.FullName, package.Name + ".zip");
                package.ReadBack(path, game);
                using var zip = ZipFile.OpenRead(path);
                CheckEntrypoint(zip, package);
                using var file = zip.GetEntry("manifest.json")!.Open();
                using var json = JsonDocument.Parse(file);
                var manifest = json.RootElement;
                var depends = manifest.GetProperty("dependencies").EnumerateArray().Select(x => x.GetString());
                var expected = package.Name switch
                {
                    "DuskersLoader" => Array.Empty<string>(),
                    "DuskersAPI" => new[] { "Local-DuskersLoader-5.4.2306" },
                    _ => new[] { "Local-DuskersAPI-1.2.3" }
                };
                if (manifest.GetProperty("name").GetString() != package.Name || !depends.SequenceEqual(expected) ||
                    zip.GetEntry("icon.png") == null || zip.GetEntry("README.md") == null)
                    throw new Exception("Package metadata mismatch " + package.Name);
            }
            if (Directory.GetFiles(Path.Combine(game, "BepInEx"), "*.dll", SearchOption.AllDirectories).Length != 5 ||
                !File.Exists(Path.Combine(game, "BepInEx", "patchers", "DuskersAPI", "DuskersAPI.Profiles.dll")))
                throw new Exception("Bad installation layout.");
            Reject(() => PackageSet.Create(root, "invalid-team", test: true));
            Reject(() => PackageSet.CheckVersions(new Version(1, 0, 0, 0), new Version(1, 0, 1, 0)));
            PackageSet.CheckAnyCpu(Machine.I386, CorFlags.ILOnly, "AnyCPU");
            Reject(() => PackageSet.CheckAnyCpu(Machine.Amd64, CorFlags.ILOnly, "x64"));
            Reject(() => PackageSet.CheckAnyCpu(Machine.I386, CorFlags.ILOnly | CorFlags.Requires32Bit, "x86"));
            Reject(() => PackageSet.CheckAnyCpu(Machine.I386, CorFlags.ILOnly | CorFlags.Prefers32Bit, "prefer x86"));
            Reject(() => PackageSet.CheckAnyCpu(Machine.I386, 0, "mixed"));
            string staging = scratch.CreateSubdirectory("stage").FullName;
            await dotnet(["pack", "examples/DuskersAPI.Templates.csproj",
                "-c", "Release", "-p:PackageVersion=1.2.3", "-o", staging]);
            await TestGameLayouts(scratch.FullName, staging, dotnet);
            TestDistribution(root, scratch.FullName, staging);
            Reject(() => PackageSet.Verified("loader", new byte[] { 1 }, Loader.Windows.Hash));
            Reject(() => packages[2].Add("../bad", new byte[] { 1 }));
            Reject(() => packages[2].Add("Icon.png", new byte[] { 1 }));
            string corrupt = Path.Combine(scratch.FullName, "Locator.zip");
            using (var zip = ZipFile.Open(corrupt, ZipArchiveMode.Update))
            using (var entry = zip.GetEntry("BepInEx/plugins/Locator/Locator.dll")!.Open())
                entry.WriteByte(0);
            Reject(() => packages[2].ReadBack(corrupt));
            Console.WriteLine("Package contents, dependencies, installation paths and corruption checks passed.");
        }
        finally { scratch.Delete(true); }
    }

    static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        catch (InvalidDataException) { return; }
        throw new Exception("Expected invalid package data to be rejected.");
    }
}
