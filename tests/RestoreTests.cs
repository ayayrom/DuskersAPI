using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DuskersAPI;

static class RestoreTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Run()
    {
        var scratch = Directory.CreateTempSubdirectory("DuskersRestore-");
        try
        {
            string root = scratch.CreateSubdirectory("Duskers-Modded").FullName;
            var plugins = new Dictionary<string, Version> { [Plugin.PluginId] = new(1, 0) };
            ProfileMods.Check(root, plugins, out _);
            string file = Path.Combine(root, "gamesave.txt");
            File.WriteAllText(file, "campaign");
            string address = StorageRecord.Address("plugin", SaveScope.Campaign, "pilot", "gear");
            new StorageRecord(2, "plugin:welder").Save(root, address);
            plugins[Plugin.PluginId] = new(2, 0);
            string backup = ProfileMods.Check(root, plugins, out _);
            string name = Path.GetFileName(backup);
            Directory.CreateDirectory(backup + ".partial");
            Directory.CreateDirectory(Path.Combine(root + "-Backups", "20000101-000000-00000000"));
            Check(ProfileRestore.List(root).Single() == name, "Listed an incomplete backup");
            foreach (string invalid in new[] { "../other", name + ".partial", backup, name + "\n" })
            {
                try { ProfileRestore.Schedule(root, invalid); throw new Exception("Unsafe restore accepted"); }
                catch (ArgumentException) { }
            }
            File.WriteAllText(file, "later");
            new StorageRecord(2, "changed").Save(root, address);
            ProfileRestore.Schedule(root, name);
            Check(File.ReadAllText(file) == "later" && ProfileRestore.Pending(root) == name, "Hot restore");
            ProfileRestore.Schedule(root, null);
            Check(ProfileRestore.Apply(root, null) == null, "Cancel failed");
            ProfileRestore.Schedule(root, name);
            int park = 0, install = 0, rollback = 0;
            try
            {
                ProfileRestore.Apply(root, _ => { }, (source, target) =>
                {
                    if (source.EndsWith(".partial", StringComparison.Ordinal))
                    {
                        install++;
                        throw new UnauthorizedAccessException("Locked during restore");
                    }
                    int attempt = source == root ? ++park : ++rollback;
                    if (OperatingSystem.IsWindows() && attempt == 1) throw new IOException("Sharing violation");
                    Directory.Move(source, target);
                });
                throw new Exception("Reported success after a failed restore");
            }
            catch (UnauthorizedAccessException) { }
            Check(park == (OperatingSystem.IsWindows() ? 2 : 1) && rollback == park &&
                install == (OperatingSystem.IsWindows() ? 4 : 1), "Unexpected profile swap retries");
            Check(File.ReadAllText(file) == "later" && ProfileRestore.Pending(root) == name &&
                ProfileRestore.List(root).Single() == name, "Failed restore lost the old profile or request");
            string warning = "";
            Check(ProfileRestore.Apply(root, message => warning = message) == name && warning.Contains(name),
                "Missing restore notice");
            Check(File.ReadAllText(file) == "campaign" && StorageRecord.Load(root, address).Value == "plugin:welder",
                "Lost campaign or custom content");
            string previous = ProfileRestore.List(root).Single(n => n != name);
            Check(File.ReadAllText(Path.Combine(root + "-Backups", previous, "gamesave.txt")) == "later" &&
                File.ReadAllText(Path.Combine(backup, "gamesave.txt")) == "campaign", "Lost rollback or source");
            Check(ProfileRestore.Pending(root) == null, "Repeated restore");
            ProfileRestore.Schedule(root, name);
            Directory.Move(root, root + "-interrupted");
            ProfileRestore.Apply(root, _ => { });
            Check(File.ReadAllText(file) == "campaign", "Interrupted profile swap failed");
            ProfileRestore.Schedule(root, name);
            Directory.Move(backup, backup + "-removed");
            try { ProfileRestore.Apply(root, _ => { }); throw new Exception("Missing source accepted"); }
            catch (DirectoryNotFoundException) { }
            Check(File.ReadAllText(file) == "campaign", "Missing restore source destroyed campaign");
        }
        finally { scratch.Delete(true); }
        Console.WriteLine("Profile restore, cancellation and interruption checks passed.");
    }
}
