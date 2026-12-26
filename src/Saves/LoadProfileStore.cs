using System;
using System.Collections.Generic;
using System.IO;

namespace DuskersAPI
{
    // Shared source for the BepInEx preloader and the API. The preloader must never
    // initialize the game, load the API plugin early or open the player's saves.
    internal sealed class LoadProfileStore
    {
        internal const string ApiId = "ayayrom.duskers.api";
        internal const string CatalogKey = ApiId + ".profiles.catalog";
        internal const string ActiveKey = ApiId + ".profiles.active";
        internal const string WarningKey = ApiId + ".profiles.warning";
        private const string Header = "DuskersAPI load profile v1";
        private const string Prefix = "set-";
        private readonly string root;
        private string Selector => Path.Combine(root, "selected.txt");

        internal LoadProfileStore(string config)
        {
            root = Path.Combine(config, "DuskersAPI-profiles");
            CheckPath(root);
        }

        private static void CheckPath(string path)
        {
            if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Refusing a linked load profile path.");
        }

        private static bool LetterOrDigit(char c) =>
            c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9';

        private static bool ValidName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 40 || name.Trim() != name) return false;
            foreach (var c in name)
                if (!LetterOrDigit(c) && c != ' ' && c != '-' && c != '_') return false;
            return true;
        }

        private static bool ValidId(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            foreach (var c in id)
                if (!LetterOrDigit(c) && c != '.' && c != '-' && c != '_') return false;
            return true;
        }

        internal string[] Names()
        {
            CheckPath(root);
            if (!Directory.Exists(root)) return new string[0];
            var names = new List<string>();
            foreach (var file in Directory.GetFiles(root, Prefix + "*.list"))
            {
                var name = Path.GetFileNameWithoutExtension(file).Substring(Prefix.Length);
                if (ValidName(name)) names.Add(name);
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names.ToArray();
        }

        private string Canonical(string name)
        {
            if (!ValidName(name)) throw new ArgumentException("Use 1 to 40 letters, digits, spaces, - or _.");
            foreach (var existing in Names())
                if (string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)) return existing;
            return name;
        }

        private string FileFor(string name)
        {
            var path = Path.Combine(root, Prefix + Canonical(name) + ".list");
            CheckPath(path);
            return path;
        }

        internal string Selected()
        {
            CheckPath(root);
            CheckPath(Selector);
            if (!File.Exists(Selector)) return null;
            var lines = File.ReadAllLines(Selector);
            if (lines.Length != 1 || !ValidName(lines[0])) throw new InvalidDataException("Invalid load profile selection.");
            return Canonical(lines[0]);
        }

        internal void Select(string name)
        {
            CheckPath(root);
            CheckPath(Selector);
            if (name == null)
            {
                if (File.Exists(Selector)) File.Delete(Selector);
                return;
            }
            Read(name);
            Write(Selector, new[] { Canonical(name) });
        }

        private void Write(string path, string[] lines)
        {
            Directory.CreateDirectory(root);
            CheckPath(root);
            CheckPath(path);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temp, lines);
                if (File.Exists(path)) ProfileFiles.Replace(temp, path);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal void Save(string name, IEnumerable<string> plugins)
        {
            if (plugins == null) throw new ArgumentNullException(nameof(plugins));
            var entries = new HashSet<string>(StringComparer.Ordinal) { ApiId };
            foreach (var id in plugins)
            {
                if (!ValidId(id)) throw new ArgumentException("Invalid BepInEx plugin ID.");
                entries.Add(id);
            }
            var lines = new List<string>();
            foreach (var id in entries) lines.Add("+" + id);
            lines.Sort(StringComparer.Ordinal);
            lines.Insert(0, Header);
            lines.Add("end");
            Write(FileFor(name), lines.ToArray());
        }

        internal string[] Read(string name)
        {
            var lines = File.ReadAllLines(FileFor(name));
            if (lines.Length < 3 || lines[0] != Header || lines[lines.Length - 1] != "end")
                throw new InvalidDataException("Incomplete load profile.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 1; i < lines.Length - 1; i++)
            {
                var line = lines[i];
                if (line.Length < 2 || line[0] != '+' || !ValidId(line.Substring(1)) || !ids.Add(line.Substring(1)))
                    throw new InvalidDataException("Invalid plugin entry.");
            }
            if (!ids.Contains(ApiId)) throw new InvalidDataException("Load profile is missing DuskersAPI.");
            return Sorted(ids);
        }

        internal void Delete(string name)
        {
            string path = FileFor(name);
            if (string.Equals(Selected(), name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Select all plugins or another profile before deleting.");
            File.Delete(path);
        }

        internal static string[] Sorted(IEnumerable<string> ids)
        {
            var list = new List<string>(ids);
            list.Sort(StringComparer.Ordinal);
            return list.ToArray();
        }

        internal static string[] Resolve(IEnumerable<string> ids, IDictionary<string, string[]> required)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Queue<string>(ids);
            pending.Enqueue(ApiId);
            while (pending.Count > 0)
            {
                string id = pending.Dequeue();
                if (!seen.Add(id) || !required.TryGetValue(id, out var dependencies)) continue;
                foreach (var dependency in dependencies) pending.Enqueue(dependency);
            }
            return Sorted(seen);
        }
    }
}
