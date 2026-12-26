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

    private static void CheckBackupRename(DirectoryInfo scratch)
    {
        string target = Path.Combine(scratch.FullName, "rename");
        string pending = Directory.CreateDirectory(target + ".partial").FullName;
        File.WriteAllText(Path.Combine(pending, "save"), "original");
        int attempts = 0;
        try
        {
            ProfileMods.MoveDirectory(pending, target, (_, _) =>
            {
                attempts++;
                throw new UnauthorizedAccessException();
            });
            throw new Exception("Reported a completed backup after a persistent lock");
        }
        catch (UnauthorizedAccessException) { }
        Check(attempts == (OperatingSystem.IsWindows() ? 4 : 1) && Directory.Exists(pending) && !Directory.Exists(target),
            "Incorrect retry limit or lost partial backup");
        attempts = 0;
        ProfileMods.MoveDirectory(pending, target, (source, destination) =>
        {
            attempts++;
            if (OperatingSystem.IsWindows() && attempts < 3) throw new IOException("Sharing violation");
            Directory.Move(source, destination);
        });
        Check(File.ReadAllText(Path.Combine(target, "save")) == "original" && !Directory.Exists(pending),
            "Failed to publish a completed backup after a transient lock");
        Directory.CreateDirectory(pending);
        attempts = 0;
        try
        {
            ProfileMods.MoveDirectory(pending, target, (_, _) => { attempts++; throw new IOException(); });
            throw new Exception("Ignored an existing backup");
        }
        catch (IOException) { }
        Check(attempts == 1, "Retried a backup name collision");
    }

    public static void Run()
    {
        var scratch = Directory.CreateTempSubdirectory("DuskersMods-");
        try
        {
            CheckBackupRename(scratch);
            string root = scratch.CreateSubdirectory("Duskers-Modded").FullName;
            string manifest = Path.Combine(root, ProfileMods.FileName);
            var plugins = new Dictionary<string, Version>
            {
                ["example"] = new Version(2, 0),
                [Plugin.PluginId] = new Version(BuildVersion.Number)
            };
            Check(ProfileMods.Check(root, plugins, out var warning) == null && warning == null,
                "Empty profile created a backup");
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
            Check(ProfileMods.Check(root, plugins, out warning) == null && warning == null &&
                File.ReadAllText(manifest) == first, "Load order changed the manifest");
            plugins["added"] = new Version(1, 0);
            Check(ProfileMods.Check(root, plugins, out warning) == null && warning == null &&
                File.ReadAllText(manifest).Contains("added=1.0"), "New plugin was not recorded");

            string original = File.ReadAllText(manifest);
            plugins.Remove("added");
            plugins["example"] = new Version(1, 9);
            string backup = ProfileMods.Check(root, plugins, out warning);
            Check(warning.Contains("Missing added 1.0") && warning.Contains("example changed from 2.0 to 1.9"),
                "Incomplete compatibility warning");
            Check(File.ReadAllText(Path.Combine(backup, ProfileMods.FileName)) == original &&
                File.ReadAllText(Path.Combine(backup, "gamesave.txt")) == "campaign" &&
                File.ReadAllText(Path.Combine(backup, "gamesave_ch_dly.txt")) == "daily",
                "Backup lost the old manifest or saves");
            File.WriteAllText(Path.Combine(root, nested), "after");
            Check(File.ReadAllText(Path.Combine(backup, nested)) == "before",
                "Active profile overwrote backed-up campaign data");
            Check(ProfileMods.Check(root, plugins, out warning) == null && warning == null,
                "Same plugin set backed up twice");

            plugins["example"] = new Version(2, 1);
            string upgraded = ProfileMods.Check(root, plugins, out warning);
            Check(upgraded != null && upgraded != backup && warning.Contains("1.9 to 2.1") &&
                File.ReadAllText(Path.Combine(upgraded, nested)) == "after", "Upgrade reused an old backup");
            File.WriteAllText(manifest, "DuskersAPI mods v1\ntruncated");
            string recovered = ProfileMods.Check(root, plugins, out warning);
            Check(File.ReadAllText(Path.Combine(recovered, ProfileMods.FileName)).EndsWith("truncated") &&
                warning != null, "Damaged manifest replaced without backup");

            var legacy = scratch.CreateSubdirectory("Legacy").FullName;
            File.WriteAllText(Path.Combine(legacy, "gamesave.txt"), "old campaign");
            string adopted = ProfileMods.Check(legacy, plugins, out warning);
            Check(File.ReadAllText(Path.Combine(adopted, "gamesave.txt")) == "old campaign" &&
                warning != null, "Legacy save adopted without backup");

            string blocked = scratch.CreateSubdirectory("Blocked").FullName;
            string saved = Path.Combine(blocked, ProfileMods.FileName);
            File.WriteAllText(saved, first);
            File.WriteAllText(blocked + "-Backups", "not a directory");
            try
            {
                ProfileMods.Check(blocked, plugins, out _);
                throw new Exception("Continued after backup failure");
            }
            catch (IOException) { }
            Check(File.ReadAllText(saved) == first, "Replaced mod list after a failed backup");
        }
        finally { scratch.Delete(true); }
        Console.WriteLine("Saved mod list and backup checks passed.");
    }
}
