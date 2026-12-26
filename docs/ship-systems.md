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
A ship scan can succeed with gaps. Check each `RoomScan.Scanned` and
read `room.ScannerBroken` and `room.MotionBroken` for local outages.
`Devices.Changed` reports connection and configuration changes.
`panel.IsKnown` reflects whether the game can currently find the device.
`WasScanned` records an earlier scan. Inspect `IsStunned` and
`StunRemaining` before issuing a command. On a working combat device,
`Stun(seconds)` applies a stun and `Stun(0)` clears it.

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
  for arrival. `TransportGroup(room, first, second)` checks the whole
  group before issuing one command. Include towable disabled drones
  or salvage after releasing any attached tow. Wait for a newly spawned
  drone to initialize on the next frame. A trip between two receivers goes
  through the boarding vessel. While waiting for the second leg,
  `drone.PendingTransport` holds the destination and `drone.Remove()`
  refuses removal. If a landing fails, earlier arrivals stay put.
- **Find a power source.** The game runs an installed Ship Surveyor on
  initialization. For a scripted reveal, `Survey(true)` shows the layout
  and radiation overlay even without that upgrade. Scan or explore the
  target so `RemotePower(room, true)` can find
  a known working inlet.
- **Reroute power.** With a Power Manager, call
  `ReroutePower(sourceRoom, firstRoom, secondRoom)`. The destinations
  must form a connected grid with the powered inlet. Its own room counts
  toward `inlet.Capacity` and stays out of the destination list. Use
  `SetPowerConnection(sourceRoom, targetRoom, true)` to add a connection
  or pass `false` to disconnect it. Rooms downstream can also lose power.
  Inspect `inlet.PoweredCount` and `room.Sources` for the result.
- **Use a fixed system.** `Cannon(room)` causes a breach. `Overload(room)`
  requires powered, known electronics. `Soder(door)` welds a door shut.
  `ShipSystems.Decontaminate(room)` spends one charge on an irradiated
  room. `room.Decontaminate()` is a direct override and leaves the charge
  count unchanged. `Restock(type, count)` sets remaining charges.
- **Check salvage.** With a collector, `Recovering` lets you set `Chance`
  for one roll. Leave it null for normal odds. `Collected` reports successes
  and `CollectorStatus` gives the exit summary.

[Device and ship methods](reference/devices.md) · [Device tests](../tests/Integration/Probe/DeviceChecks.cs) · [Guide index](README.md)
