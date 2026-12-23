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
| `drone.Teleport(room)` | Choose a known room. Check `drone.Room` after the move. |
| `drone.Shield(true)` | Check `ShieldHealth`. `RadiationProtection(true)` also needs the radiation modification. |
| `drone.Stealth(true)` or `drone.Sonic(true)` | Read `Hidden` or `SonicActive`. Pass `false` to turn it off. |
| `drone.Restock(type, count)` or `Charge(type, power)` | Pass the desired total within native limits. |
| `drone.Boost(mod, 1.5f, out var effect)` | Dispose `effect` to end this speed boost early. It also expires on mission exit. |

For field repairs, choose an object from `drone.RepairTargets`. The default
`FieldRepair(target)` consumes a repair kit. The tested 1.205 build lacks
a native kit definition. A mod that charges its own cost can pass
`useKit: false` after collecting payment.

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

[Drone actions](reference/drones.md#dronehandle) · [Devices](reference/devices.md) ·
[Guide index](README.md)
