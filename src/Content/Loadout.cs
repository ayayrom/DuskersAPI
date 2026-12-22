using System;
using System.Collections.Generic;
using System.IO;

namespace DuskersAPI
{
    internal interface IItemHost
    {
        bool Current { get; }
        string MissionId { get; }
        bool CanMount(ItemKind kind, int host, int slot);
        bool Powered(ItemKind kind, int host, int slot);
        ActionResult Commit(string payload, int scrapChange);
        double Roll();
    }

    /// <summary>Campaign inventory for mod-defined equipment, materials and modifications.</summary>
    public sealed partial class Loadout
    {
        private readonly IItemHost host;
        private List<ModItem> items = new List<ModItem>();
        private bool editing;
        private bool dirty;
        internal Loadout(IItemHost host, string payload)
        {
            this.host = host;
            if (string.IsNullOrEmpty(payload)) return;
            var keys = new HashSet<string>();
            foreach (var line in payload.Split('\n'))
            {
                var row = ItemData.Decode(line);
                if (!keys.Add(row.Key) || row.Slot >= 0 && At(row.Kind, row.Host, row.Slot) != null)
                    throw new InvalidDataException("Duplicate item or equipment slot.");
                items.Add(new ModItem(row));
            }
        }

        public bool IsCurrent => host.Current;
        public ModItem[] Items => items.ToArray();
        public ModItem Find(string key) => items.Find(x => x.Key == key);
        public ModItem First(string id) => items.Find(x => x.Id == id);
        public ModItem At(ItemKind kind, int hostId, int slot) => slot < 0 ? null :
            items.Find(x => x.Kind == kind && x.HostId == hostId && x.Slot == slot);
        public int Count(string id)
        {
            int count = 0;
            foreach (var item in items) if (item.Id == id) count = checked(count + item.Count);
            return count;
        }

        public float TotalWeight
        {
            get
            {
                float weight = 0;
                foreach (var item in items) weight += (item.Definition?.Weight ?? 0) * item.Count;
                return weight;
            }
        }

        public ActionResult Grant(string id, int count = 1) =>
            Edit("grant", id, batch => batch.Add(id, count));

        public ActionResult Spend(string id, int count = 1) =>
            Edit("spend", id, batch => batch.Take(id, count));

        public ActionResult Buy(string id, int count = 1) => Edit("buy", id, batch =>
        {
            var result = batch.Add(id, count);
            if (result.Succeeded) batch.Scrap = checked(-Equipment.Items.Get(id).Price * count);
            return result;
        });

        public ActionResult Dismantle(ModItem item) => Edit("dismantle", item, batch =>
        {
            if (!Owned(item) || item.IsInstalled) return Block("Choose an available item in cargo.");
            batch.Scrap = item.Definition.Salvage;
            batch.Change(item, ItemOperation.Dismantled).Count--;
            return ActionResult.Success;
        });

        public ActionResult Craft(string recipeId, int times = 1) => Edit("craft", recipeId, batch =>
        {
            var recipe = Equipment.Recipes.Get(recipeId);
            if (recipe == null || times <= 0 || recipe.Available?.Invoke() == false) return Block("Recipe unavailable.");
            foreach (var input in recipe.inputs)
            {
                var result = batch.Take(input.Id, checked(input.Count * times));
                if (!result.Succeeded) return result;
            }
            foreach (var output in recipe.outputs)
            {
                var result = batch.Add(output.Id, checked(output.Count * times));
                if (!result.Succeeded) return result;
            }
            batch.Scrap = checked(-recipe.Price * times);
            batch.Events.Add(new ItemChange(ItemOperation.Crafted, null, times, recipeId));
            return ActionResult.Success;
        });

        public ActionResult SetData(ModItem item, string data) => Edit("data", item, batch =>
        {
            if (!Owned(item)) return Block("Item unavailable.");
            batch.Change(item, ItemOperation.Updated).Data = data;
            return ActionResult.Success;
        });

        private static ActionResult Block(string reason) => ActionResult.Reject(reason, ActionStatus.Unavailable);
        private bool Owned(ModItem item) => item != null && items.Contains(item) && !item.IsMissing;
        private ActionResult Edit(string action, object target, Func<Batch, ActionResult> perform) =>
            GameActions.Run("equipment." + action, target, () =>
            {
                if (!IsCurrent || editing) return Block("Loadout expired or busy.");
                var batch = new Batch(this);
                editing = true;
                try
                {
                    var result = perform(batch);
                    if (!result.Succeeded) return result;
                    result = batch.Save();
                    if (!result.Succeeded) return result;
                }
                catch (OverflowException) { return ActionResult.Reject("Quantity or price overflow."); }
                finally { editing = false; }
                batch.Notify();
                return batch.Outcome;
            });

        // Plan against copies. Publish the new values only after the complete transaction persists.
        private sealed class Batch
        {
            private readonly Loadout bag;
            private readonly List<ModItem> next;
            private readonly Dictionary<ModItem, ItemData> draft = new Dictionary<ModItem, ItemData>();
            internal int Scrap;
            internal ActionResult Outcome = ActionResult.Success;
            internal readonly List<ItemChange> Events = new List<ItemChange>();

            internal Batch(Loadout bag) { this.bag = bag; next = new List<ModItem>(bag.items); }

            internal ItemData Change(ModItem item, ItemOperation op, object target = null)
            {
                if (!draft.TryGetValue(item, out var row)) draft[item] = row = item.Row.Copy();
                Events.Add(new ItemChange(op, item, target));
                return row;
            }

            internal ActionResult Take(string id, int count)
            {
                var item = next.Find(x => x.Id == id && x.Kind == ItemKind.Material);
                if (item == null || item.IsMissing || count <= 0) return Block("Material unavailable.");
                var row = Change(item, ItemOperation.Spent);
                if (row.Count < count) return Block("Insufficient " + item.Name + ".");
                row.Count -= count;
                return ActionResult.Success;
            }

            internal ActionResult Add(string id, int count)
            {
                var spec = Equipment.Items.Get(id);
                if (spec == null || count <= 0 || spec.Available?.Invoke() == false) return Block("Item unavailable.");
                if (spec.Kind == ItemKind.Material)
                {
                    var prior = next.Find(x => x.Id == id && x.Kind == ItemKind.Material);
                    if (prior != null)
                    {
                        var row = Change(prior, ItemOperation.Added);
                        row.Count = checked(row.Count + count);
                        return ActionResult.Success;
                    }
                }
                int copies = spec.Kind == ItemKind.Material ? 1 : count;
                if (copies > 4096 - next.Count) return Block("Too many individual items for the campaign record.");
                for (int i = 0; i < copies; i++)
                {
                    var item = new ModItem(new ItemData
                    {
                        Key = Guid.NewGuid().ToString("N"), Id = id, Kind = spec.Kind, Name = spec.Name,
                        Count = spec.Kind == ItemKind.Material ? count : 1, Charges = spec.Upgrade?.Capacity ?? 0
                    });
                    next.Add(item);
                    Events.Add(new ItemChange(ItemOperation.Added, item));
                }
                return ActionResult.Success;
            }

            internal ActionResult Save()
            {
                if (!bag.host.Current) return Block("Campaign changed.");
                var lines = new List<string>();
                for (int i = 0; i < next.Count; i++)
                {
                    var item = next[i];
                    var row = draft.TryGetValue(item, out var change) ? change : item.Row;
                    if (row.Count == 0) next.RemoveAt(i--);
                    else lines.Add(row.Encode());
                }
                var result = bag.host.Commit(string.Join("\n", lines.ToArray()), Scrap);
                if (!result.Succeeded) return result;
                foreach (var pair in draft) pair.Key.Row = pair.Value;
                bag.items = next;
                bag.dirty = false;
                return ActionResult.Success;
            }

            internal void Notify()
            {
                foreach (var change in Events) Equipment.Changed.Raise(change);
            }
        }
    }
}
