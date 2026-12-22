using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DuskersAPI
{
    /// <summary>Portable, inert state. Store namespaced IDs instead of assembly or Unity object references.</summary>
    public sealed class ContentState
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly SortedDictionary<string, string> fields =
            new SortedDictionary<string, string>(StringComparer.Ordinal);

        public string Id { get; }
        public int Schema { get; }
        public string[] Keys
        {
            get
            {
                var keys = new string[fields.Count];
                fields.Keys.CopyTo(keys, 0);
                return keys;
            }
        }

        public string this[string key]
        {
            get => fields.TryGetValue(key, out var value) ? value : null;
            set
            {
                if (string.IsNullOrEmpty(key)) throw new ArgumentException("A field needs a name.");
                if (value == null) fields.Remove(key);
                else fields[key] = value;
            }
        }

        public ContentState(string id, int schema = 1)
        {
            if (!ContentId.IsValid(id)) throw new ArgumentException("Expected plugin.id:name.", nameof(id));
            if (schema < 1) throw new ArgumentOutOfRangeException(nameof(schema));
            Id = id;
            Schema = schema;
        }

        public int Integer(string key, int missing = 0) =>
            this[key] == null ? missing : int.Parse(this[key], NumberStyles.Integer, CultureInfo.InvariantCulture);
        public float Number(string key, float missing = 0) =>
            this[key] == null ? missing : float.Parse(this[key], NumberStyles.Float, CultureInfo.InvariantCulture);
        public void Set(string key, int value) => this[key] = value.ToString(CultureInfo.InvariantCulture);
        public void Set(string key, float value) => this[key] = value.ToString("R", CultureInfo.InvariantCulture);

        public ContentRef<T> Resolve<T>(ContentRegistry<T> registry, T fallback = null) where T : class =>
            registry.Reference(Id, fallback);

        public string Serialize()
        {
            var result = new StringBuilder(Id).Append('|').Append(Schema.ToString(CultureInfo.InvariantCulture));
            foreach (var pair in fields)
                result.Append('|').Append(Convert.ToBase64String(Utf8.GetBytes(pair.Key))).Append(':')
                    .Append(Convert.ToBase64String(Utf8.GetBytes(pair.Value)));
            return result.ToString();
        }

        public static ContentState Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            string[] parts = text.Split('|');
            if (parts.Length < 2 || !ContentId.IsValid(parts[0]) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int schema) || schema < 1)
                throw new InvalidDataException("Invalid content ID or schema.");
            var state = new ContentState(parts[0], schema);
            for (int i = 2; i < parts.Length; i++)
            {
                int split = parts[i].IndexOf(':');
                if (split <= 0) throw new InvalidDataException("Invalid content field.");
                string key = Utf8.GetString(Convert.FromBase64String(parts[i].Substring(0, split)));
                if (string.IsNullOrEmpty(key) || state.fields.ContainsKey(key))
                    throw new InvalidDataException("Duplicate or empty content field.");
                state[key] = Utf8.GetString(Convert.FromBase64String(parts[i].Substring(split + 1)));
            }
            return state;
        }
    }
}
