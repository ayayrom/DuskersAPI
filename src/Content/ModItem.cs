using System;
using System.Collections.Generic;
using System.IO;

namespace DuskersAPI
{
    /// <summary>A persistent instance. Reacquire by Key after a campaign changes.</summary>
    public sealed class ModItem
    {
        internal ItemData Row;
        internal ModItem(ItemData row) { Row = row; }

        public string Id => Row.Id;
        public string Key => Row.Key;
        public ItemKind Kind => Row.Kind;
        public string Name => Definition?.Name ?? Row.Name;
        public int Count => Row.Count;
        public int HostId => Row.Host;
        public int Slot => Row.Slot;
        public bool IsInstalled => Row.Slot >= 0;
        public bool IsActive => Row.Active > 0;
        public bool IsPowered => Row.Powered && !IsBroken && !IsMissing;
        public bool IsArmed => Row.Armed;
        public int Charges => Row.Charges;
        public int Uses => Row.Uses;
        public int TravelDays => Row.Days;
        public string LastMission => Row.LastMission;
        public string[] UsageHistory => Row.History.ToArray();
        public float Wear => Row.Wear;
        public bool IsBroken => Wear >= 1;
        public float Remaining => Row.Active;
        public float Cooldown => Row.Cooldown;
        public string Data => Row.Data;
        public string[] Modifications => Row.Mods.ToArray();
        public int Stacks(string id) => Row.Mods.FindAll(x => x == id).Count;
        public ItemSpec Definition => Row.Definition;
        public bool IsMissing => Definition == null;
        public int Capacity => Row.Capacity;

        public string[] MissingModifications =>
            Row.Mods.FindAll(x => Equipment.Modifications.Get(x) == null).ToArray();
    }

    internal sealed class ItemData
    {
        internal string Id, Name, Key, LastMission, Data;
        internal ItemKind Kind;
        internal int Count, Host, Slot = -1, Uses, Charges, Days;
        internal float Wear, Active, Cooldown;
        internal bool Armed, Powered;
        internal List<string> Mods = new List<string>();
        internal List<string> History = new List<string>();

        internal ItemSpec Definition
        {
            get
            {
                var spec = Equipment.Items.Get(Id);
                return spec != null && spec.Kind == Kind ? spec : null;
            }
        }

        internal ItemData Copy()
        {
            var copy = (ItemData)MemberwiseClone();
            copy.Mods = new List<string>(Mods);
            copy.History = new List<string>(History);
            return copy;
        }

        internal int Capacity
        {
            get
            {
                int capacity = Definition?.Upgrade?.Capacity ?? 0;
                foreach (string id in Mods)
                    capacity = checked(capacity + (Equipment.Modifications.Get(id)?.ExtraCharges ?? 0));
                return capacity;
            }
        }

        internal float Scale(float amount, bool cooldown)
        {
            foreach (string id in Mods)
            {
                var spec = Equipment.Modifications.Get(id);
                if (spec != null) amount *= cooldown ? spec.CooldownFactor : spec.WearFactor;
            }
            if (!ItemSpec.Valid(amount)) throw new OverflowException("Invalid combined modification effect.");
            return amount;
        }

        internal string Encode()
        {
            var record = new ContentState(Id)
            {
                ["key"] = Key, ["name"] = Name, ["last"] = LastMission, ["data"] = Data,
                ["mods"] = string.Join(",", Mods.ToArray()),
                ["history"] = string.Join("\n", History.ToArray())
            };
            record.Set("type", (int)Kind);
            record.Set("count", Count);
            record.Set("host", Host);
            record.Set("slot", Slot);
            record.Set("uses", Uses);
            record.Set("days", Days);
            record.Set("charges", Charges);
            record.Set("armed", Armed ? 1 : 0);
            record.Set("wear", Wear);
            record.Set("cooldown", Cooldown);
            // A live activation can hold a scene target. Never revive it after a reload.
            return record.Serialize();
        }

        internal static ItemData Decode(string line)
        {
            var saved = ContentState.Parse(line);
            var item = new ItemData
            {
                Key = saved["key"], Id = saved.Id, Name = saved["name"], LastMission = saved["last"],
                Kind = (ItemKind)saved.Integer("type"), Data = saved["data"], Count = saved.Integer("count"),
                Host = saved.Integer("host"), Slot = saved.Integer("slot", -1), Uses = saved.Integer("uses"),
                Days = saved.Integer("days"), Charges = saved.Integer("charges"), Armed = saved.Integer("armed") == 1,
                Wear = saved.Number("wear"), Cooldown = saved.Number("cooldown")
            };
            if (saved.Schema != 1 || !ContentId.Part(item.Key) || !Enum.IsDefined(typeof(ItemKind), item.Kind) ||
                string.IsNullOrEmpty(item.Name) || item.Count < 1 || item.Slot < -1 || item.Days < 0 ||
                item.Uses < 0 || item.Charges < 0 || !ItemSpec.Valid(item.Wear) || item.Wear > 1 ||
                !ItemSpec.Valid(item.Cooldown) || (item.Kind == ItemKind.Material ? item.Slot != -1 : item.Count != 1))
                throw new InvalidDataException("Invalid saved item " + saved.Id);
            if (!string.IsNullOrEmpty(saved["mods"]))
                foreach (string id in saved["mods"].Split(','))
                {
                    if (!ContentId.IsValid(id)) throw new InvalidDataException("Invalid modification ID.");
                    item.Mods.Add(id);
                }
            if (!string.IsNullOrEmpty(saved["history"])) item.History.AddRange(saved["history"].Split('\n'));
            return item;
        }
    }
}
