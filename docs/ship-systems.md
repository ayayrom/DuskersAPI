# Ship systems and derelict devices

## On the campaign map

`ShipSystems.Ship` is the player's current vessel. Inspect `Slots` and
`Installed` or call `Get(ShipUpgradeType.Transporter)`. `Working(type)`
also checks for breakage.

- `Grant(type)` creates a native upgrade in cargo. `Grant(type, true)`
  mounts it directly. Use `Install(upgrade)` and `Store(upgrade)` to move
  a removable upgrade. Duskers stores a single fixed system at the end of
  its installed list. A second fixed system is rejected.
- `SetSlot(slot, failureChance, missions, broken)` edits slot wear, measured
  in missions, and failure probability from 0 to 1. The native
  `slot.BreakProbability` is a percentage. Duskers skips its failure roll
  at 15% or less. Empty a slot before breaking it.
- `ScannerRange(near, far)` sets the current map's radii. `Scan(false)`
  performs a short-range scan. `Scan(true)` requires a working long-range
  scanner. `CanBypass(ship)` checks quarantine against the installed bypass.

## On the derelict

`Devices.Terminals`, `Devices.Defenses`, `Devices.Receivers` and
`room.Devices` return mission-bound handles. Inspect `Health`, `CanRepair`
and `Destroyed`. Use `Damage` or `Repair` for a supported device.
`Devices.Changed` reports connections, configuration, defense toggles,
API repairs and receiver power changes.

```csharp
var terminals = Devices.Terminals;
if (terminals.Length == 0) return;
var panel = terminals[0];
panel.Configure(panel.Features | TerminalFeatures.ShipScan);
if (!panel.Connected && !panel.Connect().Succeeded) return;
if (panel.Scan(out RoomScan[] readings).Succeeded)
    foreach (var reading in readings) Log(reading.Room.Label + " " + reading.Reading);
```

`Connect()` scripts a link to a powered terminal. A normal drone interface
also creates a link. Call `Connect(false)` to disconnect. Other capabilities
include `Survey()` and `ControlDefense(gun, true)`. Use `SetArmed` on the
defense for direct control. Arming a powered defense can endanger drones.

## Ship abilities

- `ShipSystems.Survey(true)` reveals the layout and radiation overlay directly.
  `Radiation` returns rooms with a warning or contamination. Remote power
  needs a known, working inlet. Scan or explore the room first.
- `receiver.SetReceiver(true)` brings a receiver online. Check
  `TransportReady` and `Destinations` before `Transport(drone, room)`.
  The boarding vessel is a valid endpoint. A successful request may still
  have a delay. Confirm arrival through the drone's room event.
- `RemotePower(room, on)`, `Cannon(room)`, `Overload(room)` and
  `Soder(door)` use the installed upgrades. Cannon fire causes a breach.
  Overload needs known working electronics in a powered room. Soder welds
  the target shut. `Restock(type, count)` sets the remaining charges.
- With the collector installed, set `roll.Chance` in
  `ShipSystems.Recovering` to override a recovery roll. Leave it null for
  native odds. `Collected` reports successes. Read `CollectorStatus`
  for the native summary. The game reclaims these items on exit.

The [device checks](../tests/Integration/Probe/DeviceChecks.cs) run with
`--campaign-only --board`. Run `--campaign-only --systems` for the cannon
or append `--soder`, `--overload` or `--collector` for another fixed system.
