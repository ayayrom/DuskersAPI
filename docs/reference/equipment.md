# Equipment and crafting

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Build a two-charge repair upgrade](../equipment.md)

[`Equipment`](#equipment) · [`ItemKind`](#itemkind) · [`ItemSpec`](#itemspec) · [`UpgradeSpec`](#upgradespec) · [`ModificationSpec`](#modificationspec) · [`Ingredient`](#ingredient) · [`Recipe`](#recipe) · [`Loadout`](#loadout) · [`ModItem`](#moditem) · [`ActivationRequest`](#activationrequest) · [`ItemChange`](#itemchange) · [`ItemOperation`](#itemoperation)

## Equipment

```csharp
public static class Equipment
{
    public static GameEvent<ActivationRequest> Activating { get; }
    public static GameEvent<ItemChange> Changed { get; }
    public static Loadout Current { get; }
    public static ContentRegistry<ItemSpec> Items { get; }
    public static bool LoadFailed { get; }
    public static ContentRegistry<ModificationSpec> Modifications { get; }
    public static ContentRegistry<Recipe> Recipes { get; }
}
```

[ItemDefinitions.cs](../../src/Content/ItemDefinitions.cs) · [EquipmentHost.cs](../../src/Gameplay/EquipmentHost.cs)

## ItemKind

```csharp
public enum ItemKind
{
    Material = 0,
    DroneUpgrade = 1,
    ShipUpgrade = 2,
    PermanentSystem = 3,
}
```

[ItemDefinitions.cs](../../src/Content/ItemDefinitions.cs)

## ItemSpec

Specification shared by materials and equipment. Prices use scrap.

```csharp
public sealed class ItemSpec
{
    public ItemSpec(string name, ItemKind kind = ItemKind.Material, int price = 0, int salvage = 0,
        float weight = 1, UpgradeSpec upgrade = null, Func<bool> available = null);

    public Func<bool> Available { get; }
    public ItemKind Kind { get; }
    public string Name { get; }
    public int Price { get; }
    public int Salvage { get; }
    public UpgradeSpec Upgrade { get; }
    public float Weight { get; }
}
```

[ItemDefinitions.cs](../../src/Content/ItemDefinitions.cs)

## UpgradeSpec

Times use simulation seconds. Wear and failure probability range from zero to one.

```csharp
public sealed class UpgradeSpec
{
    public UpgradeSpec(int capacity = 0, bool requiresArming = false, float duration = 0,
        float cooldown = 0, float wearPerUse = 0, float wearPerDay = 0, float failureChance = 0,
        int repairPrice = 0, int chargePrice = 0);

    public int Capacity { get; }
    public int ChargePrice { get; }
    public float Cooldown { get; }
    public float Duration { get; }
    public float FailureChance { get; }
    public int RepairPrice { get; }
    public bool RequiresArming { get; }
    public float WearPerDay { get; }
    public float WearPerUse { get; }
}
```

[ItemDefinitions.cs](../../src/Content/ItemDefinitions.cs)

## ModificationSpec

```csharp
public sealed class ModificationSpec
{
    public ModificationSpec(string name, Func<ModItem, bool> eligible, int maxStacks = 1,
        int price = 0, int extraCharges = 0, float cooldownFactor = 1, float wearFactor = 1,
        Ingredient[] ingredients = null);

    public float CooldownFactor { get; }
    public Func<ModItem, bool> Eligible { get; }
    public int ExtraCharges { get; }
    public Ingredient[] Ingredients { get; }
    public int MaxStacks { get; }
    public string Name { get; }
    public int Price { get; }
    public float WearFactor { get; }
}
```

[ItemDefinitions.cs](../../src/Content/ItemDefinitions.cs)

## Ingredient

```csharp
public sealed class Ingredient
{
    public Ingredient(string id, int count = 1);

    public int Count { get; }
    public string Id { get; }
}
```

[ItemDefinitions.cs](../../src/Content/ItemDefinitions.cs)

## Recipe

Ingredients are materials. A recipe may yield multiple different items.

```csharp
public sealed class Recipe
{
    public Recipe(Ingredient[] inputs, Ingredient[] outputs, int price = 0,
        Func<bool> available = null);

    public Func<bool> Available { get; }
    public Ingredient[] Inputs { get; }
    public Ingredient[] Outputs { get; }
    public int Price { get; }
}
```

[ItemDefinitions.cs](../../src/Content/ItemDefinitions.cs)

## Loadout

Campaign inventory for mod-defined equipment, materials and modifications.

```csharp
public sealed class Loadout
{
    public bool IsCurrent { get; }
    public ModItem[] Items { get; }
    public float TotalWeight { get; }

    public ActionResult Activate(ModItem item, object target = null);
    public ActionResult Arm(ModItem item, bool armed = true);
    public ModItem At(ItemKind kind, int hostId, int slot);
    public ActionResult Break(ModItem item);
    public ActionResult Buy(string id, int count = 1);
    public ActionResult Cancel(ModItem item);
    public int Count(string id);
    public ActionResult Craft(string recipeId, int times = 1);
    public ActionResult Dismantle(ModItem item);
    public ModItem Find(string key);
    public ModItem First(string id);
    public ActionResult Grant(string id, int count = 1);
    public ActionResult Install(ModItem item, int hostId, int slot, bool swap = false);
    public ActionResult Modify(ModItem item, string modificationId);
    public ActionResult Recharge(ModItem item, int amount);
    public ActionResult Remove(ModItem item);
    public ActionResult Repair(ModItem item);
    public ActionResult SetData(ModItem item, string data);
    public ActionResult Spend(string id, int count = 1);
}
```

[EquipmentClock.cs](../../src/Content/EquipmentClock.cs) · [Loadout.cs](../../src/Content/Loadout.cs) · [SharedContent.cs](../../src/Content/SharedContent.cs) · [UpgradeActions.cs](../../src/Content/UpgradeActions.cs)

## ModItem

A persistent instance. Reacquire by Key after a campaign changes.

```csharp
public sealed class ModItem
{
    public int Capacity { get; }
    public int Charges { get; }
    public float Cooldown { get; }
    public int Count { get; }
    public string Data { get; }
    public ItemSpec Definition { get; }
    public int HostId { get; }
    public string Id { get; }
    public bool IsActive { get; }
    public bool IsArmed { get; }
    public bool IsBroken { get; }
    public bool IsInstalled { get; }
    public bool IsMissing { get; }
    public bool IsPowered { get; }
    public string Key { get; }
    public ItemKind Kind { get; }
    public string LastMission { get; }
    public string[] MissingModifications { get; }
    public string[] Modifications { get; }
    public string Name { get; }
    public float Remaining { get; }
    public int Slot { get; }
    public int TravelDays { get; }
    public string[] UsageHistory { get; }
    public int Uses { get; }
    public float Wear { get; }

    public int Stacks(string id);
}
```

[ModItem.cs](../../src/Content/ModItem.cs)

## ActivationRequest

```csharp
public sealed class ActivationRequest : Cancellable
{
    public ModItem Item { get; }
    public object Target { get; }
}
```

[ItemDefinitions.cs](../../src/Content/ItemDefinitions.cs)

## ItemChange

```csharp
public sealed class ItemChange
{
    public ModItem Item { get; }
    public ItemOperation Operation { get; }
    public string RecipeId { get; }
    public object Target { get; }
}
```

[ItemDefinitions.cs](../../src/Content/ItemDefinitions.cs)

## ItemOperation

```csharp
public enum ItemOperation
{
    Added = 0,
    Spent = 1,
    Installed = 2,
    Removed = 3,
    Armed = 4,
    Disarmed = 5,
    Activated = 6,
    Expired = 7,
    Cancelled = 8,
    Powered = 9,
    Unpowered = 10,
    Worn = 11,
    Broken = 12,
    Repaired = 13,
    Recharged = 14,
    Modified = 15,
    Dismantled = 16,
    Crafted = 17,
    Updated = 18,
}
```

[ItemDefinitions.cs](../../src/Content/ItemDefinitions.cs)
