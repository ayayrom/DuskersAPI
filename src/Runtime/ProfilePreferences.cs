using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    // BootScreen checks for a fresh save and runs migrations before it reads
    // options (including sound and background mode). Plugin.Start is too late.
    [HarmonyPatch(typeof(SaveUpgrader), nameof(SaveUpgrader.Upgrade))]
    internal static class ProfilePreferences
    {
        private static void Postfix() => Load(ModdedRun.VanillaDirectory);

        internal static void Load(string source)
        {
            if (!Directory.Exists(source)) return;
            Import(source, "gamesave.txt", (from, to) => Settings(from, false));
            Import(source, "config.txt", (from, to) => Settings(from, true));
            Import(source, "dronenames.txt", Names);
            Import(source, "GameBoards", Boards);
        }

        private static void Import(string source, string name, Action<string, string> apply, string target = null)
        {
            try
            {
                string from = ProfileMods.FileSystemPath(Path.Combine(source, name));
                if (!File.Exists(from) && !Directory.Exists(from)) return;
                ProfileMods.RejectLink(source);
                ProfileMods.RejectLink(from);
                string to = ProfileMods.FileSystemPath(Path.Combine(target ?? ModdedRun.ProfileDirectory, name));
                if (File.Exists(to) || Directory.Exists(to)) ProfileMods.RejectLink(to);
                apply(from, to);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is InvalidDataException || error is ArgumentException)
            {
                Debug.LogWarning("DuskersAPI could not import " + name + " from " + source + ": " + error.Message);
            }
        }

        // gamesave.txt also holds progress, statistics and universe identifiers.
        // Neither the game nor our record of inherited values gets any of those.
        private static readonly HashSet<string> Flags = new HashSet<string>((
            "O_CB Q_STALE Q_DIST Q_STATIC_HONLY Q_STATIC_H D_ANSHP O_RFS O_AHM O_DBG O_RIB HNT_DISABLE " +
            "INSHIFTVIEW D_RAD D_VENT D_BLKDRONE D_BLKOBJ_F D_BLKOBJ_O D_ENMYREC DIFF_GLXY DIFF_W_AR " +
            "D_ENMYRST D_SFTRST D_ABN_RVT MSG_SUP_DISDRONEWARN HARD").Split(' '));
        private static readonly HashSet<string> Levels = new HashSet<string>(
            "Q_NOISE Q_VSYNC P_FARVIEW P_QG P_QWO DIFF_SLIME DIFF_UPG DIFF_SCRAP".Split(' '));
        private static readonly HashSet<string> Volumes = new HashSet<string>(
            "VOL_MASTER VOL_ALERTS VOL_REMOTE VOL_AMBIENCE VOL_SCHEMATIC VOL_INTERFACE VOL_CALLSIGNAL".Split(' '));

        private static bool Option(string key, string value)
        {
            if (Flags.Contains(key)) return bool.TryParse(value, out _);
            if (Volumes.Contains(key))
                return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float volume)
                    && !float.IsInfinity(volume) && !float.IsNaN(volume);
            if (!int.TryParse(value, out int level) || level < 0) return false;
            if (key == "SKN") return level <= 1;
            if (key == "O_UI_SCALE") return level <= 3;
            return Levels.Contains(key) && level <= 2;
        }

        private static Dictionary<string, string> Parse(string[] lines, bool config)
        {
            var result = new Dictionary<string, string>();
            foreach (string line in lines)
            {
                int split = line.IndexOf('=');
                if (split < 1) continue;
                string key = line.Substring(0, split).Trim();
                string value = line.Substring(split + 1).Trim();
                if (key.Length == 0 || key.StartsWith("#") || result.ContainsKey(key)) continue;
                if (config || Option(key, value)) result.Add(key, value);
            }
            return result;
        }

        private static void Settings(string path, bool config)
        {
            string record = config ? "inherited-config" : "inherited-options";
            var storage = ModStorage.Open(Plugin.PluginId, SaveScope.Profile);
            string previous = storage.Read(record);
            var prior = Parse((previous ?? "").Split('\n'), config);
            var snapshot = new List<string>();
            bool batch = false;
            try
            {
                foreach (var pair in Parse(File.ReadAllLines(path), config))
                {
                    string key = pair.Key;
                    snapshot.Add(key + "=" + pair.Value);
                    string local = config ? (ConfigFile.HasSetting(key) ? ConfigFile.GetSetting(key) : null)
                        : GameSaveFile.Get<string>(key);
                    if (local == pair.Value) continue;
                    // The menu creates the default skin even without a player selection.
                    if (prior.TryGetValue(key, out string old) ? local != old :
                        local != null && (config || key != "SKN" || local != "0")) continue;
                    if (config) ConfigFile.SaveSetting(key, pair.Value);
                    else
                    {
                        if (!batch) { GameSaveFile.BeginBatch(); batch = true; }
                        GameSaveFile.Save(key, pair.Value);
                    }
                }
            }
            finally { if (batch) GameSaveFile.EndBatch(); }
            Remember(storage, record, snapshot, previous);
        }

        private static void Remember(ModStorage storage, string key, List<string> lines, string previous)
        {
            string value = string.Join("\n", lines.ToArray());
            if (value != (previous ?? "")) storage.Write(key, value);
        }

        private static void Names(string from, string to)
        {
            const string key = "inherited-drone-names";
            var storage = ModStorage.Open(Plugin.PluginId, SaveScope.Profile);
            string previous = storage.Read(key);
            var prior = new HashSet<string>((previous ?? "").Split('\n'), StringComparer.OrdinalIgnoreCase);
            bool exists = File.Exists(to);
            var lines = exists ? new List<string>(File.ReadAllLines(to)) : new List<string>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in lines) names.Add(line.Trim());
            var snapshot = new List<string>();
            int count = lines.Count;
            foreach (string line in File.ReadAllLines(from))
            {
                string name = line.Trim();
                if (name.Length == 0 || name.StartsWith("#"))
                {
                    if (!exists) lines.Add(line);
                    continue;
                }
                snapshot.Add(name);
                if ((!exists || !prior.Contains(name)) && names.Add(name)) lines.Add(line);
            }
            if (lines.Count != count)
            {
                Write(to, temp => File.WriteAllLines(temp, lines.ToArray()));
                DroneNameGenerator.Reset();
            }
            Remember(storage, key, snapshot, previous);
        }

        private static string Digest(string path)
        {
            using (var hash = SHA256.Create())
            using (var file = File.OpenRead(path)) return Convert.ToBase64String(hash.ComputeHash(file));
        }

        private static void Boards(string from, string to)
        {
            foreach (string file in Directory.GetFiles(from, "*.xml"))
            {
                if (!string.Equals(Path.GetExtension(file), ".xml", StringComparison.OrdinalIgnoreCase)) continue;
                string name = Path.GetFileName(file);
                Directory.CreateDirectory(to);
                Import(from, name, Board, to);
            }
        }

        private static void Board(string from, string to)
        {
            var storage = ModStorage.Open(Plugin.PluginId, SaveScope.Profile);
            string key = "board-" + StorageRecord.Address(Plugin.PluginId, SaveScope.Profile, "board", Path.GetFileName(from));
            string previous = storage.Read(key);
            string source = Digest(from);
            string local = File.Exists(to) ? Digest(to) : null;
            if (local == previous && local != source) Write(to, temp => File.Copy(from, temp));
            if (source != previous) storage.Write(key, source);
        }

        internal static void Write(string path, Action<string> write)
        {
            string temp = ProfileMods.FileSystemPath(path + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                write(temp);
                if (File.Exists(path)) ProfileFiles.Replace(temp, path);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
