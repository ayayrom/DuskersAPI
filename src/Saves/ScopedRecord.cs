using System;
using System.IO;

namespace DuskersAPI
{
    // Published snapshots are immutable. Build edits on a copy and recheck the
    // scope and revision after any plugin callback, before publishing a write.
    internal sealed class ScopedRecord
    {
        private readonly string name;
        private readonly SaveScope scope;
        private ModStorage store;
        private ContentState snapshot;

        internal ScopedRecord(string name, SaveScope scope = SaveScope.Campaign)
        {
            this.name = name;
            this.scope = scope;
        }

        internal ContentState Read()
        {
            if (!GameThread.IsCurrent || !Api.IsReady || (scope == SaveScope.Campaign && Campaign.Id == null) ||
                (scope == SaveScope.Mission && Mission.Id == null)) return null;
            if (store != null && store.IsCurrent) return snapshot;
            var next = ModStorage.Open(Plugin.PluginId, scope);
            string data = next.Read(name);
            string id = ContentId.Create(Plugin.PluginId, name);
            var loaded = data == null ? new ContentState(id) : ContentState.Parse(data);
            if (loaded.Id != id || loaded.Schema != 1) throw new InvalidDataException("Unexpected record " + id);
            store = next;
            return snapshot = loaded;
        }

        internal static ContentState Copy(ContentState source) => ContentState.Parse(source.Serialize());

        internal bool Save(ContentState before, ContentState draft)
        {
            if (before == null || Read() != before || draft == before || draft.Id != before.Id) return false;
            store.Write(name, draft.Serialize());
            snapshot = draft;
            return true;
        }

        internal static ActionResult Expired() => ActionResult.Reject("The save or its contents changed.", ActionStatus.Stale);
    }
}
