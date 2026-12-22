# Campaign items and upgrades

Register definitions once on your `ModContext`. This example adds a
two-charge drone upgrade. Its effect repairs the carrier on activation.
Call `Activate` from your own command or key binding.

```csharp
string id = mod.ContentIdFor("welder");
Equipment.Items.Register(mod, "welder",
    new ItemSpec("Welder", ItemKind.DroneUpgrade, price: 8, salvage: 2,
        upgrade: new UpgradeSpec(capacity: 2, cooldown: 5,
            wearPerUse: 0.1f, repairPrice: 3, chargePrice: 1)));

Equipment.Activating.Subscribe(mod, use =>
{
    if (use.Item.Id == id && World.FindDroneById(use.Item.HostId) == null)
        use.Cancel("Deploy the carrier first.");
});
Equipment.Changed.Subscribe(mod, change =>
{
    if (change.Operation == ItemOperation.Activated && change.Item.Id == id)
        World.FindDroneById(change.Item.HostId)?.Repair(5);
});
```

## Acquire and install

`Equipment.Current` is the current campaign's `Loadout`. It is null during
training or before a universe exists. Store the returned item's unique
`Key` if you need to find it later. Reacquire the loadout after changing
campaigns. Always check `ActionResult.Succeeded` and `Reason`.

```csharp
var bag = Equipment.Current;
var drone = World.FindDrone(1);
if (bag == null || drone == null) return;
if (!bag.Buy(id).Succeeded) return;
var item = Array.Find(bag.Items, x => x.Id == id && !x.IsInstalled);
if (bag.Install(item, drone.PersistentId, 0).Succeeded)
    bag.Activate(item);
```

Custom equipment uses separate API slots. Use a drone's persistent ID
or the mothership's `DungeonInfo.InternalId`. The drone and ship racks
each follow the carrier's native upgrade slot count. Permanent systems
use their own ship rack with at least one slot. Index from zero.
The game continues to manage native upgrades through its own panels.
Mods supply their own controls for these slots. No custom enum values
are written into native equipment lists.

- `Install(item, host, slot, swap: true)` trades places with an occupied
  slot. `Remove` returns an item to cargo. Permanent systems stay attached.
- `Arm(item)` and `Arm(item, false)` change the arming state. `Activate`
  accepts an optional target. `Cancel` ends a timed effect. A capacity of
  zero means unlimited uses. Zero duration means an instantaneous effect.
- Subscribe to `Equipment.Changed` for activation, expiry, power, wear,
  breakage and maintenance. Clean up effects on cancellation or loss of
  power. Timers use simulated seconds and stop when the game pauses.
- Each use counts toward `Uses` and the last 32 entries of `UsageHistory`.
  `TravelDays` tracks days installed. Wear reaches failure at one. A failed
  probability roll consumes a use, breaks the item and returns a failure.
  Use `Repair` or `Recharge(item, amount)` to spend scrap.
- `SetData` persists a string per item. Use `ContentState.Serialize()`
  for structured payloads.

## Materials and recipes

```csharp
Equipment.Items.Register(mod, "wire", new ItemSpec("Wire", weight: 0.25f));
var wire = new Ingredient(mod.ContentIdFor("wire"), 2);
Equipment.Recipes.Register(mod, "assemble",
    new Recipe(new[] { wire }, new[] { new Ingredient(id) }, price: 3));
Equipment.Modifications.Register(mod, "cell", new ModificationSpec("Cell",
    x => x.Id == id, maxStacks: 2, extraCharges: 1, ingredients: new[] { wire }));
```

`Grant` adds items without payment. `Spend` consumes materials. `Craft`
takes a full recipe ID and optional repetition count. `Modify` checks
eligibility, the stack limit, ingredients and price. `Dismantle` returns
the item's salvage value. The `Crafted` event has a recipe ID and no
single item. One acquisition can produce several `Added` events.
`TotalWeight` is available to mods that want a mass limit. An optional
availability callback restricts new acquisitions.

## Save recovery

The API stores up to 4096 separate item records per campaign, subject to
the [storage size limit](storage.md). Materials stack. Loads retain keys,
placements and data from missing plugins. Missing equipment is inert,
can be removed to cargo, and resolves again when its provider returns.
Missing modifications retain their IDs without applying bonuses. Active
effects end on scene exit. Cooldowns are checkpointed every 15 seconds
and on exit. If the item record cannot be read, `Equipment.LoadFailed`
is true and the API keeps the record intact for recovery.

The item file and native scrap file are separate. A failed item write
refunds the scrap in process. Use a [profile backup](modded-runs.md)
if the game stops between the two file writes.
