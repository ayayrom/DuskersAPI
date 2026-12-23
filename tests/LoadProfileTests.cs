using System;
using System.Collections.Generic;
using System.IO;
using DuskersAPI;

internal static class LoadProfileTests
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

    internal static void Run()
    {
        var scratch = Directory.CreateTempSubdirectory("DuskersLoadProfiles-");
        try
        {
            var store = new LoadProfileStore(scratch.FullName);
            var directory = Path.Combine(scratch.FullName, "DuskersAPI-profiles");
            Check(!Directory.Exists(directory) && store.Selected() == null && store.Names().Length == 0, "empty selection");
            store.Save("Scout", new[] { "kit", "kit", "one" });
            store.Save("Api only", new string[0]);
            Check(store.Read("api only")[0] == Plugin.PluginId && store.Read("Scout").Length == 3, "mandatory API");
            store.Select("SCOUT");
            Check(store.Selected() == "Scout", "canonical profile name");
            store.Save("scout", new[] { "kit", "absent" });
            Check(store.Names().Length == 2 && store.Selected() == "Scout" && Array.IndexOf(store.Read("Scout"), "one") < 0,
                "replace without a duplicate");
            var deps = new Dictionary<string, string[]>
            {
                ["kit"] = new[] { "lib", "core" },
                ["lib"] = new[] { "core" },
                ["core"] = new[] { "kit" },
                ["off"] = new[] { "unwanted" }
            };
            var set = LoadProfileStore.Resolve(store.Read("scout"), deps);
            Check(set.Length == 5 && Array.IndexOf(set, "absent") >= 0 && Array.IndexOf(set, "lib") >= 0 &&
                Array.IndexOf(set, "core") >= 0 && Array.IndexOf(set, Plugin.PluginId) >= 0, "required dependency closure");
            Reject<InvalidOperationException>(() => store.Delete("scout"));
            Reject<FileNotFoundException>(() => store.Select("Missing"));
            foreach (string bad in new[] { "", "..", "a/b", @"a\b", "../outside", "bad\nend", " trail", "trail ", "D:escape" })
                Reject<ArgumentException>(() => store.Save(bad, new string[0]));
            Reject<ArgumentException>(() => store.Save("Scout", new[] { "bad\n+other" }));
            Check(store.Selected() == "Scout" && store.Read("Scout").Length == 3, "invalid write changed the selection");
            var path = Path.Combine(directory, "set-Scout.list");
            string contents = File.ReadAllText(path);
            foreach (var bad in new[] { "incomplete", contents.Replace("+kit", "+absent"),
                contents.Replace(Plugin.PluginId, "different.id"), contents.Replace("end", "") })
            {
                File.WriteAllText(path, bad);
                Reject<InvalidDataException>(() => store.Read("Scout"));
            }
            File.WriteAllText(Path.Combine(directory, "selected.txt"), "../outside");
            Reject<InvalidDataException>(() => store.Selected());
            store.Select(null);
            store.Delete("Scout");
            Check(store.Names().Length == 1 && store.Selected() == null, "reset and remove broken list");
            Console.WriteLine("Load profile selection, dependency closure, input validation and recovery passed.");
        }
        finally { scratch.Delete(true); }
    }
}
