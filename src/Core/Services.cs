using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    /// <summary>Share typed services. Consumers reference a common interface assembly.</summary>
    public static class Services
    {
        private static readonly Dictionary<string, object> entries = new Dictionary<string, object>(StringComparer.Ordinal);
        public static int Count => entries.Count;

        public static IDisposable Provide<T>(ModContext owner, string name, T service) where T : class
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            owner.Check();
            if (service == null) throw new ArgumentNullException(nameof(service));
            if (string.IsNullOrEmpty(name) || name.Contains(":")) throw new ArgumentException("Supply a service name.");
            string id = owner.Id + ":" + name;
            if (entries.ContainsKey(id)) throw new InvalidOperationException("Service already registered: " + id);
            entries.Add(id, service);
            return owner.OnDispose(() => entries.Remove(id));
        }

        /// <summary>Look up plugin.id:name. Returns null for missing or incompatible services.</summary>
        public static T Find<T>(string id) where T : class
        {
            if (Api.IsReady) GameThread.Require();
            return id != null && entries.TryGetValue(id, out var value) ? value as T : null;
        }
    }
}
