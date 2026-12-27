using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DuskersAPI
{
    internal static class ProfileAliases
    {
        // The engine caches aliases across profile changes. Refresh that cache
        // before publishing the new profile, even when its file already exists.
        internal static void Load(string source, bool switching = false)
        {
            try
            {
                string from = ProfileMods.FileSystemPath(Path.Combine(source, "alias.txt"));
                string path = ProfileMods.FileSystemPath(Path.Combine(ModdedRun.ProfileDirectory, "alias.txt"));
                if (File.Exists(from))
                {
                    ProfileMods.RejectLink(source);
                    ProfileMods.RejectLink(from);
                    if (File.Exists(path)) ProfileMods.RejectLink(path);
                    // Initialize the command library and let Duskers seed a fresh
                    // solo profile with its defaults before applying overrides.
                    if (!switching) CommandHelper.Initialize();
                    if (Import(File.ReadAllLines(from), path) && !switching)
                        CommandHelper.ReloadAliasFile(false);
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is InvalidDataException)
            {
                Debug.LogWarning("DuskersAPI could not import aliases from " + source + ": " + error.Message);
            }
            if (switching) CommandHelper.ReloadAliasFile(false);
        }

        private static string Name(string line)
        {
            int separator = line.IndexOf('=');
            if (separator <= 0 || separator != line.LastIndexOf('=') ||
                line.Substring(separator + 1).Trim().Length == 0) return null;
            string name = line.Substring(0, separator).Trim();
            return name.Length == 0 ? null : name;
        }

        // Like the native command parser, prefer the first definition of a name.
        private static Dictionary<string, int> Index(IList<string> lines)
        {
            var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Count; i++)
            {
                string name = Name(lines[i]);
                if (name != null && !positions.ContainsKey(name)) positions.Add(name, i);
            }
            return positions;
        }

        private static bool Import(string[] source, string destination)
        {
            const string key = "inherited-aliases";
            bool exists = File.Exists(destination);
            var lines = exists ? new List<string>(File.ReadAllLines(destination)) : new List<string>();
            var positions = Index(lines);
            var storage = ModStorage.Open(Plugin.PluginId, SaveScope.Profile);
            string previous = storage.Read(key);
            var inherited = (previous ?? "").Split('\n');
            var prior = Index(inherited);
            var defaults = Resources.Load("Data/alias") as TextAsset;
            var stock = new HashSet<string>((defaults?.text ?? "").Split('\r', '\n'));
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool changed = false;
            foreach (string line in source)
            {
                string name = Name(line);
                if (name == null || !names.Add(name)) continue;
                bool known = prior.TryGetValue(name, out int old);
                if (positions.TryGetValue(name, out int index))
                {
                    // Only defaults and unedited imports follow later updates.
                    string local = lines[index];
                    if (local == line || !stock.Contains(local) && (!known || local != inherited[old])) continue;
                    lines[index] = line;
                }
                else
                {
                    // An entry removed in the editor is also a local edit.
                    if (exists && known) continue;
                    lines.Add(line);
                }
                changed = true;
            }
            if (changed) ProfilePreferences.Write(destination, temp => File.WriteAllLines(temp, lines.ToArray()));
            string snapshot = string.Join("\n", source);
            if (snapshot != previous) storage.Write(key, snapshot);
            return changed;
        }
    }
}
