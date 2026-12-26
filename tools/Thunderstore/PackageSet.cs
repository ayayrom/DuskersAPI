#nullable enable
using System.IO.Compression;
using System.Reflection;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

internal static class PackageSet
{
    internal const string LoaderVersion = "5.4.23.6";
    internal static string Cache(string root) => Path.Combine(root, "obj", "package-sources");
    internal static string Output(string root) => Path.Combine(root, "bin", "Release", "Thunderstore");
    internal static string Assets(string root) => Path.Combine(root, "tools", "Thunderstore");
    internal static string PluginPath(string root, string name) => Path.Combine(
        name == "DuskersAPI" ? root : Path.Combine(root, "examples", name), "bin", "Release", "net35", name + ".dll");

    internal static byte[] Verified(string name, byte[] bytes, string hash)
    {
        if (Convert.ToHexString(SHA256.HashData(bytes)) != hash)
            throw new InvalidDataException("Unrecognized source " + name + ". Check the pinned upstream version.");
        return bytes;
    }

    internal static IEnumerable<(string file, string hash, string url)> Sources(string root)
    {
        foreach (var line in File.ReadLines(Path.Combine(Assets(root), "sources.txt")))
        {
            var parts = line.Split(' ');
            yield return (parts[0], parts[1], parts[2]);
        }
    }

    private static Version VersionOf(string path, string name)
    {
        var identity = AssemblyName.GetAssemblyName(path);
        if (identity.Name != name || identity.Version == null) throw new InvalidDataException("Wrong assembly " + name);
        using var image = new PEReader(File.OpenRead(path));
        CheckAnyCpu(image.PEHeaders.CoffHeader.Machine, image.PEHeaders.CorHeader?.Flags ?? 0, name);
        return identity.Version;
    }

    internal static void CheckAnyCpu(Machine machine, CorFlags flags, string name)
    {
        // An AnyCPU .NET Framework DLL uses the I386 header and IL-only flags.
        const CorFlags mask = CorFlags.ILOnly | CorFlags.Requires32Bit | CorFlags.Prefers32Bit;
        if (machine != Machine.I386 || (flags & mask) != CorFlags.ILOnly)
            throw new InvalidDataException($"Build {name} as AnyCPU for cross-platform packaging.");
    }

    internal static void CheckVersions(Version plugin, Version patcher)
    {
        if (plugin != patcher) throw new InvalidDataException($"DuskersAPI {plugin} and its patcher {patcher} must match.");
    }

    internal static Package[] Create(string root, string? team, bool test = false, ReleaseTarget? target = null)
    {
        target ??= ReleaseTarget.Windows;
        if (team != null && target != ReleaseTarget.Windows)
            throw new ArgumentException("Use manual release archives for non-Windows targets.");
        byte[] Icon(string name) => team == null ? Array.Empty<byte>() : File.ReadAllBytes(Path.Combine(Assets(root), "icons", name + ".png"));
        Version PluginVersion(string name)
        {
            if (!test) return VersionOf(PluginPath(root, name), name);
            return name == "DuskersAPI" ? new Version(1, 2, 3, 0) : new Version(1, 0, 0, 0);
        }
        byte[] Plugin(string name) => test ? Encoding.UTF8.GetBytes(name) : File.ReadAllBytes(PluginPath(root, name));
        var apiVersion = PluginVersion("DuskersAPI");
        string patcher = Path.Combine(root, "bin", "Release", "net35", "patchers", "DuskersAPI.Profiles.dll");
        if (!test) CheckVersions(apiVersion, VersionOf(patcher, "DuskersAPI.Profiles"));

        var loaders = target.Loaders.Select(spec => CreateLoader(root, team, spec, Icon("DuskersLoader"), test)).ToArray();

        const string install = "Close Duskers and merge the BepInEx folder into the game directory. ";
        var api = new Package(team, "DuskersAPI", apiVersion.ToString(3),
            "Shared Duskers mod API with automatic save isolation and F3 plugin management.",
            $"Requires BepInEx {LoaderVersion} for your game executable with the MonoBehaviour entry point. " +
            install + "Keep the plugin and patcher from this ZIP together. On startup press F3 to check for " +
            $"DuskersAPI {apiVersion.ToString(3)} and the modded profile.\n\n" +
            "Loading the API writes to Duskers-Modded and disables Steam leaderboard, statistics and achievement writes. " +
            "Install Locator separately to try `whereis 1 2` in a mission.",
            Icon("DuskersAPI"), loaders[0]);
        api.Add("BepInEx/plugins/DuskersAPI/DuskersAPI.dll", Plugin("DuskersAPI"));
        api.Add("BepInEx/patchers/DuskersAPI/DuskersAPI.Profiles.dll", test ? "patcher"u8.ToArray() :
            File.ReadAllBytes(patcher));

        Package Mod(string name, string description, string usage)
        {
            var package = new Package(team, name, PluginVersion(name).ToString(3), description, install +
                $"Requires DuskersAPI {apiVersion.ToString(3)}.\n\n" + usage, Icon(name), api);
            package.Add($"BepInEx/plugins/{name}/{name}.dll", Plugin(name));
            return package;
        }
        return [.. loaders, api,
            Mod("Locator", "Locate drones from the terminal.",
                "Use `whereis 1 2` during a mission, or `whereis` for the selected drone."),
            Mod("HazardWatch", "Highlight radiation in discovered rooms.",
                "Switch to the schematic and check a known radioactive room for a yellow outline and a warning."),
            Mod("HoldPosition", "Stop the selected drone with a shortcut.",
                "Select a moving drone and press Shift+F7 outside the command line to cancel its route.")
        ];
    }

    private static Package CreateLoader(string root, string? team, Loader spec, byte[] icon, bool test)
    {
        string startup = spec == Loader.Windows
            ? "Copy BepInEx, winhttp.dll, .doorstop_version and doorstop_config.ini beside Duskers.exe."
            : $"Copy BepInEx, {spec.Library}, .doorstop_version and run_bepinex.sh beside the game. " +
              "Run `chmod u+x run_bepinex.sh` and follow the Steam launch instructions in INSTALL.md.";
        var loader = new Package(team, "DuskersLoader", "5.4.2306",
            $"BepInEx {LoaderVersion} with the MonoBehaviour entry point for {spec.Description}.",
            startup + " Back up any existing loader configuration first. Install DuskersAPI separately for modded saves.\n\n" +
            $"Based on [BepInEx {LoaderVersion}](https://github.com/BepInEx/BepInEx/releases/tag/v{LoaderVersion}). " +
            "The licenses folder contains third-party notices and the [UnityDoorstop 4.6.0 source]" +
            $"(https://github.com/NeighTools/UnityDoorstop/tree/v4.6.0) for {spec.Library}.", icon, loader: spec);
        if (test)
        {
            loader.Add(spec.Library, Encoding.UTF8.GetBytes(spec.Platform));
            if (spec == Loader.Windows) loader.Add("doorstop_config.ini", "[General]\n"u8.ToArray());
            else loader.Add("run_bepinex.sh", "#!/bin/sh\nexit 0\n"u8.ToArray());
        }
        else
        {
            var cache = Cache(root);
            var input = Verified(spec.Archive, File.ReadAllBytes(Path.Combine(cache, spec.Archive)), spec.Hash);
            using var original = new ZipArchive(new MemoryStream(input), ZipArchiveMode.Read);
            if (original.GetEntry(spec.Library) == null)
                throw new InvalidDataException($"Missing {spec.Library} in {spec.Archive}.");
            foreach (var entry in original.Entries)
            {
                using var read = entry.Open();
                using var data = new MemoryStream();
                read.CopyTo(data);
                loader.Add(entry.FullName, data.ToArray());
            }
            foreach (var (file, hash, _) in Sources(root))
                loader.Add("licenses/" + file, Verified(file, File.ReadAllBytes(Path.Combine(cache, file)), hash));
        }
        loader.Add("BepInEx/config/BepInEx.cfg", Encoding.UTF8.GetBytes(
            "[Preloader.Entrypoint]\nAssembly = UnityEngine.dll\nType = MonoBehaviour\nMethod = .cctor\n"));
        return loader;
    }

    internal static void InstallFixture(string root, string game, bool release, ReleaseTarget target, Loader loader)
    {
        string output = Output(root);
        var team = release ? null : File.ReadAllText(Path.Combine(output, "team.txt")).Trim();
        if (!release && target == ReleaseTarget.Proton) target = ReleaseTarget.Windows;
        var packages = Create(root, team, target: target);
        if (release)
        {
            var distribution = new Distribution(root, packages, target);
            distribution.Verify();
            output = distribution.Output;
        }
        Install(packages, output, game, loader);
    }

    internal static void Install(Package[] packages, string output, string game, Loader loader)
    {
        if (packages.Count(p => p.NativeLoader == loader) != 1)
            throw new InvalidDataException("Expected exactly one loader matching the game's platform.");
        foreach (var package in packages)
            if (package.NativeLoader == null || package.NativeLoader == loader)
                package.ReadBack(Path.Combine(output, package.FileName), game);
    }
}
