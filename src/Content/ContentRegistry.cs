using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    public static class ContentId
    {
        internal static bool Part(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 160) return false;
            foreach (char c in value)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' ||
                    c == '-' || c == '_' || c == '.')) return false;
            return true;
        }

        public static string Create(string pluginId, string name)
        {
            if (!Part(pluginId) || !Part(name))
                throw new ArgumentException("Use letters, digits, dashes, dots or underscores in each part of a content ID.");
            return pluginId + ":" + name;
        }

        public static bool IsValid(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            int colon = id.IndexOf(':');
            return colon > 0 && Part(id.Substring(0, colon)) && Part(id.Substring(colon + 1));
        }
    }

    public sealed partial class ModContext
    {
        public string ContentIdFor(string name) => ContentId.Create(Id, name);

        /// <summary>Derive a repeatable independent seed for one named stream.</summary>
        public int Seed(string stream, int worldSeed) => SeedFor(Id, stream, worldSeed);

        internal static int SeedFor(string owner, string stream, int worldSeed)
        {
            if (string.IsNullOrEmpty(stream)) throw new ArgumentException("Name the random stream.");
            unchecked
            {
                uint seed = 2166136261U ^ (uint)worldSeed;
                foreach (char c in owner + "\0" + stream) seed = (seed ^ c) * 16777619U;
                return (int)seed;
            }
        }
    }

    /// <summary>Resolves on demand, including when a provider was removed or an override was withdrawn.</summary>
    public sealed class ContentRef<T> where T : class
    {
        private readonly ContentRegistry<T> table;
        private readonly T fallback;
        public string Id { get; }
        public bool IsMissing => table.Get(Id) == null;
        public T Value => table.Get(Id) ?? fallback;

        internal ContentRef(ContentRegistry<T> table, string id, T fallback)
        {
            if (!ContentId.IsValid(id)) throw new ArgumentException("Expected plugin.id:name.", nameof(id));
            this.table = table;
            this.fallback = fallback;
            Id = id;
        }
    }

    /// <summary>A namespaced table for definitions, behaviors or other mod resources.</summary>
    public sealed class ContentRegistry<T> where T : class
    {
        private sealed class Entry
        {
            internal string Owner;
            internal T Value;
            internal bool IsOverride;
            internal int Priority;
        }

        private readonly Dictionary<string, List<Entry>> entries =
            new Dictionary<string, List<Entry>>(StringComparer.Ordinal);

        public string[] Ids
        {
            get
            {
                var ids = new List<string>();
                foreach (var pair in entries)
                    if (Get(pair.Key) != null) ids.Add(pair.Key);
                ids.Sort(StringComparer.Ordinal);
                return ids.ToArray();
            }
        }

        public T Get(string id)
        {
            if (id == null || !entries.TryGetValue(id, out var list)) return null;
            // Overrides are dormant while the original provider is absent.
            return list[list.Count - 1].IsOverride ? null : list[0].Value;
        }

        public ContentRef<T> Reference(string id, T fallback = null) => new ContentRef<T>(this, id, fallback);

        /// <summary>List providers in precedence order, including dormant overrides.</summary>
        public string[] Providers(string id)
        {
            if (!entries.TryGetValue(id, out var list)) return new string[0];
            return list.ConvertAll(e => e.Owner).ToArray();
        }

        public IDisposable Register(ModContext owner, string name, T value)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            return Add(owner, owner.ContentIdFor(name), value, false, 0);
        }

        public IDisposable Override(ModContext owner, string id, T value, int priority = 0)
        {
            if (!ContentId.IsValid(id)) throw new ArgumentException("Expected plugin.id:name.", nameof(id));
            return Add(owner, id, value, true, priority);
        }

        private IDisposable Add(ModContext owner, string id, T value, bool replace, int priority)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            owner.Check();
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (!entries.TryGetValue(id, out var list)) entries.Add(id, list = new List<Entry>());
            foreach (var other in list)
                if (other.Owner == owner.Id)
                    throw new InvalidOperationException(owner.Id + " already registered " + id + ".");
            var entry = new Entry { Owner = owner.Id, Value = value, IsOverride = replace, Priority = priority };
            list.Add(entry);
            list.Sort(Compare);
            owner.RecordContent(id, 1);
            return owner.OnDispose(() =>
            {
                list.Remove(entry);
                if (list.Count == 0) entries.Remove(id);
                owner.RecordContent(id, -1);
            });
        }

        private static int Compare(Entry left, Entry right)
        {
            if (left.IsOverride != right.IsOverride) return left.IsOverride ? -1 : 1;
            int order = right.Priority.CompareTo(left.Priority);
            return order != 0 ? order : string.CompareOrdinal(left.Owner, right.Owner);
        }

        /// <summary>Parse and validate a whole file. Roll back the batch if registration fails.</summary>
        public IDisposable Load(ModContext owner, string path, ContentSchema schema, Func<ContentRow, T> create)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (schema == null) throw new ArgumentNullException(nameof(schema));
            if (create == null) throw new ArgumentNullException(nameof(create));
            owner.Check();
            var rows = schema.Read(path);
            var batch = new List<IDisposable>();
            Action release = () =>
            {
                for (int i = batch.Count - 1; i >= 0; i--) batch[i].Dispose();
                batch.Clear();
            };
            foreach (var row in rows)
            {
                try
                {
                    T value = create(row);
                    batch.Add(row.OverrideId == null ? Register(owner, row.Name, value) :
                        Override(owner, row.OverrideId, value, row.Priority));
                }
                catch (Exception error)
                {
                    release();
                    throw row.Error(error.Message, error);
                }
            }
            return owner.OnDispose(release);
        }
    }
}
