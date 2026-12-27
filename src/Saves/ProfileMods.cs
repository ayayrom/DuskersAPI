using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DuskersAPI
{
    // One manifest covers all three game modes in this profile.
    internal static class ProfileMods
    {
        internal const string FileName = "DuskersAPI.mods";
        private const string Header = "DuskersAPI mods v1";

        internal static string Check(string directory, IDictionary<string, Version> plugins)
        {
            string warning = null;
            var current = new SortedDictionary<string, Version>(plugins, StringComparer.Ordinal);
            if (!current.ContainsKey(Plugin.PluginId))
                throw new InvalidOperationException("DuskersAPI is missing from the loaded plugin list.");

            string path = Path.Combine(directory, FileName);
            bool exists = File.Exists(path);
            if (exists)
            {
                RejectLink(path);
                var saved = Read(path);
                if (saved == null)
                    warning = "The saved plugin list is incomplete or unreadable.";
                else
                {
                    var changes = new List<string>();
                    foreach (var entry in saved)
                    {
                        if (!current.TryGetValue(entry.Key, out var version))
                            changes.Add("Missing " + entry.Key + " " + entry.Value);
                        else if (!entry.Value.Equals(version))
                            changes.Add(entry.Key + " changed from " + entry.Value + " to " + version);
                    }
                    if (changes.Count == 0 && saved.Count == current.Count) return null;
                    if (changes.Count != 0) warning = string.Join(". ", changes.ToArray()) + ".";
                }
            }
            else if (Directory.GetFileSystemEntries(directory).Length != 0)
                warning = "Existing profile has no saved plugin list.";

            var text = new StringBuilder().AppendLine(Header);
            foreach (var entry in current)
                text.Append(entry.Key).Append('=').AppendLine(entry.Value.ToString());
            text.AppendLine("end");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, text.ToString());
                if (exists) ProfileFiles.Replace(temp, path);
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            return warning;
        }

        private static Dictionary<string, Version> Read(string path)
        {
            string[] lines = File.ReadAllLines(path);
            if (lines.Length < 3 || lines[0] != Header || lines[lines.Length - 1] != "end") return null;
            var saved = new Dictionary<string, Version>(StringComparer.Ordinal);
            for (int i = 1; i < lines.Length - 1; i++)
            {
                string[] parts = lines[i].Split('=');
                if (parts.Length != 2 || parts[0].Length == 0 || saved.ContainsKey(parts[0])) return null;
                try { saved.Add(parts[0], new Version(parts[1])); }
                catch (ArgumentException) { return null; }
                catch (FormatException) { return null; }
                catch (OverflowException) { return null; }
            }
            return saved.ContainsKey(Plugin.PluginId) ? saved : null;
        }

        // Session slots can push records beyond Unity Mono's
        // Windows path limit. Use extended paths only for filesystem calls.
        internal static string FileSystemPath(string path)
        {
            if (path.Length < 248 || Path.DirectorySeparatorChar != '\\' ||
                path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
            string absolute = Path.GetFullPath(path);
            return absolute.StartsWith(@"\\", StringComparison.Ordinal)
                ? @"\\?\UNC\" + absolute.Substring(2) : @"\\?\" + absolute;
        }

        internal static void RejectLink(string path)
        {
            if ((File.GetAttributes(FileSystemPath(path)) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Cannot use a linked file or folder: " + path);
        }
    }
}
