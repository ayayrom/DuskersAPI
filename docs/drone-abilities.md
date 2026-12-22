# Drone abilities

On the map, check `DroneAbilities.Available(type)` before using
`DroneAbilities.Grant(type, out var item)`. This adds a native upgrade to
cargo. Use `Cargo.Equip(member, slot, item)` to install it.

In a mission use a current `DroneHandle`. Check the returned
`ActionResult.Succeeded` before relying on a change.

| Action | Result to inspect |
| --- | --- |
| `ScanSalvage()` | Reveals hidden loot in the current room. |
| `Motion(true)` | Read `room.Motion` for each room. Inactive and inconclusive readings are distinct from clear. |
| `Teleport(room)` | Requires a known destination. Check `drone.Room` after moving. |
| `Shield(true)`, `RadiationProtection(true)` | Check `ShieldHealth` and `ProtectedFromRadiation`. The latter needs the shield active and the radiation modification installed. |
| `Stealth(true)`, `Sonic(true)` | Read `Hidden` and `SonicActive`. Pass false to switch off. |
| `Restock(type, count)`, `Charge(type, power)` | Set absolute ammunition, uses or battery charge within native limits. |
| `Boost(mod, 1.5f, out var effect)` | Dispose the effect to remove just that speed modifier. Mission exit and mod unloading also release it. |

`RepairTargets` lists damaged objects in range. `FieldRepair(target)`
consumes a repair kit. The 1.205 build tested here lacks a native kit
definition. A mod supplying its own repair ability can pay its own cost
and call `FieldRepair(target, useKit: false)` to invoke the target's repair.

## Turrets

`SetTurret(true, safety: true)` arms with safety engaged. Use
`SetTurret(true)` to release the safety. Movement can disarm the turret.
Read `Bullets`, `TurretArmed` and `TurretSafety`. The game chooses candidates
by range, visibility and firing angle for each shot. For example, prefer a
patrol bot when one is in the firing cone.

```csharp
Turrets.Aiming.Subscribe(mod, shot =>
{
    foreach (var target in shot.Candidates)
        if (target is PatrolBotEnemy && shot.AimAt(target)) break;
});
```

## Deployables

`Deploy(type, out var device)` drops a sensor, probe, lure, proximity mine,
trap or stun device using its installed upgrade. `Retrieve(type, out int count)`
uses the upgrade's pickup rules. A collected device becomes stale.

Subscribe to `Deployables.Placed` and `Deployables.ConnectionChanged` or
enumerate `Deployables.All`. Check `IsCurrent` before reading `Kind`, `Room`,
`Connected` or a sensor's `Motion`. Use `SetConnection(false)` to cut
the signal and `SetConnection(true)` to restore it. Native signal checks
can change the link again. `Detonate()` accepts traps, mines and stun devices.
