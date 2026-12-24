using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Bootstrap;

namespace DuskersAPI
{
    public enum SaveScope { Profile, Campaign, Mission }

    /// <summary>One loaded plugin's records in a specific profile, campaign or mission.</summary>
    public sealed class ModStorage
    {
        private static readonly Dictionary<string, StorageRecord> mission = new Dictionary<string, StorageRecord>();
        private static readonly HashSet<string> migrating = new HashSet<string>();
        private readonly string root;
        private readonly int generation = ModdedRun.Generation;
        public string OwnerId { get; }
        public SaveScope Scope { get; }
        public string ScopeId { get; }

        /// <summary>Open on the main thread from Start or later. Reopen after a scope change.</summary>
        public static ModStorage Open(string pluginId, SaveScope scope)
        {
            if (Api.IsReady) GameThread.Require();
            if (string.IsNullOrEmpty(pluginId) || !Chainloader.PluginInfos.ContainsKey(pluginId))
                throw new ArgumentException("Use the GUID of a loaded BepInEx plugin.", nameof(pluginId));
            return new ModStorage(ModdedRun.RequireProfile(), pluginId, scope);
        }

        private ModStorage(string path, string owner, SaveScope scope)
        {
            root = path;
            OwnerId = owner;
            Scope = scope;
            ScopeId = CurrentId();
            if (ScopeId == null) throw new InvalidOperationException("No active " + scope + ".");
        }

        private string CurrentId()
        {
            switch (Scope)
            {
                case SaveScope.Profile: return "profile";
                case SaveScope.Campaign: return Campaign.Id;
                case SaveScope.Mission: return Mission.Id;
                default: throw new ArgumentOutOfRangeException(nameof(Scope));
            }
        }

        public bool IsCurrent => generation == ModdedRun.Generation && ModdedRun.ProfileDirectory == root &&
            CurrentId() == ScopeId;

        private string Address(string key)
        {
            if (Api.IsReady) GameThread.Require();
            if (!IsCurrent) throw new InvalidOperationException("This storage scope has expired.");
            if (string.IsNullOrEmpty(key) || key.Length > 200)
                throw new ArgumentException("Use a key of 1 to 200 characters.", nameof(key));
            // Encode the tuple so separators and differences in case can never alias a path.
            return StorageRecord.Address(OwnerId, Scope, ScopeId, key);
        }

        /// <summary>Read UTF-8 text or null when absent. Migrate one version per callback.</summary>
        public string Read(string key, int schema = 1, Func<int, string, string> migrate = null)
        {
            if (schema < 1) throw new ArgumentOutOfRangeException(nameof(schema));
            string address = Address(key);
            var record = Load(address);
            if (record == null || record.Value == null) return null;
            if (record.Schema == schema) return record.Value;
            if (record.Schema > schema || migrate == null)
                throw new InvalidDataException("Stored schema " + record.Schema + " differs from requested " + schema + ".");
            if (!migrating.Add(address)) throw new InvalidOperationException("Recursive migration.");
            string value = record.Value;
            try
            {
                for (int version = record.Schema; version < schema; version++)
                    value = migrate(version, value) ?? throw new InvalidDataException("Migration returned null.");
            }
            finally { migrating.Remove(address); }

            // Recheck the scope in case a callback changed the campaign. Commit only the final value.
            Write(key, value, schema);
            return value;
        }

        public void Write(string key, string value, int schema = 1)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (schema < 1) throw new ArgumentOutOfRangeException(nameof(schema));
            string address = Address(key);
            var old = Load(address);
            if (old != null && old.Schema > schema)
                throw new InvalidDataException("Refusing to overwrite a newer schema.");
            Store(address, new StorageRecord(schema, value));
        }

        public void Remove(string key)
        {
            // A tombstone keeps recovery from resurrecting a deleted value.
            string address = Address(key);
            if (Load(address)?.Value != null) Store(address, new StorageRecord(0, null));
        }

        private StorageRecord Load(string address)
        {
            if (Scope != SaveScope.Mission) return StorageRecord.Load(root, address);
            mission.TryGetValue(address, out var record);
            return record;
        }

        private void Store(string address, StorageRecord record)
        {
            if (migrating.Contains(address)) throw new InvalidOperationException("Record is being migrated.");
            if (Scope != SaveScope.Mission) record.Save(root, address);
            else if (record.Value == null) mission.Remove(address);
            else mission[address] = record;
        }

        internal static void EndMission() => mission.Clear();
    }
}
