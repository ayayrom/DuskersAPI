# Track scrap, fuel and equipment

## See what made it back to the ship

Put this in [ShipNotes → Run](starters.md#how-to-use-the-examples).
In a campaign, select a drone that picked up scrap and type `shipnotes`.
Compare the amount on the drone with the amount already in storage.

```csharp
if (!Cargo.Available) { command.Alert("Start a campaign first."); return; }
var drone = World.SelectedDrone;
if (drone != null) command.Reply(drone.Name + " carries " + drone.Scrap);
command.Reply("Ship scrap: " + Cargo.Get(Supply.Scrap) + "/" + Cargo.Limit(Supply.Scrap));
```

Bring the drone home to deliver what it's carrying. To see the final change
after extraction, use the [mission debrief](mission-control.md#read-the-debrief).
Training and the title screen have no campaign inventory. `Cargo.Get` throws
if you call it there.

## Spend or award supplies

`Cargo.Add(Supply.Scrap, -3)` spends three scrap. A positive amount adds
to the balance. `Cargo.Set(Supply.Scrap, 3)` replaces the total with three.
Check `result.Succeeded` before awarding a purchase. Invalid amounts and
balances over capacity are rejected. Show `result.Reason` to the player.

| Supply | Meaning |
| --- | --- |
| `Propulsion` | Rechargeable fuel. |
| `Reserve` | Extra fuel used once propulsion runs out. |
| `Jump` | Fuel for system jumps. |
| `Rations` | Separate counter for mods, initially zero. Version 1.205 uses scrap for the old ration trade. |

`Cargo.RationsToNextDerelict` estimates travel days. A working gatherer
can take fuel from a pump in the same room. Find it with
`room.ItemsOfType<FuelAccess>()`. `drone.Extract(pump, 2, 1)` transfers
two units of reserve and one jump cell to the drone.

## Move equipment

For a test campaign, this **changes the starting loadout**. Add it in
**Setup**, start a fresh normal run and check slot one of the first drone.
It receives a scanner if the game can create and equip one.

```csharp
Campaign.Started.Subscribe(mod, player =>
{
    if (Campaign.Mode != GameModeEnum.Normal || player.Drones.Count == 0) return;
    var added = DroneAbilities.Grant(DroneUpgradeType.Scanner, out var scanner);
    if (!added.Succeeded) { Logger.LogWarning(added.Reason); return; }
    var equipped = Cargo.Equip(player.Drones[0], 0, scanner);
    if (!equipped.Succeeded) Logger.LogWarning(equipped.Reason);
});
```

Slots start at **0**. An occupied slot sends its previous upgrade to cargo.
If equipping fails after a grant, check cargo for the new scanner. On the
map use `Cargo.Unequip(drone, slot)` to put an upgrade back into storage.
During a mission inspect `drone.Equipment`, which includes empty slots.

`Cargo.Count(category)` reports occupied slots. `Resize(n)` sets capacity
per category and requires enough free space to shrink. `Discard(item)`
permanently removes an item.

## Use the native workshop

On the campaign map, check `Workshop.Available` before offering a
purchase. Close the native modification and trade panels first. This
example spends scrap on a speed upgrade for the first drone. Run it
once from a map action after the player chooses to buy.

```csharp
var fleet = Fleet.Members;
if (!Workshop.Available || fleet.Length == 0) return;
var speed = System.Array.Find(Workshop.Options(fleet[0]),
    option => option.ModificationType == typeof(DroneSpeedMod));
if (speed == null) return;
Logger.LogInfo(speed.Name + " costs " + speed.ScrapCost + " scrap");
var result = speed.Apply();
if (!result.Succeeded) Logger.LogWarning(result.Reason);
```

- `Options(target)` lists eligible work even when the player cannot yet
  afford it. Supply a fleet drone, an installed or stored upgrade,
  `ShipSystems.Ship` or a member of `ShipSystems.Slots`. The game only
  offers slot repairs on the most worn working slot above its threshold.
- Each quote buys one operation. `Apply()` rechecks ownership, eligibility,
  price and funds after `GameActions.Before`. Ask for a fresh quote if the
  price changes or if you want to refill again.
- `Workshop.CraftCost(type)` returns the scrap cost for a gatherer,
  generator or tow upgrade. A null value means the recipe is unavailable.
  `Workshop.Craft(type, out var item)` buys one and puts it in cargo.
- `Workshop.ScrapValue(item)` gives the native scrap yield for an upgrade
  in cargo. `Workshop.Recycle(item)` **permanently removes it** and credits
  the scrap. Installed equipment and purchases that would overflow storage
  are refused. Uninstall gear first.

These actions use `workshop.apply`, `workshop.craft` and
`workshop.recycle` in [action hooks](plugin-lifecycle.md#intercept-actions).
Their cargo notifications arrive after the inventory and balance updates.
For items supplied by a mod, see [custom equipment](equipment.md).

## Watch changes

Subscribe to `Cargo.Changed` and filter by `change.Inventory == Cargo.Native`
to watch the player's cargo. A null `change.Resource` signals a list or
capacity change. Defer further changes until the operation finishes.
`Cargo.Collected` reports scrap pickups. `Cargo.FuelCollected` fires as a
gatherer's fuel counters increase.

[Cargo methods](reference/cargo.md#cargo) · [Trade goods](trading.md) ·
[Custom equipment](equipment.md) · [Guide index](README.md)
