using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DuskersAPI
{
    // One manifest covers all three game modes in this profile.
    internal static class ProfileMods
    {
        internal const string FileName = "DuskersAPI.mods";
        private const string Header = "DuskersAPI mods v1";

        internal static string Check(string directory, IDictionary<string, Version> plugins, out string warning)
        {
            warning = null;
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

            // Finish the entire backup before recording the new versions or allowing game I/O.
            string backup = warning == null ? null : Backup(directory);
            var text = new StringBuilder().AppendLine(Header);
            foreach (var entry in current)
                text.Append(entry.Key).Append('=').AppendLine(entry.Value.ToString());
            text.AppendLine("end");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, text.ToString());
                if (exists) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            return backup;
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

        internal static string Backup(string directory)
        {
            string root = directory + "-Backups";
            Directory.CreateDirectory(root);
            RejectLink(root);
            string target = Path.Combine(root, NewName());
            string partial = target + ".partial";
            CopyDirectory(directory, partial);
            MoveDirectory(partial, target, Directory.Move);
            return target;
        }

        // Windows can briefly deny a directory rename while another process
        // holds a file open. Retry individual renames, never the entire profile swap.
        internal static void MoveDirectory(string source, string target, Action<string, string> move)
        {
            source = FileSystemPath(source);
            target = FileSystemPath(target);
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    move(source, target);
                    return;
                }
                catch (Exception error)
                {
                    if (Path.DirectorySeparatorChar != '\\' || attempt >= 4 ||
                        !(error is IOException || error is UnauthorizedAccessException) ||
                        !Directory.Exists(source) || Directory.Exists(target) || File.Exists(target)) throw;
                    System.Threading.Thread.Sleep(25 * attempt);
                }
            }
        }

        internal static string NewName() => DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
            + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);

        // Dated backups and session slots can push records beyond Unity Mono's
        // Windows path limit. Use extended paths only for filesystem calls.
        internal static string FileSystemPath(string path)
        {
            if (path.Length < 248 || Path.DirectorySeparatorChar != '\\' ||
                path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
            string absolute = Path.GetFullPath(path);
            return absolute.StartsWith(@"\\", StringComparison.Ordinal)
                ? @"\\?\UNC\" + absolute.Substring(2) : @"\\?\" + absolute;
        }

        internal static void CopyDirectory(string source, string destination)
        {
            source = FileSystemPath(source);
            destination = FileSystemPath(destination);
            if (Directory.Exists(destination)) throw new IOException("Backup path already exists: " + destination);
            Directory.CreateDirectory(destination);
            foreach (string entry in Directory.GetFileSystemEntries(source))
            {
                string input = FileSystemPath(entry);
                RejectLink(input);
                string copy = FileSystemPath(Path.Combine(destination, Path.GetFileName(entry)));
                if (Directory.Exists(input)) CopyDirectory(input, copy);
                else File.Copy(input, copy);
            }
        }

        internal static void RejectLink(string path)
        {
            if ((File.GetAttributes(FileSystemPath(path)) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Cannot back up a linked file or folder: " + path);
        }
    }
}
