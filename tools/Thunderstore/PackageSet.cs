using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

internal static class PackageSet
{
    internal const string LoaderArchive = "BepInEx_win_x86_5.4.23.6.zip";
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

    internal static Package[] Create(string root, string team, bool test = false)
    {
        byte[] Icon(string name) => File.ReadAllBytes(Path.Combine(Assets(root), "icons", name + ".png"));
        string VersionOf(string name)
        {
            if (test) return "1.2.3";
            var identity = AssemblyName.GetAssemblyName(PluginPath(root, name));
            if (identity.Name != name || identity.Version == null) throw new InvalidDataException("Wrong assembly " + name);
            return identity.Version.ToString(3);
        }
        byte[] Plugin(string name) => test ? Encoding.UTF8.GetBytes(name) : File.ReadAllBytes(PluginPath(root, name));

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
        var api = new Package(team, "DuskersAPI", VersionOf("DuskersAPI"),
            "Development build of the shared Duskers mod API with automatic save isolation and F3 plugin management.",
            install + "Keep one copy of each DLL. On startup press F3 to verify the modded profile. " +
            "This build writes to Duskers-Modded and disables Steam leaderboard and achievement writes. " +
            "It still reports the version of the earlier release. Use the development DLLs from this package together.",
            Icon("DuskersAPI"), loader);
        api.Add("BepInEx/plugins/DuskersAPI/DuskersAPI.dll", Plugin("DuskersAPI"));
        api.Add("BepInEx/patchers/DuskersAPI/DuskersAPI.Profiles.dll", test ? "patcher"u8.ToArray() :
            File.ReadAllBytes(Path.Combine(root, "bin", "Release", "net35", "patchers", "DuskersAPI.Profiles.dll")));

        Package Mod(string name, string description, string usage)
        {
            var package = new Package(team, name, VersionOf(name), description, install +
                "Requires the matching DuskersAPI development package.\n\n" + usage, Icon(name), api);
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

    internal static void InstallFixture(string root, string game)
    {
        string output = Output(root);
        var team = File.ReadAllText(Path.Combine(output, "team.txt")).Trim();
        foreach (var package in Create(root, team))
            package.ReadBack(Path.Combine(output, package.Name + ".zip"), game);
    }
}
