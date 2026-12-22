using System;

namespace DuskersAPI
{
    public enum ItemKind { Material, DroneUpgrade, ShipUpgrade, PermanentSystem }

    /// <summary>Specification shared by materials and equipment. Prices use scrap.</summary>
    public sealed class ItemSpec
    {
        public string Name { get; }
        public ItemKind Kind { get; }
        public int Price { get; }
        public int Salvage { get; }
        public float Weight { get; }
        public UpgradeSpec Upgrade { get; }
        public Func<bool> Available { get; }

        public ItemSpec(string name, ItemKind kind = ItemKind.Material, int price = 0, int salvage = 0,
            float weight = 1, UpgradeSpec upgrade = null, Func<bool> available = null)
        {
            if (string.IsNullOrEmpty(name) || !Enum.IsDefined(typeof(ItemKind), kind))
                throw new ArgumentException("Choose a name and item type.");
            if (price < 0 || salvage < 0 || !Valid(weight)) throw new ArgumentException("Invalid price or weight.");
            if (upgrade != null && kind == ItemKind.Material) throw new ArgumentException("Materials cannot be equipped.");
            Name = name;
            Kind = kind;
            Price = price;
            Salvage = salvage;
            Weight = weight;
            Upgrade = kind == ItemKind.Material ? null : (upgrade ?? new UpgradeSpec());
            Available = available;
        }

        internal static bool Valid(float value) => value >= 0 && !float.IsInfinity(value);
    }

    /// <summary>Times use simulation seconds. Wear and failure probability range from zero to one.</summary>
    public sealed class UpgradeSpec
    {
        public int Capacity { get; }
        public bool RequiresArming { get; }
        public float Duration { get; }
        public float Cooldown { get; }
        public float WearPerUse { get; }
        public float WearPerDay { get; }
        public float FailureChance { get; }
        public int RepairPrice { get; }
        public int ChargePrice { get; }

        public UpgradeSpec(int capacity = 0, bool requiresArming = false, float duration = 0, float cooldown = 0,
            float wearPerUse = 0, float wearPerDay = 0, float failureChance = 0, int repairPrice = 0, int chargePrice = 0)
        {
            if (capacity < 0 || repairPrice < 0 || chargePrice < 0 || !ItemSpec.Valid(duration) ||
                !ItemSpec.Valid(cooldown) || !ItemSpec.Valid(wearPerUse) || wearPerUse > 1 ||
                !ItemSpec.Valid(wearPerDay) || wearPerDay > 1 || !ItemSpec.Valid(failureChance) || failureChance > 1)
                throw new ArgumentException("Invalid upgrade cost, time, capacity or probability.");
            Capacity = capacity;
            RequiresArming = requiresArming;
            Duration = duration;
            Cooldown = cooldown;
            WearPerUse = wearPerUse;
            WearPerDay = wearPerDay;
            FailureChance = failureChance;
            RepairPrice = repairPrice;
            ChargePrice = chargePrice;
        }
    }

    public sealed class ModificationSpec
    {
        public string Name { get; }
        public Func<ModItem, bool> Eligible { get; }
        public int MaxStacks { get; }
        public int Price { get; }
        public int ExtraCharges { get; }
        public float CooldownFactor { get; }
        public float WearFactor { get; }
        internal readonly Ingredient[] ingredients;
        public Ingredient[] Ingredients => (Ingredient[])ingredients.Clone();

        public ModificationSpec(string name, Func<ModItem, bool> eligible, int maxStacks = 1, int price = 0,
            int extraCharges = 0, float cooldownFactor = 1, float wearFactor = 1, Ingredient[] ingredients = null)
        {
            if (string.IsNullOrEmpty(name) || eligible == null || maxStacks < 1 || price < 0 || extraCharges < 0 ||
                !ItemSpec.Valid(cooldownFactor) || !ItemSpec.Valid(wearFactor) ||
                ingredients != null && Array.IndexOf(ingredients, null) >= 0)
                throw new ArgumentException("Invalid modification.");
            Name = name;
            Eligible = eligible;
            MaxStacks = maxStacks;
            Price = price;
            ExtraCharges = extraCharges;
            CooldownFactor = cooldownFactor;
            WearFactor = wearFactor;
            this.ingredients = ingredients == null ? new Ingredient[0] : (Ingredient[])ingredients.Clone();
        }
    }

    public sealed class Ingredient
    {
        public string Id { get; }
        public int Count { get; }
        public Ingredient(string id, int count = 1)
        {
            if (!ContentId.IsValid(id) || count <= 0) throw new ArgumentException("Expected an item ID and positive quantity.");
            Id = id;
            Count = count;
        }
    }

    /// <summary>Ingredients are materials. A recipe may yield multiple different items.</summary>
    public sealed class Recipe
    {
        internal readonly Ingredient[] inputs, outputs;
        public Ingredient[] Inputs => (Ingredient[])inputs.Clone();
        public Ingredient[] Outputs => (Ingredient[])outputs.Clone();
        public int Price { get; }
        public Func<bool> Available { get; }

        public Recipe(Ingredient[] inputs, Ingredient[] outputs, int price = 0, Func<bool> available = null)
        {
            if (price < 0 || inputs == null || outputs == null || outputs.Length == 0 ||
                Array.IndexOf(inputs, null) >= 0 || Array.IndexOf(outputs, null) >= 0)
                throw new ArgumentException("Provide a valid price, ingredients and outputs.");
            this.inputs = (Ingredient[])inputs.Clone();
            this.outputs = (Ingredient[])outputs.Clone();
            Price = price;
            Available = available;
        }
    }

    public static partial class Equipment
    {
        public static ContentRegistry<ItemSpec> Items { get; } = new ContentRegistry<ItemSpec>();
        public static ContentRegistry<ModificationSpec> Modifications { get; } = new ContentRegistry<ModificationSpec>();
        public static ContentRegistry<Recipe> Recipes { get; } = new ContentRegistry<Recipe>();
        public static GameEvent<ItemChange> Changed { get; } = new GameEvent<ItemChange>("equipment.changed");
        public static GameEvent<ActivationRequest> Activating { get; } = new GameEvent<ActivationRequest>("equipment.activating");
    }

    public enum ItemOperation
    {
        Added, Spent, Installed, Removed, Armed, Disarmed, Activated, Expired, Cancelled,
        Powered, Unpowered, Worn, Broken, Repaired, Recharged, Modified, Dismantled, Crafted, Updated
    }

    public sealed class ActivationRequest : Cancellable
    {
        public ModItem Item { get; }
        public object Target { get; }
        internal ActivationRequest(ModItem item, object target) { Item = item; Target = target; }
    }

    public sealed class ItemChange
    {
        public ItemOperation Operation { get; }
        public ModItem Item { get; }
        public object Target { get; }
        public string RecipeId { get; }
        internal ItemChange(ItemOperation operation, ModItem item, object target = null, string recipe = null)
        { Operation = operation; Item = item; Target = target; RecipeId = recipe; }
    }
}
