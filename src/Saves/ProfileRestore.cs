using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace DuskersAPI
{
    // Replace the profile only on a fresh launch, before the game caches any paths.
    internal static class ProfileRestore
    {
        private static readonly Regex Complete = new Regex(@"\A[0-9]{8}-[0-9]{6}-[0-9a-f]{8}\z");

        private static string Root(string directory)
        {
            string root = directory + "-Backups";
            if (Directory.Exists(root)) ProfileMods.RejectLink(root);
            return root;
        }

        private static string Source(string root, string name)
        {
            if (string.IsNullOrEmpty(name) || !Complete.IsMatch(name))
                throw new ArgumentException("Select a completed backup.", nameof(name));
            string path = Path.Combine(root, name);
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Missing backup: " + name);
            ProfileMods.RejectLink(path);
            if (Directory.GetFileSystemEntries(path).Length == 0)
                throw new IOException("The selected backup is empty.");
            return path;
        }

        internal static string[] List(string directory)
        {
            string root = Root(directory);
            if (!Directory.Exists(root)) return new string[0];
            var names = new List<string>();
            foreach (var path in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(path);
                if (!Complete.IsMatch(name)) continue;
                // One empty, inaccessible or removed backup must not hide the others.
                try { Source(root, name); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                names.Add(name);
            }
            names.Sort(StringComparer.Ordinal);
            names.Reverse();
            return names.ToArray();
        }

        internal static string Pending(string directory)
        {
            string marker = Path.Combine(Root(directory), "restore.txt");
            if (!File.Exists(marker)) return null;
            ProfileMods.RejectLink(marker);
            if (new FileInfo(marker).Length > 128) throw new InvalidDataException("Invalid restore request.");
            return File.ReadAllText(marker);
        }

        internal static void Schedule(string directory, string name)
        {
            string root = Root(directory);
            string marker = Path.Combine(root, "restore.txt");
            if (name == null)
            {
                if (File.Exists(marker))
                {
                    ProfileMods.RejectLink(marker);
                    File.Delete(marker);
                }
                return;
            }
            Source(root, name);
            string temporary = marker + "." + Guid.NewGuid().ToString("N") + ".partial";
            try
            {
                File.WriteAllText(temporary, name);
                if (File.Exists(marker))
                {
                    ProfileMods.RejectLink(marker);
                    ProfileFiles.Replace(temporary, marker);
                }
                else File.Move(temporary, marker);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        internal static string Apply(string directory, Action<string> warn)
            => Apply(directory, warn, Directory.Move);

        internal static string Apply(string directory, Action<string> warn, Action<string, string> move)
        {
            string name = Pending(directory);
            if (name == null) return null;
            string root = Root(directory);
            string source = Source(root, name);
            string previous = Path.Combine(root, ProfileMods.NewName());
            string staged = previous + ".partial";
            ProfileMods.CopyDirectory(source, staged);
            bool hadProfile = Directory.Exists(directory);
            if (hadProfile)
            {
                ProfileMods.RejectLink(directory);
                ProfileMods.MoveDirectory(directory, previous, move);
            }
            try { ProfileMods.MoveDirectory(staged, directory, move); }
            catch
            {
                if (hadProfile && !Directory.Exists(directory)) ProfileMods.MoveDirectory(previous, directory, move);
                throw;
            }
            // If power is lost between moves, the request and source remain.
            // Retrying is safe, and any previous profile is still in Backups.
            Schedule(directory, null);
            warn("Restored " + name + (hadProfile ? ". Previous profile kept at " + previous : "."));
            return name;
        }
    }
}
