using System;
using System.IO;
using System.Reflection;

namespace DuskersAPI
{
    /// <summary>DuskersAPI isolates the game profile automatically when it loads.</summary>
    public static class ModdedRun
    {
        private static volatile string profile;

        public static bool IsActive => profile != null;
        public static string ProfileDirectory => profile;

        /// <summary>Compatibility check for plugins written before automatic activation.</summary>
        public static void Enable() => RequireProfile();

        internal static string RequireProfile() => profile ??
            throw new InvalidOperationException("DuskersAPI blocked access to the vanilla profile during startup.");

        internal static void Initialize()
        {
            if (IsActive) return;

            // Unity can open saves before Start runs, even when startup fails.
            // Guard subsequent requests before checking or creating the new folder.
            string original = GameFileHelper.GetBaseGameFileLocation();
            RunProtection.Install();

            // The game caches file paths in these instances. Redirecting only future
            // lookups would mix two profiles if another plugin already opened one.
            if (GameSaveFile.Instance != null || UniverseSaveFile.Instance != null ||
                HasInstance(typeof(GalaxySaveFile), "_settingFileInstance") ||
                HasInstance(typeof(ConfigFile), "_configFile"))
                throw new InvalidOperationException("Duskers already opened a profile. Restart before enabling mods.");

            if (string.IsNullOrEmpty(original) || !Path.IsPathRooted(original))
                throw new InvalidOperationException("Cannot locate the Duskers profile.");
            string directory = Path.GetFullPath(original)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + "-Modded";
            var folder = Directory.CreateDirectory(directory);
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The modded profile must be a separate directory: " + directory);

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
