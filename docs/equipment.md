# Build a two-charge repair upgrade

This example adds a welder to a **test campaign**. The first use gives
the selected drone a free welder in custom slot 0. Later uses spend its
charges. It stays in the campaign save. You'll use `shipnotes` to operate
it because the game's equipment screen only manages native upgrades.

## Define the welder

Add this in [ShipNotes → Setup](starters.md#how-to-use-the-examples).
Buying the welder with `Buy` costs eight scrap. The example gives you one
for free. It has two charges and a five-second cooldown. Set `capacity: 0`
for unlimited uses.

```csharp
Equipment.Items.Register(mod, "welder",
    new ItemSpec("Welder", ItemKind.DroneUpgrade, price: 8, salvage: 2,
        upgrade: new UpgradeSpec(capacity: 2, cooldown: 5,
            wearPerUse: 0.1f, repairPrice: 3, chargePrice: 1)));
```

## Acquire and install

Put this inside **Run**. Select a damaged, working drone in a
campaign mission and enter `shipnotes`. The welder restores up to five
health. The reply shows the remaining charges.

```csharp
var bag = Equipment.Current;
var drone = World.SelectedDrone;
if (bag == null || drone == null || drone.PersistentId <= 0)
{
    command.Alert("Select a fleet drone in a campaign.");
    return;
}
if (drone.Health >= drone.MaxHealth) { command.Alert("Already repaired."); return; }

var id = mod.ContentIdFor("welder");
var item = bag.First(id);
if (item == null)
{
    var grant = bag.Grant(id);
    if (!grant.Succeeded) { command.Alert(grant.Reason); return; }
    item = bag.First(id);
}
if (!item.IsInstalled)
{
    var install = bag.Install(item, drone.PersistentId, 0);
    if (!install.Succeeded) { command.Alert(install.Reason); return; }
}
if (item.HostId != drone.PersistentId) { command.Alert("Select the welder's carrier."); return; }

var use = bag.Activate(item);
if (!use.Succeeded) { command.Alert(use.Reason); return; }
var repair = drone.Repair(5);
if (repair.Succeeded) command.Reply("Welder charges left: " + item.Charges);
else command.Alert(repair.Reason);
```

### What if it doesn't work?

| Symptom | Check |
| --- | --- |
| No loadout | `Equipment.Current` needs a campaign. Reacquire it after changing campaigns. |
| Slot occupied | `bag.At(ItemKind.DroneUpgrade, drone.PersistentId, 0)` tells you what's there. Use `Remove` to store it or explicitly request `swap: true`. |
| Cooling down | Wait five simulation seconds. Pausing stops the clock. |
| Out of charges | `bag.Recharge(item, 1)` spends scrap to refill one charge. `bag.Repair(item)` repairs the tool itself. |
| Charged but no repair | Activation and healing are separate operations. If another mod blocks the repair, activation has already spent a charge. |

Custom slots start at zero and follow the carrier's native slot count.
For ship upgrades use the mothership's `InternalId`. Permanent systems have
a separate rack with at least one slot and stay with the hull. Save the
item's `Key` and use `bag.Find(key)` to distinguish two identical welders.
Check `item.Uses` for the total and `item.UsageHistory` for the last 32 uses.

## Materials and recipes

Add this below the welder definition in **Setup**. It registers a recipe
and a modification. Neither spends anything until the player uses it.

```csharp
var welder = mod.ContentIdFor("welder");
Equipment.Items.Register(mod, "wire", new ItemSpec("Wire", weight: 0.25f));
var wire = new Ingredient(mod.ContentIdFor("wire"), 2);
Equipment.Recipes.Register(mod, "assemble",
    new Recipe(new[] { wire }, new[] { new Ingredient(welder) }, price: 3));
Equipment.Modifications.Register(mod, "cell", new ModificationSpec("Cell",
    item => item.Id == welder, maxStacks: 2, extraCharges: 1, ingredients: new[] { wire }));
```

- `bag.Craft(mod.ContentIdFor("assemble"))` spends two wire and three scrap
  for a welder. Use `bag.Grant(mod.ContentIdFor("wire"), 2)` for test supplies.
- `bag.Modify(item, mod.ContentIdFor("cell"))` trades two wire for an extra
  charge of capacity. The cell stacks twice. `Dismantle` returns salvage.
- `Equipment.Activating` lets you reject a use before charging. Watch
  `Equipment.Changed` for activation, wear, breakage, expiry and power
  changes. End lasting effects on cancellation or power loss. A failed
  reliability roll consumes a use and breaks the item.

## Save recovery

Materials stack. Each campaign can hold 4,096 item records within the
[storage size limit](storage.md#storage-limits-and-recovery).

Missing items keep their IDs, data and placements but remain inactive until
their provider returns. Missing modifications stop giving bonuses. Active
effects end on scene exit. Cooldowns save every 15 seconds and on exit.

If `Equipment.LoadFailed` is true, the API has preserved an unreadable
record. Check the log and [restore a backup](modded-runs.md#restore-a-backup)
if necessary. Items and native scrap save separately. A failed item write
refunds scrap while the game is running. A crash between writes can require
a restore.

[Equipment methods](reference/equipment.md) · [Save custom data](content.md#save-custom-state) · [Guide index](README.md)
