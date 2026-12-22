using System;
using System.IO;
using System.Reflection;
using System.Threading;

namespace DuskersAPI
{
    /// <summary>Opt into an isolated game profile for the rest of this process.</summary>
    public static class ModdedRun
    {
        private static Thread startupThread;
        private static volatile string profile;

        public static bool IsActive => profile != null;
        public static string ProfileDirectory => profile;

        internal static void BeginStartup() => startupThread = Thread.CurrentThread;
        internal static void EndStartup() => startupThread = null;

        /// <summary>
        /// Call from a dependent plugin's Awake before accessing game data.
        /// If activation throws, leave gameplay changes disabled.
        /// </summary>
        public static void Enable()
        {
            if (IsActive) return;
            if (Thread.CurrentThread != startupThread)
                throw new InvalidOperationException("Enable a modded run in plugin Awake, before game startup.");

            // The game caches file paths in these instances. Redirecting only future
            // lookups would mix two profiles if another plugin already opened one.
            if (GameSaveFile.Instance != null || UniverseSaveFile.Instance != null ||
                HasInstance(typeof(GalaxySaveFile), "_settingFileInstance") ||
                HasInstance(typeof(ConfigFile), "_configFile"))
                throw new InvalidOperationException("Duskers already opened a profile. Restart before enabling mods.");

            string original = GameFileHelper.GetBaseGameFileLocation();
            if (string.IsNullOrEmpty(original) || !Path.IsPathRooted(original))
                throw new InvalidOperationException("Cannot locate the Duskers profile.");
            string directory = Path.GetFullPath(original)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + "-Modded";
            var folder = Directory.CreateDirectory(directory);
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The modded profile must be a separate directory: " + directory);

            // Publish a single switch only after all protections are installed.
            RunProtection.Install();
            profile = directory;
        }

        private static bool HasInstance(Type type, string name)
        {
            var field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null) throw new MissingFieldException(type.FullName, name);
            return field.GetValue(null) != null;
        }
    }
}
