using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Bootstrap;

namespace DuskersAPI
{
    /// <summary>DuskersAPI isolates the game profile automatically when it loads.</summary>
    public static class ModdedRun
    {
        private static readonly object profileLock = new object();
        private static volatile string directory;
        private static volatile bool ready;
        private static volatile Exception failure;
        private static Action<string> logWarning;

        public static bool IsActive => directory != null && failure == null;
        /// <summary>Null while BepInEx is loading plugins. Available in Start after compatibility checks.</summary>
        public static string ProfileDirectory => IsActive && (ready || LoaderFinished()) ? RequireProfile() : null;
        /// <summary>Location of this launch's backup, or null if no backup was needed.</summary>
        public static string BackupDirectory { get; private set; }
        /// <summary>Missing plugins or version changes found before opening this profile.</summary>
        public static string CompatibilityWarning { get; private set; }
        public static string[] Backups => ProfileRestore.List(RequireProfile());
        public static string PendingRestore => ProfileRestore.Pending(RequireProfile());
        public static string RestoredFrom { get; private set; }

        /// <summary>Apply a completed backup on the next launch. Pass null to cancel.</summary>
        public static void ScheduleRestore(string backupName) => ProfileRestore.Schedule(RequireProfile(), backupName);

        /// <summary>Snapshot the active modded profile. Returns the completed backup directory.</summary>
        public static string Backup() => ProfileMods.Backup(RequireProfile());

        /// <summary>Compatibility check for plugins written before automatic activation.</summary>
        public static void Enable()
        {
            if (!IsActive) throw new InvalidOperationException("The modded profile is unavailable.", failure);
        }

        // The game can open its files before Unity calls Start, but plugins added
        // after our Awake are still missing from PluginInfos until Chainloader finishes.
        private static bool LoaderFinished() => (bool)PrivateField(typeof(Chainloader), "_loaded");

        internal static string RequireProfile()
        {
            if (ready) return directory;
            lock (profileLock)
            {
                if (ready) return directory;
                Enable();
                if (!LoaderFinished())
                    throw new InvalidOperationException("Wait until plugin Start before accessing game files.");
                try
                {
                    var plugins = new Dictionary<string, Version>(StringComparer.Ordinal);
                    foreach (var info in Chainloader.PluginInfos.Values)
                        plugins.Add(info.Metadata.GUID, info.Metadata.Version);
                    BackupDirectory = ProfileMods.Check(directory, plugins, out var warning);
                    CompatibilityWarning = warning;
                }
                catch (Exception error)
                {
                    failure = error;
                    throw;
                }
                ready = true;
                // A campaign can fail to load before Plugin.Start gets a chance to log.
                if (CompatibilityWarning != null)
                    logWarning(CompatibilityWarning + " Profile backed up to " + BackupDirectory +
                        ". Continuing with the current plugins.");
                logWarning = null;
                return directory;
            }
        }

        internal static void Initialize(Action<string> warn)
        {
            if (IsActive) return;

            // Unity can open saves before Start runs, even when startup fails.
            // Guard subsequent requests before checking or creating the new folder.
            string original = GameFileHelper.GetBaseGameFileLocation();
            RunProtection.Install();

            // The game caches file paths in these instances. Redirecting only future
            // lookups would mix two profiles if another plugin already opened one.
            if (GameSaveFile.Instance != null || UniverseSaveFile.Instance != null ||
                PrivateField(typeof(GalaxySaveFile), "_settingFileInstance") != null ||
                PrivateField(typeof(ConfigFile), "_configFile") != null)
                throw new InvalidOperationException("Duskers already opened a profile. Restart before enabling mods.");

            if (string.IsNullOrEmpty(original) || !Path.IsPathRooted(original))
                throw new InvalidOperationException("Cannot locate the Duskers profile.");
            string path = Path.GetFullPath(original)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + "-Modded";
            RestoredFrom = ProfileRestore.Apply(path, warn);
            var folder = Directory.CreateDirectory(path);
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The modded profile must be a separate directory: " + path);

            logWarning = warn;
            directory = path;
        }

        private static object PrivateField(Type type, string name)
        {
            var field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null) throw new MissingFieldException(type.FullName, name);
            return field.GetValue(null);
        }
    }
}
