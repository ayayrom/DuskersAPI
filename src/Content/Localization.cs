using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DuskersAPI
{
    /// <summary>Translations for mod content, independent of the operating system locale.</summary>
    public static class Localization
    {
        private static readonly Dictionary<string, string> translations =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private static string language = string.IsNullOrEmpty(CultureInfo.CurrentUICulture.Name) ?
            "en" : CultureInfo.CurrentUICulture.Name.ToLowerInvariant();

        public static GameEvent<Change<string>> Changed { get; } = new GameEvent<Change<string>>("language.changed");
        public static string Language => language;
        internal static int Revision { get; private set; }

        private static string Tag(string tag)
        {
            if (string.IsNullOrEmpty(tag) || tag.Length > 48) throw new ArgumentException("Supply a language tag.");
            tag = tag.Replace('_', '-').ToLowerInvariant();
            foreach (string part in tag.Split('-'))
            {
                if (part.Length == 0 || part.Length > 8) throw new ArgumentException("Invalid language tag.");
                foreach (char c in part)
                    if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9')) throw new ArgumentException("Invalid language tag.");
            }
            return tag;
        }

        public static void Select(string locale)
        {
            if (Api.IsReady) GameThread.Require();
            string next = Tag(locale);
            if (next == language) return;
            string before = language;
            language = next;
            Revision++;
            Changed.Raise(new Change<string>(before, next));
        }

        public static IDisposable Register(ModContext owner, string locale, IDictionary<string, string> entries)
        {
            if (owner == null || entries == null) throw new ArgumentNullException();
            owner.Check();
            string tag = Tag(locale) + "/";
            var batch = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in entries)
            {
                string key = tag + owner.ContentIdFor(pair.Key);
                if (pair.Value == null || translations.ContainsKey(key))
                    throw new ArgumentException("Duplicate or missing translation " + key);
                batch.Add(key, pair.Value);
            }
            foreach (var pair in batch) translations.Add(pair.Key, pair.Value);
            Revision++;
            return owner.OnDispose(() =>
            {
                foreach (var key in batch.Keys) translations.Remove(key);
                Revision++;
            });
        }

        /// <summary>One key=value per line. Blank lines and lines starting with # are ignored.</summary>
        public static IDisposable Load(ModContext owner, string locale, string path)
        {
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            int number = 0;
            foreach (string line in File.ReadAllLines(path))
            {
                number++;
                string row = line.TrimStart();
                if (row.Length == 0 || row[0] == '#') continue;
                int split = row.IndexOf('=');
                string key = split < 0 ? "" : row.Substring(0, split).Trim();
                if (!ContentId.Part(key) || entries.ContainsKey(key))
                    throw new InvalidDataException(path + "(" + number + "): expected a unique key=value.");
                entries.Add(key, row.Substring(split + 1).Replace("\\n", "\n"));
            }
            return Register(owner, locale, entries);
        }

        public static string Text(string id, string fallback = null)
        {
            if (!ContentId.IsValid(id)) return fallback ?? id ?? "";
            string tag = language;
            while (true)
            {
                if (translations.TryGetValue(tag + "/" + id, out var value)) return value;
                int index = tag.LastIndexOf('-');
                if (index < 0) break;
                tag = tag.Substring(0, index);
            }
            return translations.TryGetValue("en/" + id, out var english) ? english : fallback ?? id;
        }
    }
}
