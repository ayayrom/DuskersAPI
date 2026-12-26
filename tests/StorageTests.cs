using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DuskersAPI;

static class StorageTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    private static void CheckReplacement(string root)
    {
        string folder = Directory.CreateDirectory(Path.Combine(root, "replace")).FullName;
        string current = Path.Combine(folder, "record");
        string pending = current + ".pending", previous = current + ".prev";
        File.WriteAllText(pending, "new");
        File.WriteAllText(current, "committed");
        File.WriteAllText(previous, "older");

        int attempts = 0;
        Reject<IOException>(() => ProfileFiles.Replace(pending, current, previous, (_, _, _) =>
        {
            attempts++;
            throw new IOException("Persistent sharing violation");
        }));
        Check(attempts == (OperatingSystem.IsWindows() ? 4 : 1) &&
            File.ReadAllText(current) == "committed" && File.ReadAllText(previous) == "older" &&
            File.ReadAllText(pending) == "new", "Lost a generation or retried too long");

        // Holding the old backup open prevents Windows from replacing it.
        // Release it after the first attempt without racing a timer.
        attempts = 0;
        using (var held = File.Open(previous, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            ProfileFiles.Replace(pending, current, previous, (source, target, backup) =>
            {
                attempts++;
                try { File.Replace(source, target, backup); }
                finally { held.Dispose(); }
            });
        }
        Check(attempts == (OperatingSystem.IsWindows() ? 2 : 1) && !File.Exists(pending) &&
            File.ReadAllText(current) == "new" && File.ReadAllText(previous) == "committed",
            "Replacement did not preserve the previous generation");

        foreach (string moved in new[] { pending, current })
        {
            File.WriteAllText(pending, "next");
            attempts = 0;
            Reject<IOException>(() => ProfileFiles.Replace(pending, current, null, (_, _, _) =>
            {
                attempts++;
                File.Move(moved, moved + ".moved");
                throw new IOException("Interrupted after a rename");
            }));
            Check(attempts == 1 && !File.Exists(moved), "Retried a partially completed replacement");
        }
    }

    public static void Run(string root)
    {
        CheckReplacement(root);
        const string owner = "late", key = "../CON/Ω\n";
        ModStorage Open(SaveScope scope) => ModStorage.Open(owner, scope);
        Reject<ArgumentException>(() => ModStorage.Open("missing", SaveScope.Profile));
        Reject<InvalidOperationException>(() => Open(SaveScope.Mission));
        Reject<InvalidOperationException>(() => Open(SaveScope.Campaign));
        var data = Open(SaveScope.Profile);
        Check(data.Read(key) == null, "Brand new record exists");
        data.Write(key, "first");
        var file = Directory.GetFiles(Path.Combine(root, "ModData")).Single();
        data.Write(key, "second\0Ω");
        Check(Open(SaveScope.Profile).Read(key) == "second\0Ω", "Did not reload text");
        Check(ModStorage.Open(Plugin.PluginId, SaveScope.Profile).Read(key) == null, "Shared owners");
        Reject<ArgumentException>(() => data.Write(key, new string('x', 4 * 1024 * 1024 + 1)));
        File.WriteAllText(file, "truncated");
        Check(data.Read(key) == "first", "Previous generation lost");
        File.Move(file, file + ".pending");
        Check(data.Read(key) == "first" && File.Exists(file), "Complete pending record lost");
        File.WriteAllText(file + ".pending", "incomplete");
        Reject<FormatException>(() => data.Read(key, 3, (n, value) => n == 2 ? throw new FormatException() : value + n));
        Reject<InvalidOperationException>(() => data.Read(key, 2, (n, value) => { data.Write(key, "oops"); return value; }));
        Check(data.Read(key) == "first", "Partial migration was committed");
        Check(data.Read(key, 3, (n, value) => value + n) == "first12", "Wrong migration order");
        Reject<InvalidDataException>(() => data.Write(key, "old", 2));
        Reject<InvalidDataException>(() => data.Read(key));
        data.Remove(key);
        Check(data.Read(key) == null, "Removed record resurrected");
        data.Write(key, "");
        Check(data.Read(key) == "", "Empty value did not round trip");
        File.WriteAllText(file, "corrupt");
        File.WriteAllText(file + ".prev", "corrupt");
        Reject<InvalidDataException>(() => data.Write(key, "must not overwrite"));
        Check(File.ReadAllText(file) == "corrupt", "Overwrote damaged files");

        // A full session slot path can fit the record but exceed Mono's limit
        // with the pending and backup suffixes. Keep both generations usable.
        string longRoot = Path.Combine(root, new string('s', Math.Max(1, 179 - root.Length)));
        Directory.CreateDirectory(longRoot);
        var address = StorageRecord.Address(owner, SaveScope.Profile, "profile", key);
        var longFile = Path.Combine(longRoot, "ModData", address + ".dat");
        new StorageRecord(1, "old").Save(longRoot, address);
        new StorageRecord(1, "new").Save(longRoot, address);
        Check(File.Exists(longFile + ".prev") &&
            StorageRecord.Load(longRoot, address).Value == "new", "Long session record");
        File.WriteAllText(longFile, "damaged");
        Check(StorageRecord.Load(longRoot, address).Value == "old", "Long session backup");
        File.Move(longFile, longFile + ".pending");
        var moved = Path.Combine(root, "moved");
        Directory.Move(longRoot, moved);
        Check(StorageRecord.Load(moved, address).Value == "old", "Moved pending session record");

        var game = GameSaveFile.Instance = new GameSaveFile();
        var universe = UniverseSaveFile.Instance = new UniverseSaveFile();
        Campaign.Identify(universe);
        Check(Campaign.Id == null, "Unseeded universe has an ID");
        universe.SaveSetting("UNIVERSE_SEED", "42");
        Campaign.Identify(universe);
        var campaign = Open(SaveScope.Campaign);
        campaign.Write(key, "pilot");
        game.CurrentMode = GameModeEnum.WeeklyChallenge;
        Reject<InvalidOperationException>(() => campaign.Write(key, "previous"));
        Check(Open(SaveScope.Campaign).Read(key) == null, "Shared campaign modes");
        game.CurrentMode = GameModeEnum.Normal;
        UniverseSaveFile.Instance = new UniverseSaveFile();
        UniverseSaveFile.Instance.SaveSetting("UNIVERSE_SEED", "42");
        Campaign.Identify(UniverseSaveFile.Instance);
        Check(Open(SaveScope.Campaign).Read(key) == null, "Shared campaigns");
        UniverseSaveFile.Instance = universe;
        Campaign.Identify(universe);
        Check(Open(SaveScope.Campaign).Read(key) == "pilot", "Campaign did not persist");
        GlobalSettings.IsTutorial = true;
        Reject<InvalidOperationException>(() => Open(SaveScope.Campaign));
        GlobalSettings.IsTutorial = false;

        DungeonManager.Instance = new DungeonManager { rooms = new[] { new Room() } };
        DroneManager.Instance = new DroneManager { dronesList = new List<Drone>() };
        var monitor = new MissionMonitor();
        monitor.Update(1);
        var mission = Open(SaveScope.Mission);
        Check(mission.ScopeId == Mission.Current.Id && Mission.Current.CampaignId == campaign.ScopeId, "IDs disagree");
        mission.Write(key, "attempt");
        Check(Open(SaveScope.Mission).Read(key) == "attempt", "Lost data mid-mission");
        var fleet = DroneManager.Instance;
        DroneManager.Instance = null;
        Check(!mission.IsCurrent && Mission.Id == null, "storage survived native teardown before LateUpdate");
        Reject<InvalidOperationException>(() => mission.Write(key, "late"));
        DroneManager.Instance = fleet;
        monitor.Unload();
        Reject<InvalidOperationException>(() => mission.Read(key));
        monitor.Update(2);
        Check(Open(SaveScope.Mission).Read(key) == null && !mission.IsCurrent, "Mission data leaked on restart");
        monitor.Unload();
        DungeonManager.Instance = null;
        DroneManager.Instance = null;
        GameSaveFile.Instance = null;
        UniverseSaveFile.Instance = null;
        int calls = 0;
        void OnSave(SaveEvent e)
        {
            calls++;
            Campaign.Notify(e.Kind, e.Path, false);
        }
        Campaign.Saved += OnSave;
        Campaign.Notify("GameSaveFile", "sample", false);
        Campaign.Saved -= OnSave;
        Check(calls == 1, "Nested save event");
        Console.WriteLine("Scoped storage, migration and recovery checks passed.");
    }
}
