using System;

namespace DuskersAPI
{
    public sealed class LootEntry
    {
        public Ingredient Contents { get; }
        public int Weight { get; }

        /// <summary>Null contents mean ordinary scrap without a bonus.</summary>
        public LootEntry(Ingredient contents, int weight = 1)
        {
            if (weight <= 0) throw new ArgumentOutOfRangeException(nameof(weight));
            Contents = contents;
            Weight = weight;
        }
    }

    public sealed class LootTable
    {
        private readonly LootEntry[] entries;
        private readonly int total;
        public LootTable(params LootEntry[] entries)
        {
            if (entries == null || entries.Length == 0 || Array.IndexOf(entries, null) >= 0)
                throw new ArgumentException("Supply at least one loot entry.");
            this.entries = (LootEntry[])entries.Clone();
            foreach (var entry in entries) total = checked(total + entry.Weight);
        }

        public Ingredient Roll(int seed)
        {
            int choice = new Random(seed).Next(total);
            foreach (var entry in entries)
            {
                if (choice < entry.Weight) return entry.Contents;
                choice -= entry.Weight;
            }
            return null;
        }
    }
}
