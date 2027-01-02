using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;

static partial class PackageTests
{
    private static void CheckEntrypoint(ZipArchive zip, Package package)
    {
        if (package.Name is not ("DuskersAPI" or "DuskersLoader")) return;
        var config = zip.GetEntry("BepInEx/config/BepInEx.cfg")
            ?? throw new InvalidDataException("Missing BepInEx.cfg in " + package.FileName);
        using var reader = new StreamReader(config.Open());
        if (reader.ReadToEnd() != "[Preloader.Entrypoint]\nAssembly = UnityEngine.dll\nType = MonoBehaviour\nMethod = .cctor\n")
            throw new InvalidDataException("Incorrect BepInEx entry point in " + package.FileName);
    }

    // The package fixtures use 1.2.3, but the published guides must name this build.
    private static void CheckReleaseGuides(string root)
    {
        var project = XDocument.Load(Path.Combine(root, "build", "DuskersAPI.Version.props"));
        string version = project.Root!.Elements("PropertyGroup").Elements("Version").Single().Value.Trim();
        string archive = $"`DuskersAPI-{version}.zip`";
        foreach (var target in ReleaseTarget.All)
        {
            string guide = File.ReadAllText(Path.Combine(root, target.Guide));
            if (!guide.Contains(archive, StringComparison.Ordinal))
                throw new InvalidDataException($"{target.Guide} must name {archive}.");
        }
        Console.WriteLine($"All platform guides reference {archive}.");
    }

    // Evaluate the props shipped to mod authors with empty placeholder files.
    // No Unity or game binaries are needed in CI.
    private static async Task TestGameLayouts(string scratch, string staging, Func<string[], Task> dotnet)
    {
        using var zip = ZipFile.OpenRead(Path.Combine(staging, "DuskersAPI.Templates.1.2.3.nupkg"));
        var sample = Directory.CreateDirectory(Path.Combine(scratch, "starter")).FullName;
        foreach (var name in new[] { "Duskers.Game.props", "Duskers.Mod.props" })
            zip.GetEntry("content/Locator/" + name)!.ExtractToFile(Path.Combine(sample, name));
        // Reproduce the inherited Version that the release job supplies to MSBuild.
        // The projects must keep the versions declared to BepInEx.
        File.WriteAllText(Path.Combine(sample, "Directory.Build.props"),
            "<Project><PropertyGroup><Version>9.8.7</Version></PropertyGroup></Project>");
        foreach (var name in Package.Names.Skip(2))
        {
            string project = Path.Combine(sample, name + ".csproj");
            zip.GetEntry($"content/{name}/{name}.csproj")!.ExtractToFile(project);
            string result = Path.Combine(sample, name + ".txt");
            await dotnet(["msbuild", project, "-nologo", "-getProperty:Version", "-getResultOutputFile:" + result]);
            if (File.ReadAllText(result).Trim() != "1.0.0")
                throw new Exception(name + " inherited the API version.");
        }
        foreach (string data in new[] { "Duskers_Data", "Duskers_linux_Data", "Duskers_mac.app/Contents/Resources/Data" })
        {
            var game = Path.Combine(scratch, "game " + data.Split('/')[0]);
            var core = Directory.CreateDirectory(Path.Combine(game, "BepInEx", "core")).FullName;
            var managed = Directory.CreateDirectory(Path.Combine(game, data, "Managed")).FullName;
            if (data.Contains(".app/"))
                Directory.CreateDirectory(Path.Combine(game, "Duskers_mac.app", "Contents", "Data", "Managed", "etc"));
            foreach (string file in new[] { "BepInEx.dll", "0Harmony.dll" })
                File.WriteAllText(Path.Combine(core, file), "");
            foreach (string file in new[] { "UnityEngine.dll", "Assembly-CSharp.dll" })
                File.WriteAllText(Path.Combine(managed, file), "");
            await dotnet(["msbuild", Path.Combine(sample, "Locator.csproj"), "-nologo",
                "-target:CheckGamePath", "-p:GameDir=" + game]);
            Console.WriteLine($"Template located {data}/Managed.");
        }
    }

    private static void TestUpgradeTimes(string scratch)
    {
        const string plugin = "BepInEx/plugins/DuskersAPI/DuskersAPI.dll";
        const string patcher = "BepInEx/patchers/DuskersAPI/DuskersAPI.Profiles.dll";
        string output = Directory.CreateDirectory(Path.Combine(scratch, "updates")).FullName;

        DateTime[] Install(string version, byte build)
        {
            var package = new Package(null, "DuskersAPI", version, "Upgrade test", "Install both DLLs.", []);
            package.Add(plugin, [1, build]);
            package.Add(patcher, [2, build]);
            package.Write(output);
            string path = Path.Combine(output, package.FileName);
            byte[] first = File.ReadAllBytes(path);
            package.Write(output);
            if (!File.ReadAllBytes(path).SequenceEqual(first))
                throw new Exception("Packaging the same DLLs twice changed the ZIP.");

            string game = Path.Combine(output, version);
            package.ReadBack(path, game);
            using var zip = ZipFile.OpenRead(path);
            var times = new List<DateTime>();
            foreach (var name in new[] { plugin, patcher })
            {
                var stamp = zip.GetEntry(name)!.LastWriteTime;
                if (stamp.DateTime == new DateTime(2000, 1, 1) ||
                    File.GetLastWriteTimeUtc(Path.Combine(game, name)) != stamp.UtcDateTime)
                    throw new Exception("Missing or discarded DLL timestamp for " + name);
                times.Add(stamp.UtcDateTime);
            }
            return times.ToArray();
        }

        var before = Install("1.2.3", 3);
        var after = Install("1.2.4", 4);
        if (before[0] == after[0] || before[1] == after[1])
            throw new Exception("BepInEx could reuse metadata for a replaced DLL.");
        Console.WriteLine("Reproducible ZIPs and extracted plugin and patcher upgrade times passed.");
    }

    private static void TestDistribution(string root, string scratch, string staging)
    {
        const string Checksums = "SHA256SUMS.txt";
        TestUpgradeTimes(scratch);
        var packages = PackageSet.Create(root, null, test: true);
        Distribution.CheckGuide("Install `DuskersAPI-1.2.3.zip` and `Locator-1.0.0.zip`.", packages);
        Reject(() => Distribution.CheckGuide("Open `Locator-1.2.3.zip`.", packages));
        var distribution = new Distribution(scratch, packages, ReleaseTarget.Windows);
        string output = distribution.Output;
        string game = Directory.CreateDirectory(Path.Combine(scratch, "manual")).FullName;
        string templates = Path.Combine(staging, "DuskersAPI.Templates.1.2.3.nupkg");
        foreach (string guide in new[] { "INSTALL.md", "CHANGELOG.md" })
            File.Copy(Path.Combine(root, guide), Path.Combine(scratch, guide));
        File.WriteAllText(Path.Combine(staging, "unrelated.dll"), "never include");
        distribution.Write(staging);

        var sums = File.ReadAllLines(Path.Combine(output, Checksums));
        if (sums.Length != 8 || Directory.GetFiles(output).Length != 9 ||
            File.Exists(Path.Combine(output, "unrelated.dll")) ||
            !File.Exists(Path.Combine(output, "DuskersLoader-5.4.23.6-win-x86.zip")) ||
            !File.Exists(Path.Combine(output, "DuskersAPI-1.2.3.zip")))
            throw new Exception("Unexpected release contents.");
        foreach (var name in Directory.GetFiles(output).Select(Path.GetFileName).Where(file => file != Checksums))
        {
            var digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(output, name!)))).ToLowerInvariant();
            if (!sums.Contains(digest + "  " + name)) throw new Exception("Incorrect checksum for " + name);
        }
        foreach (var package in packages)
        {
            string path = Path.Combine(output, package.FileName);
            package.ReadBack(path, game);
            using var zip = ZipFile.OpenRead(path);
            CheckEntrypoint(zip, package);
            if (zip.GetEntry(package.Name + ".md") == null || zip.GetEntry("manifest.json") != null ||
                zip.GetEntry("icon.png") != null || zip.GetEntry("README.md") != null)
                throw new Exception("Wrong manual ZIP layout: " + package.Name);
        }
        if (Directory.GetFiles(Path.Combine(game, "BepInEx"), "*.dll", SearchOption.AllDirectories).Length != 5)
            throw new Exception("Incomplete manual install.");
        TestPlatforms(root, scratch, distribution, templates);
        using (var zip = ZipFile.Open(templates, ZipArchiveMode.Update))
            zip.GetEntry("content/Locator/Locator.cs")!.Delete();
        Reject(() => Distribution.CheckTemplates(templates));
        File.Copy(Path.Combine(output, Path.GetFileName(templates)), templates, true);
        using (var zip = ZipFile.Open(templates, ZipArchiveMode.Update))
            zip.CreateEntry("content/Locator/unexpected.DLL");
        Reject(() => Distribution.CheckTemplates(templates));
        File.AppendAllText(Path.Combine(output, "INSTALL.md"), "corrupt");
        Reject(distribution.Verify);
        Console.WriteLine("Manual release ZIPs, template package and checksums passed.");
    }

    private static void TestPlatforms(string root, string scratch, Distribution windows, string templates)
    {
        var builds = new List<Distribution> { windows };
        Directory.CreateDirectory(Path.Combine(scratch, "docs"));
        var targets = new[]
        {
            (ReleaseTarget.Linux, new[] { "linux-x64", "linux-x86" }),
            (ReleaseTarget.Mac, new[] { "macos-universal" }),
            (ReleaseTarget.Proton, new[] { "win-x86" })
        };
        foreach (var (target, loaders) in targets)
        {
            string folder = Directory.CreateDirectory(Path.Combine(scratch, target.Name)).FullName;
            File.Copy(templates, Path.Combine(folder, Path.GetFileName(templates)));
            File.Copy(Path.Combine(root, target.Guide), Path.Combine(scratch, target.Guide));
            var packages = PackageSet.Create(root, null, test: true, target: target);
            var build = new Distribution(scratch, packages, target);
            build.Write(folder);
            builds.Add(build);
            var expected = loaders.Select(abi => $"DuskersLoader-5.4.23.6-{abi}.zip");
            if (!packages.Where(p => p.NativeLoader != null).Select(p => p.FileName).SequenceEqual(expected) ||
                File.ReadAllText(Path.Combine(build.Output, "INSTALL.md")) != File.ReadAllText(Path.Combine(root, target.Guide)))
                throw new Exception("Incorrect loaders or guide for " + target.Name);
            foreach (var loader in target.Loaders)
            {
                var game = Path.Combine(folder, "clean game " + loader.Platform);
                PackageSet.Install(packages, build.Output, game, loader);
                if (File.ReadAllText(Path.Combine(game, loader.Library)) != loader.Platform ||
                    File.Exists(Path.Combine(game, "run_bepinex.sh")) != (loader != Loader.Windows) ||
                    File.Exists(Path.Combine(game, "winhttp.dll")) != (loader == Loader.Windows) ||
                    !File.Exists(Path.Combine(game, "BepInEx", "patchers", "DuskersAPI", "DuskersAPI.Profiles.dll")))
                    throw new Exception("Wrong loader or game files for " + loader.Platform);
                if (!OperatingSystem.IsWindows() && loader != Loader.Windows &&
                    !File.GetUnixFileMode(Path.Combine(game, "run_bepinex.sh")).HasFlag(UnixFileMode.UserExecute))
                    throw new Exception("The Unix launch script must be executable.");
            }
            Reject(() => PackageSet.Install(packages, build.Output, folder, target == ReleaseTarget.Mac ? Loader.Windows : Loader.Mac));
        }
        Distribution.BundleAll(scratch, builds);
        string output = Path.Combine(scratch, "bin", "Release", "Platforms", "1.2.3");
        var sums = File.ReadAllLines(Path.Combine(output, "SHA256SUMS.txt"));
        if (sums.Length != 4) throw new Exception("Expected four platform archives.");
        foreach (var target in ReleaseTarget.All)
        {
            string name = $"DuskersAPI-1.2.3-{target.Name}.zip";
            string path = Path.Combine(output, name);
            var digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
            using var zip = ZipFile.OpenRead(path);
            if (!sums.Contains(digest + "  " + name) || zip.GetEntry("SHA256SUMS.txt") == null ||
                zip.GetEntry("DuskersAPI-1.2.3.zip") == null || zip.Entries.Count != 8 + target.Loaders.Length ||
                Package.Names.Skip(2).Any(mod => zip.GetEntry(mod + "-1.0.0.zip") == null))
                throw new Exception("Incorrect release files for " + target.Name);
        }
        Console.WriteLine("Windows, Linux x86/x64, macOS and Proton release archives passed.");
    }
}
