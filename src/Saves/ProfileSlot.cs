using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Bootstrap;

namespace DuskersAPI
{
    public static partial class ModdedRun
    {
        private static volatile string sessionDirectory;
        internal static int Generation { get; private set; }

        /// <summary>The modded launch directory, even during a temporary session.</summary>
        public static string RootDirectory => ProfileDirectory == null ? null : directory;

        private static Dictionary<string, Version> LoadedPlugins()
        {
            var plugins = new Dictionary<string, Version>(StringComparer.Ordinal);
            foreach (var info in Chainloader.PluginInfos.Values)
                plugins.Add(info.Metadata.GUID, info.Metadata.Version);
            return plugins;
        }

        // Never accept a save path from a peer. A session always has exactly two local
        // path components and cannot select the base profile or another game's files.
        private static string Folder(string group, Guid slot)
        {
            if (string.IsNullOrEmpty(group) || group.Length > 64 || slot == Guid.Empty)
                throw new ArgumentException("Supply a session group and a nonempty slot identifier.");
            foreach (char c in group)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-'))
                    throw new ArgumentException("Use letters, digits, hyphens and underscores for the session group.");
            string name = group.ToUpperInvariant();
            if (name == "CON" || name == "AUX" || name == "NUL" || name == "PRN" ||
                name == "DATA" || name == "ARCHIVE" || name == "GAMEBOARDS" || name == "SCREENSHOTS" ||
                name.Length == 4 && (name.StartsWith("LPT") || name.StartsWith("COM")) && char.IsDigit(name[3]))
                throw new ArgumentException("Use a dedicated session group.");
            var parent = Path.Combine(RootDirectory, group);
            Directory.CreateDirectory(parent);
            ProfileMods.RejectLink(parent);
            return Path.Combine(parent, slot.ToString("N"));
        }

        private static void RejectLinks(string folder)
        {
            var pending = new Stack<string>();
            pending.Push(ProfileMods.FileSystemPath(folder));
            while (pending.Count > 0)
                foreach (string path in Directory.GetFileSystemEntries(pending.Pop()))
                {
                    ProfileMods.RejectLink(path);
                    string actual = ProfileMods.FileSystemPath(path);
                    if (Directory.Exists(actual)) pending.Push(actual);
                }
        }

        internal static IDisposable Enter(string group, Guid slot, Action<string> warn)
        {
            RequireProfile();
            if (sessionDirectory != null) throw new InvalidOperationException("A session profile is already open.");
            string path = Folder(group, slot);
            string restored = ProfileRestore.Apply(path, warn);
            Directory.CreateDirectory(path);
            ProfileMods.RejectLink(path);
            RejectLinks(path);
            string backup = ProfileMods.Check(path, LoadedPlugins(), out string warning);
            var previous = new PreviousProfile(BackupDirectory, CompatibilityWarning, RestoredFrom);
            Switch(path, backup, warning, restored);
            return previous;
        }

        private static void Switch(string path, string backup, string warning, string restored)
        {
            sessionDirectory = path;
            Generation++;
            BackupDirectory = backup;
            CompatibilityWarning = warning;
            RestoredFrom = restored;
            ModStorage.EndMission();
        }

        private sealed class PreviousProfile : IDisposable
        {
            private readonly string backup, warning, restored;
            private bool closed;
            internal PreviousProfile(string backup, string warning, string restored)
            { this.backup = backup; this.warning = warning; this.restored = restored; }

            public void Dispose()
            {
                if (closed) return;
                closed = true;
                Switch(null, backup, warning, restored);
            }
        }
    }
}
