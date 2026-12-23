# Scan a derelict from a terminal

## On the derelict

Connect a drone with an interface upgrade to a powered terminal that
supports a ship scan. Put this in [ShipNotes → Run](starters.md#how-to-use-the-examples)
and enter `shipnotes`. You'll see a reading for each room in the scan.

```csharp
var panel = Array.Find(Devices.Terminals, t =>
    t.Connected && (t.Features & TerminalFeatures.ShipScan) != 0);
if (panel == null) { command.Alert("Connect to a ship scan terminal."); return; }

var result = panel.Scan(out var readings);
if (!result.Succeeded) { command.Alert(result.Reason); return; }
foreach (var reading in readings)
    command.Reply(reading.Room.Label + " " + reading.Reading);
```

If you see `Connect to a ship scan terminal.`, check which capabilities
the connected terminal has. It may only support a survey or defense controls.
If the scan itself fails, check `panel.Powered` and `panel.Destroyed`.
`Devices.Changed` reports connection and configuration changes.

When scripting a custom encounter you can add the capability with
`panel.Configure(panel.Features | TerminalFeatures.ShipScan)`. This preserves
the existing features. `panel.Connect()` makes a remote connection to a
working, powered terminal. Use `Connect(false)` to disconnect.

`Devices.Defenses` lists guns. Arming one with `panel.ControlDefense(gun, true)`
or `gun.SetArmed(true)` can put drones in danger.

## On the campaign map

`ShipSystems.Ship` is the current vessel. To log whether it can use a
transporter, add this to **Setup**. Check the log each time the map loads.

```csharp
Campaign.MapReady.Subscribe(mod, player =>
    Logger.LogInfo("Working transporter: " + ShipSystems.Working(ShipUpgradeType.Transporter)));
```

| Goal | What to do |
| --- | --- |
| Fit an upgrade | `Grant(type)` puts one in cargo. `Grant(type, true)` mounts it. Use `Install` and `Store` for removable systems. A ship accepts one fixed system. |
| Change wear | `SetSlot(slot, failureChance, missions, broken)` takes a fraction from 0 to 1. The native slot displays a percentage. The game skips rolls at 15% or less. Empty a slot before breaking it. |
| Scan the map | `ScannerRange(near, far)` sets radii. `Scan(false)` performs a short scan. `Scan(true)` requires a working long-range scanner. |
| Check quarantine | `CanBypass(ship)` checks the player's installed bypass. |

## Ship abilities

- **Transport a drone.** Bring a receiver online with `SetReceiver(true)`.
  Check `ShipSystems.TransportReady`, choose from `Destinations` and call
  `Transport(drone, room)`. Watch [room changes](drone-control.md#events)
  for arrival. Travel can take time.
- **Find a power source.** `Survey(true)` reveals the layout and radiation
  overlay. Scan or explore the target so `RemotePower(room, true)` can find
  a known working inlet.
- **Use a fixed system.** `Cannon(room)` causes a breach. `Overload(room)`
  requires powered, known electronics. `Soder(door)` welds a door shut.
  `Restock(type, count)` sets remaining charges.
- **Check salvage.** With a collector, `Recovering` lets you set `Chance`
  for one roll. Leave it null for normal odds. `Collected` reports successes
  and `CollectorStatus` gives the exit summary.

[Device and ship methods](reference/devices.md) · [Device tests](../tests/Integration/Probe/DeviceChecks.cs) · [Guide index](README.md)
