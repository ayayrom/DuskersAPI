# Cargo and fuel

Use `Cargo` on the game thread. Check `Cargo.Available` before reading
quantities. Training and the title screen have no campaign inventory.

```csharp
if (Cargo.Available)
{
    var result = Cargo.Add(Supply.Scrap, -3);
    if (!result.Succeeded) return result.Reason;
}
```

`Set` replaces a quantity. `Add` takes a signed change. Both reject
underflow, overflow and quantities above the current ship's limits.
`Supply.Propulsion` is rechargeable fuel. `Supply.Reserve` is the
extra stock that travel consumes after the charge runs out. `Supply.Jump`
is jump fuel. The game uses scrap for the old ration trade in 1.205.
`Supply.Rations` gives mods an independent campaign counter starting at
zero. Mods decide when to spend it. `RationsToNextDerelict` reads the
game's estimate of travel days.

## Move equipment

`Cargo.Items` lists the native inventory items. Use `Cargo.Count(category)`
to see how many slots a category occupies. `Resize(n)` saves the per-category
capacity. Downsizing requires enough free space. `Discard(item)` removes
a specific cargo item permanently.

On the galaxy map, pass the current player's `IDrone` and a zero-based
slot to `Cargo.Unequip(drone, slot)`. Use `Cargo.Equip(drone, slot, item)`
with a `BaseDroneUpgrade` from cargo. If the slot is occupied the other
upgrade goes into storage. A stale drone or a missing item fails the action.

## During a mission

`DroneHandle.Equipment` includes empty slots. `Scrap`, `PropulsionFuel` and
`JumpFuel` show what each drone carries. `drone.Extract(pump, 2, 1)`
immediately moves two days of reserve and one cell from a `FuelAccess` in
the same room into a working gatherer. The drone still has to return home.
Find pumps with `room.ItemsOfType<FuelAccess>()`.

Subscribe with `Cargo.Changed.Subscribe(mod, change => ...)` to observe
native inventory refreshes and supply changes. Filter on
`change.Inventory == Cargo.Native` for personal cargo. A null
`change.Resource` indicates a list or capacity change. `Cargo.Collected`
reports a scrap pickup and `Cargo.FuelCollected` reports each increase in
either gatherer fuel counter. Defer further changes until the current
operation finishes.
