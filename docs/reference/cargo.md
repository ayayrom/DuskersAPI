# Resources, loot and trading

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Track scrap, fuel and equipment](../cargo.md) · [Offer a fuel trade](../trading.md) · [Show visible enemies and create a guard](../enemies.md)

[`Cargo`](#cargo) · [`Supply`](#supply) · [`CargoChange`](#cargochange) · [`Loot`](#loot) · [`LootHandle`](#loothandle) · [`LootEntry`](#lootentry) · [`LootTable`](#loottable) · [`Trading`](#trading) · [`TradeGoods`](#tradegoods) · [`TradeOffer`](#tradeoffer) · [`TradePrice`](#tradeprice) · [`TradeRequest`](#traderequest) · [`Workshop`](#workshop) · [`WorkshopOption`](#workshopoption)

## Cargo

Native ship stores for the active campaign. Training has no campaign inventory.

```csharp
public static class Cargo
{
    public static bool Available { get; }
    public static int Capacity { get; }
    public static GameEvent<CargoChange> Changed { get; }
    public static GameEvent<LootItem> Collected { get; }
    public static GameEvent<GathererUpgrade> FuelCollected { get; }
    public static IInventoryItem[] Items { get; }
    // Raw inventory. Null outside a loaded campaign.
    public static Inventory Native { get; }
    public static int RationsToNextDerelict { get; }

    public static ActionResult Add(Supply resource, int delta);
    public static int Count(InventoryTypeEnum category);
    // Discard one specific cargo item. Installed equipment is never implicitly removed.
    public static ActionResult Discard(IInventoryItem item);
    public static ActionResult Equip(IDrone drone, int slot, BaseDroneUpgrade item);
    public static int Get(Supply resource);
    public static int Limit(Supply resource);
    // The game checks space independently for each type of upgrade.
    public static ActionResult Resize(int slotsPerCategory);
    public static ActionResult Set(Supply resource, int amount);
    public static ActionResult Unequip(IDrone drone, int slot);
}
```

[Cargo.cs](../../src/Gameplay/Cargo.cs)

## Supply

```csharp
public enum Supply
{
    Scrap = 0,
    Propulsion = 1,
    Reserve = 2,
    Jump = 3,
    Rations = 4,
}
```

[Cargo.cs](../../src/Gameplay/Cargo.cs)

## CargoChange

```csharp
public sealed class CargoChange
{
    public int Current { get; }
    public Inventory Inventory { get; }
    public int Previous { get; }
    public Supply? Resource { get; }
}
```

[Cargo.cs](../../src/Gameplay/Cargo.cs)

## Loot

```csharp
public static class Loot
{
    public static LootHandle[] All { get; }
    public static GameEvent<Ingredient> Delivered { get; }
    public static GameEvent<LootHandle> Dropped { get; }
    public static ContentRegistry<LootTable> Tables { get; }

    public static ActionResult Place(RoomHandle room, Vector2 position, out LootHandle placed,
        bool hidden = false, string table = null, int seed = 0);
}
```

[Loot.cs](../../src/Gameplay/Loot.cs)

## LootHandle

```csharp
public sealed class LootHandle : MissionObject<LootItem>
{
    public Ingredient Bonus { get; }
    public bool CanGather { get; }
    public bool Hidden { get; }
    public Vector3 Position { get; }
    public RoomHandle Room { get; }
    public bool Visible { get; }

    public ActionResult SetBonus(Ingredient contents);
    public ActionResult SetHidden(bool hidden);
}
```

[Loot.cs](../../src/Gameplay/Loot.cs)

## LootEntry

```csharp
public sealed class LootEntry
{
    // Null contents mean ordinary scrap without a bonus.
    public LootEntry(Ingredient contents, int weight = 1);

    public Ingredient Contents { get; }
    public int Weight { get; }
}
```

[LootTable.cs](../../src/Content/LootTable.cs)

## LootTable

```csharp
public sealed class LootTable
{
    public LootTable(params LootEntry[] entries);

    public Ingredient Roll(int seed);
}
```

[LootTable.cs](../../src/Content/LootTable.cs)

## Trading

```csharp
public static class Trading
{
    public static GameEvent<TradeRequest> Completed { get; }
    public static TradingPostInfo Current { get; }
    public static ContentRegistry<TradeOffer> Offers { get; }
    public static GameEvent<TradePrice> Pricing { get; }
    public static GameEvent<TradeRequest> Requested { get; }
    public static IInventoryItem[] Stock { get; }
    public static GameEvent<TradingPostInfo> Stocked { get; }

    public static ActionResult Accept(string id);
    public static ActionResult Barter(TradeOffer offer);
    public static ActionResult Buy(TradeGoods goods);
    public static TradeOffer Quote(TradeGoods goods, bool buying);
    public static ActionResult Sell(TradeGoods goods);
    public static ActionResult SetStock(Supply resource, int amount);
    public static ActionResult StockUpgrade(DroneUpgradeType type);
    public static ActionResult StockUpgrade(ShipUpgradeType type);
    public static ActionResult Withdraw(IInventoryItem item);
}
```

[Trading.cs](../../src/Gameplay/Trading.cs)

## TradeGoods

One uninstalled upgrade, or an amount of scrap, reserve fuel or jump fuel.

```csharp
public sealed class TradeGoods
{
    public TradeGoods(IInventoryItem item);
    public TradeGoods(Supply resource, int amount);

    public int Amount { get; }
    public IInventoryItem Item { get; }
    public Supply? Resource { get; }
}
```

[TradeOffer.cs](../../src/Gameplay/TradeOffer.cs)

## TradeOffer

Terms from the player's point of view.

```csharp
public sealed class TradeOffer
{
    public TradeOffer(TradeGoods give, TradeGoods receive);

    public TradeGoods Give { get; }
    public TradeGoods Receive { get; }
}
```

[TradeOffer.cs](../../src/Gameplay/TradeOffer.cs)

## TradePrice

```csharp
public sealed class TradePrice
{
    public bool Buying { get; }
    public TradeGoods Goods { get; }
    public int UnitPrice { get; set; }
}
```

[TradeOffer.cs](../../src/Gameplay/TradeOffer.cs)

## TradeRequest

```csharp
public sealed class TradeRequest : Cancellable
{
    public bool FromPanel { get; }
    public TradingPostInfo Merchant { get; }
    public TradeOffer Offer { get; }
    public string OfferId { get; }
}
```

[TradeOffer.cs](../../src/Gameplay/TradeOffer.cs)

## Workshop

Use the native campaign workshop on the map. Each purchase uses the game's eligibility checks and pays for one operation from the player's scrap.

```csharp
public static class Workshop
{
    public static bool Available { get; }

    // Assemble a gatherer, generator or tow upgrade into cargo for scrap.
    public static ActionResult Craft(DroneUpgradeType type, out BaseDroneUpgrade item);
    // Scrap for one native assembly. Null when the recipe or definition is unavailable.
    public static int? CraftCost(DroneUpgradeType type);
    // List applicable options, including those above the current budget. Supply a fleet drone,
    // cargo or installed upgrade, the player's ship or one of its slots.
    public static WorkshopOption[] Options(object target);
    // Permanently convert one stored upgrade into scrap. Refuses to discard an overflow.
    public static ActionResult Recycle(IInventoryItem item);
    // Native scrap yield for a removable upgrade in cargo. Null for installed or missing gear.
    public static int? ScrapValue(IInventoryItem item);
}
```

[Workshop.cs](../../src/Gameplay/Workshop.cs)

## WorkshopOption

One native modification, repair or refill at the quoted scrap cost. Recheck the offer after changing the target or returning to the map.

```csharp
public sealed class WorkshopOption
{
    public string Description { get; }
    public Type ModificationType { get; }
    public string Name { get; }
    public int ScrapCost { get; }
    public object Target { get; }

    // Apply once at this price. A changed price, missing target, veto or insufficient scrap leaves
    // the purchase unmade. Query Options again for another refill.
    public ActionResult Apply();
}
```

[Workshop.cs](../../src/Gameplay/Workshop.cs)
