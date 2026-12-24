using System;
using System.Collections.Generic;
using System.IO;

namespace DuskersAPI
{
    public sealed partial class Loadout
    {
        // Omit item.Data and all mod storage. A mod that wants to replicate a
        // private payload must explicitly register a multiplayer state provider.
        internal static void WriteShared(BinaryWriter w, Loadout bag)
        {
            w.Size(bag?.items.Count ?? 0, 4096);
            if (bag == null || bag.items.Count == 0) return;
            w.Label(bag.host.MissionId);
            foreach (var item in bag.items)
            {
                var row = item.Row;
                w.Label(row.Key);
                w.Label(row.Id);
                w.Write((int)row.Kind);
                w.Write(row.Count);
                w.Write(row.Host);
                w.Write(row.Slot);
                w.Write(row.Uses);
                w.Write(row.Charges);
                w.Write(row.Days);
                w.Write(row.Wear);
                w.Write(row.Armed);
                w.Write(row.Powered);
                w.Size(row.Mods.Count, 1024);
                foreach (string id in row.Mods) w.Label(id);
                w.Label(row.LastMission);
                w.Size(row.History.Count, 32);
                foreach (string line in row.History)
                {
                    w.Label(line.IndexOf(' ') == 32 ? line.Substring(0, 32) : "");
                    w.Write(line.EndsWith(" failed", StringComparison.Ordinal));
                }
            }
        }

        private static string Attempt(BinaryReader r)
        {
            string id = r.Label();
            if (id.Length == 0) return null;
            if (id.Length != 32 || !Array.TrueForAll(id.ToCharArray(), Uri.IsHexDigit))
                throw new InvalidDataException("Invalid mission attempt.");
            return id;
        }

        internal static Action PrepareShared(BinaryReader r, Loadout bag)
        {
            int count = r.Number(0, 4096);
            if (bag == null || !bag.IsCurrent || bag.editing)
            {
                if (count == 0 && bag == null) return () => { };
                throw new InvalidOperationException("No current campaign inventory.");
            }
            string attempt = count == 0 ? null : Attempt(r);
            string local = bag.host.MissionId;
            bool remap = local != null && attempt != null && attempt != local;
            var previous = new Dictionary<string, ModItem>();
            foreach (var item in bag.items) previous.Add(item.Key, item);
            var next = new List<ModItem>(count);
            var rows = new ItemData[count];
            var slots = new HashSet<string>();
            var keys = new HashSet<string>();
            for (int i = 0; i < count; i++)
            {
                string key = r.Label(), id = r.Label();
                var kind = r.Choice<ItemKind>();
                if (!ContentId.Part(key) || !keys.Add(key) || !ContentId.IsValid(id))
                    throw new InvalidDataException("Invalid or duplicate item identity.");
                var spec = Equipment.Items.Get(id);
                if (spec != null && spec.Kind != kind) throw new InvalidDataException("Different item definition.");
                if (!previous.TryGetValue(key, out var item) || item.Kind != kind || item.Id != id)
                    item = new ModItem(new ItemData { Key = key, Kind = kind, Id = id, Name = spec?.Name ?? id });
                next.Add(item);
                // Keep the existing handle, local data, active and cooldown clocks.
                var row = rows[i] = item.Row.Copy();
                row.Count = r.Number(1);
                row.Host = r.ReadInt32();
                row.Slot = r.Number(-1, 31);
                if ((kind == ItemKind.Material ? row.Slot != -1 : row.Count != 1) ||
                    row.Slot >= 0 && !slots.Add(kind + "/" + row.Host + "/" + row.Slot))
                    throw new InvalidDataException("Invalid equipment stack or duplicate slot.");
                row.Uses = r.Number();
                row.Charges = r.Number();
                row.Days = r.Number();
                row.Wear = r.Real(0, 1);
                row.Armed = r.Flag();
                row.Powered = r.Flag();
                row.Mods.Clear();
                int mods = r.Number(0, 1024);
                for (int j = 0; j < mods; j++)
                {
                    string mod = r.Label();
                    if (!ContentId.IsValid(mod)) throw new InvalidDataException("Invalid equipment modification.");
                    row.Mods.Add(mod);
                }
                row.LastMission = Attempt(r);
                if (remap && row.LastMission == attempt) row.LastMission = local;
                row.History.Clear();
                int history = r.Number(0, 32);
                for (int j = 0; j < history; j++)
                {
                    string mission = Attempt(r) ?? "map";
                    if (remap && mission == attempt) mission = local;
                    row.History.Add(mission + (r.Flag() ? " failed" : " activated"));
                }
            }
            return () =>
            {
                if (!bag.IsCurrent || bag.editing || bag.host.MissionId != local)
                    throw new InvalidOperationException("Campaign inventory has changed.");
                for (int i = 0; i < count; i++) next[i].Row = rows[i];
                bag.items = next;
            };
        }

        internal static void WriteClocks(BinaryWriter w, Loadout bag)
        {
            var timed = bag?.items.FindAll(item => item.IsActive || item.Cooldown > 0);
            w.Size(timed?.Count ?? 0, 4096);
            if (timed == null) return;
            foreach (var item in timed)
            {
                w.Label(item.Key);
                w.Write(item.Remaining);
                w.Write(item.Cooldown);
            }
        }

        internal static Action PrepareClocks(BinaryReader r, Loadout bag)
        {
            int count = r.Number(0, 4096);
            var times = new Dictionary<string, float[]>();
            for (int i = 0; i < count; i++)
            {
                string key = r.Label();
                if (!ContentId.Part(key) || times.ContainsKey(key)) throw new InvalidDataException("Invalid equipment clock.");
                times.Add(key, new[] { r.Real(0, float.MaxValue), r.Real(0, float.MaxValue) });
            }
            return () =>
            {
                if (bag == null) return;
                if (!bag.IsCurrent || bag.editing) throw new InvalidOperationException("Stale equipment clocks.");
                foreach (var item in bag.items)
                {
                    times.TryGetValue(item.Key, out var pair);
                    item.Row.Active = pair == null ? 0 : pair[0];
                    item.Row.Cooldown = pair == null ? 0 : pair[1];
                }
            };
        }
    }

    public static partial class Stories
    {
        internal static void WriteShared(BinaryWriter w)
        {
            var active = Array.FindAll(All, story => story.Current != null);
            w.Size(active.Length, 1024);
            foreach (var story in active)
            {
                var arc = story.Arc;
                var history = story.History;
                if (history.Length == 0 || history[0] != arc.First.Key)
                    throw new InvalidDataException("Invalid story origin.");
                w.Label(story.Id);
                w.Size(history.Length - 1, 255);
                for (int i = 1; i < history.Length; i++)
                {
                    var step = arc.Find(history[i - 1]);
                    int choice = step == null ? -1 : Array.IndexOf(step.Next, history[i]);
                    if (choice < 0) throw new InvalidDataException("Incompatible story branch.");
                    w.Write((byte)choice);
                }
                w.Write(story.Count);
            }
        }

        internal static Func<bool> PrepareShared(BinaryReader r)
        {
            int count = r.Number(0, 1024);
            var before = records.Read();
            if (before == null)
            {
                if (count != 0) throw new InvalidDataException("No story record for this campaign.");
                return () => false;
            }
            var draft = new ContentState(before.Id);
            foreach (string key in before.Keys)
                if (Arcs.Get(key) == null) draft[key] = before[key];
            for (int i = 0; i < count; i++)
            {
                string id = r.Label();
                var arc = ContentId.IsValid(id) ? Arcs.Get(id) : null;
                if (arc == null || draft[id] != null) throw new InvalidDataException("Missing or duplicate story definition.");
                var state = new ContentState(id);
                var step = arc.First;
                string path = step.Key;
                int length = r.Number(0, 255);
                for (int j = 0; j < length; j++)
                {
                    var choices = step.Next;
                    int branch = r.ReadByte();
                    if (branch >= choices.Length) throw new InvalidDataException("Unknown story branch.");
                    state["done." + step.Key] = "1";
                    step = arc.Find(choices[branch]);
                    path += "," + step.Key;
                }
                int amount = r.Number(0, step.Goal);
                state["step"] = step.Key;
                state["path"] = path;
                if (amount > 0) state.Set("count", amount);
                if (amount == step.Goal)
                {
                    state["done." + step.Key] = "1";
                    state[step.Next.Length == 0 ? "complete" : "choose"] = "1";
                }
                draft[id] = state.Serialize();
            }
            var keys = before.Keys;
            if (keys.Length == draft.Keys.Length && Array.TrueForAll(keys, key => before[key] == draft[key]))
                return () => false;
            return () =>
            {
                if (!records.Save(before, draft)) throw new InvalidOperationException("Story progress has changed.");
                Refresh();
                return true;
            };
        }
    }
}
