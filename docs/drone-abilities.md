# Use a drone's upgrades

## Scan the room for hidden salvage

Equip a drone with a scanner and send it into a room. With the following
code in [ShipNotes → Run](starters.md#how-to-use-the-examples), select the
drone and type `shipnotes`. The scan uses the installed upgrade. It can
reveal hidden scrap even if the room looked empty.

```csharp
var drone = World.SelectedDrone;
if (drone == null) { command.Alert("Select a drone first."); return; }
var result = drone.ScanSalvage();
if (result.Succeeded) command.Reply("Scanned " + drone.Room.Label);
else command.Alert(result.Reason);
```

If you see `A working, powered Scanner upgrade is required.`, check which
drone is selected and what it has installed. If the scanner is cooling
down, wait inside the room. A successful scan can still find nothing.

**Need a scanner for a test?** On the campaign map, check
`DroneAbilities.Available(DroneUpgradeType.Scanner)`. Use
`DroneAbilities.Grant(DroneUpgradeType.Scanner, out var scanner)` to put one
in cargo, then [equip it](cargo.md#move-equipment).

## Check whether an ability worked

| Action | What to look for |
| --- | --- |
| `drone.Motion(true)` | Read `room.Motion`. Inactive or inconclusive readings tell you less than a clear room. |
| `drone.Teleport(room)` | Check `TeleportReady` and choose a known room with a unique label. Release any tow first. |
| `drone.Shield(true)` | Check `ShieldHealth`. `RadiationProtection(true)` also needs the radiation modification. |
| `drone.Stealth(true)` or `drone.Sonic(true)` | Read `Hidden` or `SonicActive`. Pass `false` to turn it off. |
| `drone.Restock(type, count)` or `Charge(type, power)` | Pass the desired total within native limits. |
| `drone.Boost(mod, 1.5f, out var effect)` | Dispose `effect` to end this speed boost early. It also expires on mission exit. |

For field repairs, choose an object from `drone.RepairTargets`. The default
`FieldRepair(target)` consumes a repair kit. The tested 1.205 build lacks
a native kit definition. A mod that charges its own cost can pass
`useKit: false` after collecting payment.

## Approach an object

These 1.2.0 calls can start a walk before the upgrade acts. For a result
after arrival, use the corresponding [queued order](drone-control.md#chain-orders).

| Action | What happens |
| --- | --- |
| `drone.GatherAll()` | The gatherer approaches a known pump and collects accessible scrap. Watch `IsPumpingFuel`, `IsGathering`, `PropulsionFuel`, `JumpFuel` and `Scrap`. Use `Gather(pile)` or `Extract(pump, days, cells)` for direct transfers. |
| `drone.Generator(true)` | The generator supplies a working inlet. If another source activates the inlet before arrival, the order stops. |
| `drone.Interface(true)` | The interface approaches a known, powered terminal in this room. Check `panel.Connected`. For either the generator or interface, pass `false` to disconnect or cancel the approach. |
| `drone.Pry(door)` | Use the pry upgrade on a closed door in this room. Vacuum exposure blocks the action by default, including at arrival. |

## Transfer an upgrade

Use `drone.SwapUpgrade(0, other, 1)` to exchange the first slot on this
drone and the second on a nearby drone. An empty slot receives the other
item. Both indexes are zero-based. Finish pumping, gathering, towing
and upgrade approaches first. `Cargo.Equip` handles loadouts on the map.

When `Api.Supports("drone-upgrades")` is true, `World.DroneSlotChanged`
reports each removal and installation. `World.DroneUpgradeChanged`
reports native activation, cancellation, power, low charge and expiry
notifications with the current owner and slot. Reviving a disabled drone
restores power to previously working upgrades.

## Prefer patrol bots with a turret

Add this in **Setup**. With an armed turret and several enemies in its
firing cone, the drone prefers a patrol bot when it can aim at one.

```csharp
Turrets.Aiming.Subscribe(mod, shot =>
{
    foreach (var target in shot.Candidates)
        if (target is PatrolBotEnemy && shot.AimAt(target)) break;
});
```

`SetTurret(true, safety: true)` arms with the safety engaged.
`SetTurret(true)` releases it. Movement can disarm the turret.
Check `Bullets`, `TurretArmed` and `TurretSafety` if it fails to fire.

## Place and recover devices

`drone.Deploy(type, out var device)` uses the corresponding upgrade.
Watch `Deployables.Placed` and `Deployables.ConnectionChanged` to track
devices. A sensor's `Motion` depends on its connection. Native signal checks
can override `SetConnection(true)`.

`Retrieve(type, out int count)` uses normal pickup rules. A recovered device's
handle expires, so check `IsCurrent` before using it again. Only traps,
mines and stun devices support `Detonate()`.

A teleporter with `ModificationStorageIdEnum.TeleportMod` can move a
nearby sensor or trap. Call `drone.TeleportDevice(device, room, out var moved)`
and use `moved` after success. The game replaces the original object, so
its old handle and entity key expire. The drone stays in its room. Keep
only one device of that kind within four units of the drone.

[Drone actions](reference/drones.md#dronehandle) · [Devices](reference/devices.md) ·
[Guide index](README.md)
