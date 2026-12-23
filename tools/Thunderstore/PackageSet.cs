#nullable enable
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

internal static class PackageSet
{
    internal const string LoaderVersion = "5.4.23.6";
    internal const string LoaderArchive = "BepInEx_win_x86_" + LoaderVersion + ".zip";
    internal const string LoaderHash = "A4024DAFACA5D3784097E34B3C2921415030C0B461E52F30053ED8914BE9622D";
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
        return identity.Version;
    }

    internal static void CheckVersions(Version plugin, Version patcher)
    {
        if (plugin != patcher) throw new InvalidDataException($"DuskersAPI {plugin} and its patcher {patcher} must match.");
    }

    internal static Package[] Create(string root, string? team, bool test = false)
    {
        byte[] Icon(string name) => team == null ? Array.Empty<byte>() : File.ReadAllBytes(Path.Combine(Assets(root), "icons", name + ".png"));
        Version PluginVersion(string name) => test ? new Version(1, 2, 3, 0) : VersionOf(PluginPath(root, name), name);
        byte[] Plugin(string name) => test ? Encoding.UTF8.GetBytes(name) : File.ReadAllBytes(PluginPath(root, name));
        var apiVersion = PluginVersion("DuskersAPI");
        string patcher = Path.Combine(root, "bin", "Release", "net35", "patchers", "DuskersAPI.Profiles.dll");
        if (!test) CheckVersions(apiVersion, VersionOf(patcher, "DuskersAPI.Profiles"));

        var loader = new Package(team, "DuskersLoader", "5.4.2306",
            "BepInEx 5.4.23.6 with the MonoBehaviour startup setting for the 32-bit Windows build of Duskers.",
            "For a clean Windows game folder, copy BepInEx, winhttp.dll, .doorstop_version and doorstop_config.ini " +
            "beside Duskers.exe. Back up an existing loader configuration before replacing it. " +
            "Install DuskersAPI separately for modded saves. This loader alone does not isolate saves.\n\n" +
            "Based on [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6). " +
            "The licenses folder contains the third-party notices and the [UnityDoorstop 4.6.0 source]" +
            "(https://github.com/NeighTools/UnityDoorstop/tree/v4.6.0) for winhttp.dll.", Icon("DuskersLoader"));
        if (!test)
        {
            var cache = Cache(root);
            var input = Verified(LoaderArchive, File.ReadAllBytes(Path.Combine(cache, LoaderArchive)), LoaderHash);
            using var original = new ZipArchive(new MemoryStream(input), ZipArchiveMode.Read);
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

        const string install = "Close Duskers and merge the BepInEx folder into the game directory. ";
        var api = new Package(team, "DuskersAPI", apiVersion.ToString(3),
            "Shared Duskers mod API with automatic save isolation and F3 plugin management.",
            $"Requires BepInEx {LoaderVersion} x86 with the MonoBehaviour entry point. " +
            install + "Keep the plugin and patcher from this ZIP together. On startup press F3 to check for " +
            $"DuskersAPI {apiVersion.ToString(3)} and the modded profile.\n\n" +
            "Loading the API writes to Duskers-Modded and disables Steam leaderboard, statistics and achievement writes. " +
            "Install Locator separately to try `whereis 1 2` in a mission.",
            Icon("DuskersAPI"), loader);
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
        return new[] { loader, api,
            Mod("Locator", "Locate drones from the terminal.",
                "Use `whereis 1 2` during a mission, or `whereis` for the selected drone."),
            Mod("HazardWatch", "Highlight radiation in discovered rooms.",
                "Switch to the schematic and check a known radioactive room for a yellow outline and a warning."),
            Mod("HoldPosition", "Stop the selected drone with a shortcut.",
                "Select a moving drone and press Shift+F7 outside the command line to cancel its route.")
        };
    }

    internal static void InstallFixture(string root, string game, bool release)
    {
        string output = Output(root);
        var team = release ? null : File.ReadAllText(Path.Combine(output, "team.txt")).Trim();
        var packages = Create(root, team);
        if (release)
        {
            var distribution = new Distribution(root, packages);
            distribution.Verify();
            output = distribution.Output;
        }
        foreach (var package in packages)
            package.ReadBack(Path.Combine(output, package.FileName), game);
    }
}
