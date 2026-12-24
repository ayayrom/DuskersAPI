using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    public sealed partial class Loadout
    {
        internal void Tick(float seconds, bool unloading = false)
        {
            if (editing || items.Count == 0) return;
            List<ItemChange> events = null;
            foreach (var item in items)
            {
                var row = item.Row;
                if (!item.IsInstalled || row.Kind == ItemKind.Material) continue;
                bool power = !unloading && !item.IsBroken && !item.IsMissing &&
                    host.Powered(item.Kind, item.HostId, item.Slot);
                if (power != row.Powered)
                {
                    row.Powered = power;
                    if (events == null) events = new List<ItemChange>();
                    events.Add(new ItemChange(power ? ItemOperation.Powered : ItemOperation.Unpowered, item));
                }
                if (row.Active > 0)
                {
                    row.Active = power ? Math.Max(0, row.Active - seconds) : 0;
                    if (row.Active == 0)
                    {
                        if (events == null) events = new List<ItemChange>();
                        events.Add(new ItemChange(power ? ItemOperation.Expired : ItemOperation.Cancelled, item));
                    }
                }
                if (row.Cooldown > 0 && seconds > 0 && !item.IsMissing)
                {
                    row.Cooldown = Math.Max(0, row.Cooldown - seconds);
                    dirty = true;
                }
            }
            if (events != null)
                foreach (var change in events) Equipment.Changed.Raise(change);
        }

        internal void MarkDirty() => dirty = true;

        internal void Flush()
        {
            if (dirty && !editing && host.Current)
            {
                var result = new Batch(this).Save();
                if (!result.Succeeded) throw new InvalidOperationException(result.Reason);
            }
        }
    }
}
