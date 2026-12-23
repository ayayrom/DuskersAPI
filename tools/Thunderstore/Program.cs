using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

string root = Directory.GetCurrentDirectory();
if (!File.Exists(Path.Combine(root, "DuskersAPI.csproj")))
    throw new DirectoryNotFoundException("Run from the DuskersAPI repository root.");

if (args is ["--self-test"])
{
    PackageTests.Run(root);
    return 0;
}
if (args is not ["--team", var team, "--loader", var path])
{
    Console.WriteLine("Use --team Local --loader <official x86 BepInEx 5.4.23.6 zip> or --self-test.");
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

foreach (string name in Package.Names.Skip(1))
{
    string project = name == "DuskersAPI" ? "DuskersAPI.csproj" : Path.Combine("examples", name);
    var command = new ProcessStartInfo("dotnet")
    {
        UseShellExecute = false, CreateNoWindow = true,
        ArgumentList = { "build", project, "-c", "Release", "--nologo", "-v", "quiet", "-p:InstallMod=false" }
    };
    command.Environment.Remove("DUSKERS_API_PATH");
    if (name != "DuskersAPI") command.ArgumentList.Add("-p:DuskersApiPath=" + PackageSet.PluginPath(root, "DuskersAPI"));
    using var build = Process.Start(command)!;
    await build.WaitForExitAsync();
    if (build.ExitCode != 0) return build.ExitCode;
}
var packages = PackageSet.Create(root, team);
string output = Directory.CreateDirectory(PackageSet.Output(root)).FullName;
foreach (var package in packages) package.Write(output);
File.WriteAllText(Path.Combine(output, "team.txt"), team);
return 0;

static class PackageTests
{
    internal static void Run(string root)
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
