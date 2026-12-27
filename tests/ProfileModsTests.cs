using System;
using System.Collections.Generic;
using System.IO;
using DuskersAPI;

static class ProfileModsTests
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Run()
    {
        var scratch = Directory.CreateTempSubdirectory("DuskersMods-");
        try
        {
            string root = scratch.CreateSubdirectory("Duskers-Modded").FullName;
            string manifest = Path.Combine(root, ProfileMods.FileName);
            var plugins = new Dictionary<string, Version>
            {
                ["example"] = new Version(2, 0),
                [Plugin.PluginId] = new Version(BuildVersion.Number)
            };
            Check(ProfileMods.Check(root, plugins) == null,
                "Empty profile produced a warning");
            string first = File.ReadAllText(manifest);
            Check(first.Contains("example=2.0") && first.Contains(Plugin.PluginId + "=" + BuildVersion.Number),
                "First launch missed a plugin");
            string nested = Path.Combine("data", "udata", "campaign", "progress.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, nested)));
            File.WriteAllText(Path.Combine(root, nested), "before");
            File.WriteAllText(Path.Combine(root, "gamesave.txt"), "campaign");
            File.WriteAllText(Path.Combine(root, "gamesave_ch_dly.txt"), "daily");

            plugins = new Dictionary<string, Version>
            {
                [Plugin.PluginId] = new Version(BuildVersion.Number),
                ["example"] = new Version(2, 0)
            };
            Check(ProfileMods.Check(root, plugins) == null &&
                File.ReadAllText(manifest) == first, "Load order changed the manifest");
            plugins["added"] = new Version(1, 0);
            Check(ProfileMods.Check(root, plugins) == null &&
                File.ReadAllText(manifest).Contains("added=1.0"), "New plugin was not recorded");

            plugins.Remove("added");
            plugins["example"] = new Version(1, 9);
            string warning = ProfileMods.Check(root, plugins);
            Check(warning.Contains("Missing added 1.0") && warning.Contains("example changed from 2.0 to 1.9"),
                "Incomplete compatibility warning");
            Check(ProfileMods.Check(root, plugins) == null, "Repeated warning");
            plugins["example"] = new Version(2, 1);
            Check(ProfileMods.Check(root, plugins).Contains("1.9 to 2.1"), "No upgrade warning");
            File.WriteAllText(manifest, "DuskersAPI mods v1\ntruncated");
            Check(ProfileMods.Check(root, plugins) != null && File.ReadAllText(manifest).Contains("example=2.1"),
                "Damaged manifest was not repaired");
            File.Delete(manifest);
            Check(ProfileMods.Check(root, plugins) != null && !Directory.Exists(root + "-Backups") &&
                File.ReadAllText(Path.Combine(root, nested)) == "before" &&
                File.ReadAllText(Path.Combine(root, "gamesave.txt")) == "campaign" &&
                File.ReadAllText(Path.Combine(root, "gamesave_ch_dly.txt")) == "daily", "Unexpected profile changes");
        }
        finally { scratch.Delete(true); }
        Console.WriteLine("Saved mod list and profile isolation checks passed.");
    }
}
