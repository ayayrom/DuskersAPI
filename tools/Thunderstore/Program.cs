using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

string root = Directory.GetCurrentDirectory();
if (!File.Exists(Path.Combine(root, "DuskersAPI.csproj")))
    throw new DirectoryNotFoundException("Run from the DuskersAPI repository root.");

if (args is ["--self-test"])
{
    await PackageTests.Run(root, output => Dotnet("pack", "examples/DuskersAPI.Templates.csproj",
        "-c", "Release", "-p:PackageVersion=1.2.3", "-o", output));
    return 0;
}
string? team;
string path;
if (args is ["--team", var nameSpace, "--loader", var localLoader])
{
    team = nameSpace;
    path = localLoader;
}
else if (args is ["--release", "--loader", var releaseLoader])
{
    team = null;
    path = releaseLoader;
}
else
{
    Console.WriteLine("Use --release or --team Local followed by --loader <official x86 BepInEx 5.4.23.6 zip>, or --self-test.");
    return 2;
}

string cache = Directory.CreateDirectory(PackageSet.Cache(root)).FullName;
var loader = PackageSet.Verified(path, File.ReadAllBytes(path), PackageSet.LoaderHash);
var cached = Path.Combine(cache, PackageSet.LoaderArchive);
if (!File.Exists(cached)) File.WriteAllBytes(cached, loader);
else PackageSet.Verified(cached, File.ReadAllBytes(cached), PackageSet.LoaderHash);

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("DuskersAPI-package-builder/1.0");
foreach (var (file, hash, url) in PackageSet.Sources(root))
{
    string local = Path.Combine(cache, file);
    if (File.Exists(local))
    {
        PackageSet.Verified(file, File.ReadAllBytes(local), hash);
        continue;
    }
    var bytes = PackageSet.Verified(file, await http.GetByteArrayAsync(url), hash);
    File.WriteAllBytes(local, bytes);
}

static async Task Dotnet(params string[] arguments)
{
    var command = new ProcessStartInfo("dotnet")
    {
        UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
    };
    command.Environment.Remove("DUSKERS_API_PATH");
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
var packages = PackageSet.Create(root, team);
if (team == null)
{
    var staging = Directory.CreateTempSubdirectory("DuskersAPI-release-");
    try
    {
        await Dotnet("pack", "examples/DuskersAPI.Templates.csproj", "-c", "Release", "-o", staging.FullName);
        new Distribution(root, packages).Write(staging.FullName);
    }
    finally { staging.Delete(true); }
}
else
{
    string output = Directory.CreateDirectory(PackageSet.Output(root)).FullName;
    foreach (var package in packages) package.Write(output);
    File.WriteAllText(Path.Combine(output, "team.txt"), team);
}
return 0;

static partial class PackageTests
{
    internal static async Task Run(string root, Func<string, Task> packTemplates)
    {
        var scratch = Directory.CreateTempSubdirectory("Duskers package ");
        try
        {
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
            if (Directory.GetFiles(game, "*.dll", SearchOption.AllDirectories).Length != 5 ||
                !File.Exists(Path.Combine(game, "BepInEx", "patchers", "DuskersAPI", "DuskersAPI.Profiles.dll")))
                throw new Exception("Bad installation layout.");
            Reject(() => PackageSet.Create(root, "invalid-team", test: true));
            Reject(() => PackageSet.CheckVersions(new Version(1, 0, 0, 0), new Version(1, 0, 1, 0)));
            string staging = scratch.CreateSubdirectory("stage").FullName;
            await packTemplates(staging);
            TestDistribution(root, scratch.FullName, staging);
            Reject(() => PackageSet.Verified("loader", new byte[] { 1 }, PackageSet.LoaderHash));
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
