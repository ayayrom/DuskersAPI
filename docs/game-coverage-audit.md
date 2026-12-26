# Duskers 1.205 API coverage audit

The highest-impact bugs were **travel to a stale destination after a veto** and
**incomplete mission recovery**. DuskersAPI 1.2.0 fixes both. This audit
compares Windows Duskers 1.205 against the 1.1.1 working tree based on
`e802d32`, including the session-profile version fix. Each game launch used
a disposable copy and test profile. Two further high-priority problems
surfaced when checking [upgrades from the published ZIPs](#upgrades-from-the-published-zips)
and [repeated saves](#replacing-a-locked-record). Both have fixes in 1.2.2.

## Priorities and reproductions

| Priority | What went wrong | What 1.2.0 checks |
| --- | --- | --- |
| High | Highlight ship A, veto `SelectShip`, then call `Travel.Visit(B)`. Travel succeeded at A and cost one day and one propulsion fuel. The equivalent system veto spent one jump fuel. | The [travel probe](../tests/Integration/Probe/TravelChecks.cs) checks failed selection and gate requests, including an already-selected target. Vetoes cost no fuel or days. Allowed visits, jumps and gate travel still complete. |
| High | A successful restore could leave an unpowered room attached to a live inlet or lose a pending group transport. Another host could generate different devices after a layout retry. | [Checkpoint recovery](#checkpoint-recovery) checks linked state, inventory, layout and actor identities. Failed layout attempts keep the seeded placement stream. |
| High | Removing a swarm, then pausing before native cleanup, left its manager polling a destroyed sound source. Removing one follower left a destroyed member in the group. | The [enemy](../tests/Integration/Probe/EnemyChecks.cs) and [hazard](../tests/Integration/Probe/HazardChecks.cs) probes check removal during initialization, a surviving group, stale IDs and cleanup across pause and resume. |
| High | A transient Windows lock could stop the final rename of a backup or a profile being restored. Empty session profiles could open without the game version. | [Backup](../tests/ProfileModsTests.cs) and [restore](../tests/RestoreTests.cs) checks cover retries and failure paths. [Session checks](../tests/Integration/Probe/CooperationChecks.cs) verify the version stamp. |
| Medium | Duplicated labels could send a teleporter to the wrong room or weld the wrong door. A cancelled order could still start walking. | Reject ambiguous targets. [Order checks](../tests/Integration/Probe/OrderChecks.cs) interrupt dispatch, replace a power supplier and disable a pump during approach. |
| Medium | Renaming a room counted as movement. Moving to a different room with the same label did not. | `Mission.DroneRoomChanged` uses the room instance ID. A rename produces zero transitions and the move produces one. |
| Medium | A 1,025-stop route made both queue reads and capture throw. A timer of 10,000,001 seconds failed during restore. Unity clamped speed 101 to 100 after the API reported success. | Validate before replacing state. The probe checks accepted limits of 1,024 stops, 10,000,000 seconds and speed 100. |

### Checkpoint recovery

The original restore reported success even when the resulting ship was
inconsistent. The probes compare the immediate result before another
simulation tick, then exercise the restored controls.

| Experiment | Observed gap | Check after restore |
| --- | --- | --- |
| Power an inlet after capturing an unpowered room | The inlet and one source stayed active | The room, inlet and source list agree. Two inlets can serve the same room. |
| Take a receiver offline and use the transporter | Offline receiver and stale cooldown | Readiness, delayed two-drone trip, destination and cooldown survive transfer. |
| Capture a drone with two gatherers mid-pump | Both upgrades expected a live pump and capture threw | The first gatherer resumes the transfer. The spare retains its inventory. |
| Clear a flagged room | Flag returned in the ordinary room color | The label matches the flag and no duplicate event fires. |
| Survey a terminal, arm a defense and release a vent | Stale discovery and device state | Terminal access and commands, defenses, health, stuns, vent count and delay round-trip without another outbreak. |
| Disable a drone or change active equipment | Lost towability, shield, concealment, motion coverage or speed | Repair and tow state, native links and working upgrades return. Powered speed returns from 1.0 to 1.3 and still stacks with a separate modifier. A deliberately unpowered upgrade stays off after revival on another host. |
| Swap two fleet slots | Health and position could be applied to the wrong drone | Drone-only preparation refuses the mismatch. Reversing the swap permits the same frame. |

[Format 2](multiplayer.md#transfer-a-mission) carries the additional state.
A 1.2 reader accepts existing format 1 frames. Senders can use
`MissionCheckpoint.CaptureForPeer(parts, 1)` for a 1.1 reader. Format 1
cannot recover fields that its writer omitted. For a linked fleet, capture
Environment, Drones, Equipment and Routes together. Apply only after matching the
campaign, active roster, installed gear and dynamic objects.

### Save safety

The first audit run passed 28 of 29 scenarios. A final backup rename
failed with access denied and the replay passed on retry. A later full
run also caught a denied directory move during profile restoration.
The cause of those locks is unknown.

In a controlled Windows test a lock released after 40 ms succeeded on
attempt three. A persistent lock still failed after four attempts. An
unlocked backup took one attempt. Retries wait 25, 50 and 75 ms only
while the original directory exists and the destination is free. This
can add up to 150 ms on the game thread. A failed backup still blocks
a destructive reset.

A separate upgrade test saved a campaign in 1.1.0, switched the plugin
and patcher to 1.2.0 and removed the mod supplying a custom upgrade.
All 56 files in the automatic backup matched the original bytes. After
reinstalling the mod and restoring that backup, the drone retained its
flight history, the cargo matched and the custom upgrade worked again.

### Upgrades from the published ZIPs

**High priority.** Installing the GitHub 1.2.1 ZIP over 1.2.0 left
`Loading [DuskersAPI 1.2.0]` in the BepInEx log and 1.2.0 in
`DuskersAPI.mods`. With only the API installed, the version change
triggered no backup. Both ZIPs dated the plugin 1 January 2000.
BepInEx 5.4.23.6 checks the path and last write time before reusing
metadata. Changing only the test DLL's time by two seconds restored
version detection and created one backup.

In 1.2.2 the [packager](../tools/Thunderstore/Package.cs) derives times
from plugin and patcher contents at ZIP's two-second resolution. The
test installer preserves them. The [package tests](../tools/Thunderstore/DistributionTests.cs)
compare repeated builds and check extracted times after a replacement.
The [recovery instructions](compatibility.md#an-upgrade-still-shows-the-old-version)
also worked on the affected 1.2.1 copy.

Installing 1.2.2 over each earlier ZIP updated both the log and the
profile manifest. The API created one backup on upgrade and none on
restart. A mod requiring 1.2.2 loaded. In separate campaign tests, all
55 files from 1.2.0 and all 54 files from 1.2.1 matched their backups
byte for byte. Restoring each backup recovered the flight history,
materials and working custom upgrade.

### Replacing a locked record

**High priority.** The published 1.2.1 DLL passed 30 of 33 Windows
scenarios on a repeat run. Co-op, Cannon and Soder stopped during
setup while saving a drone note or equipment metadata. The failures
occurred in `File.Replace` with [Windows error 1175](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-replacefilew#return-value). Holding the
previous generation open reproduced this error. The original source
of the locks is unknown.

With a disposable game probe, the 1.2.1 writes failed under 35 ms and
65 ms locks. The 1.2.2 writes succeeded, preserved the old bytes as
the previous generation and left no pending file. A persistent lock
still failed and the committed record remained readable. All three
scenarios passed separately on 1.2.2.

The [file helper](../src/Saves/ProfileFiles.cs) retries a replacement
only while both files remain in place. It requests delays of 25, 50
and 75 ms on Windows. Nine successful writes across one regular profile
and two co-op processes took 42–252 ms including file I/O, scheduling
and waiting for the lock holder. With a persistent lock, the same probe
reported the error after 189–285 ms. These are observations on one PC.

The same retry rule covers the plugin manifest, load profiles and
restore requests. The [storage tests](../tests/StorageTests.cs) check
transient and persistent locks and verify that a partial rename stops
further attempts.

## Previously missing controls

The installed game loaded **19 of 21** named drone upgrade definitions.
`Repair` and `SwarmTurret` had no definition. Check
`DroneAbilities.Available(type)` before granting equipment. Mods can
provide their own repair cost and use [field repair](drone-abilities.md)
without a kit. The turret tested here was `BruteTurret`.

| Area | Supported in 1.2.0 |
| --- | --- |
| [Room controls](rooms-and-doors.md) | Read, set and clear flags, clear all flags and subscribe to changes. Resolve a drone's recorded room in a snapshot and check local sensor outages. |
| [Ship systems](ship-systems.md) | Reroute power, inspect inlet capacity, transport groups including towable wrecks and use a decontamination charge. Direct room cleanup remains available as a scripted override. |
| [Drone orders](drone-control.md#chain-orders) | Approach, gather scrap, pump fuel, operate generators and terminals, pry, tow and chain steps with completion or cancellation results. |
| [Drone equipment](drone-abilities.md) | Exchange reachable slots, including empty ones, observe native upgrade and slot changes, and use the teleporter modification on sensors and traps. |
| [Campaign workshop](cargo.md#use-the-native-workshop) | Quote native modifications, spend scrap on repairs and refills, assemble the three upgrades offered by the current menu and recycle stored gear. The older crafting helper omitted Tow. |
| [Investigations](stories.md#read-the-games-investigations) | Read changes to Pandemic, Cosmic Event, Super Predator, Grey Goo and Singularity without granting achievements. |

### Ship upgrade coverage

The game defines six removable ship systems and five fixed systems.
Use [the ship guide](ship-systems.md) to distinguish actions that consume
an upgrade from overrides for scripted encounters.

| Installed system | API path |
| --- | --- |
| Ship Surveyor | Runs during native initialization. `ShipSystems.Survey(true)` reveals the layout and radiation directly, even without the upgrade. |
| Long Range Scanner and Quarantine Bypass | `Scan(true)` requires the scanner. `CanBypass(ship)` checks quarantine access. |
| Remote Power and Power Manager | `RemotePower` switches the source. `ReroutePower` and `SetPowerConnection` edit its grid. |
| Transporter | Check `Destinations` and `TransportReady` before `Transport` or `TransportGroup`. |
| Cannon, Overload, Soder and Decontaminate | The corresponding `ShipSystems` methods run the installed system. `RoomHandle.Decontaminate()` cleans a room directly. |
| Collector | Native extraction rolls raise `Recovering` and successful collection raises `Collected`. |

### What still needs mod code

| Priority | Boundary | How to handle it |
| --- | --- | --- |
| High for host migration | A checkpoint updates an existing scene. Restoring a vent's timer cannot recreate a swarm that already emerged. | Reconcile spawned and removed enemies, loose loot, deployables and equipment first. [Bind transient IDs](multiplayer.md#transfer-a-mission) before calling `Prepare`. |
| High for multiplayer | A successful checkpoint exchange does not establish who controls the mission. | A controller must handle transport, host election, message ordering and permission to issue commands. |
| Medium for automation | Chained orders belong to the local game. A route restore discards the remaining orders. | Use [order results](drone-control.md#chain-orders) to track progress and decide which steps still apply on the new host. |
| Low for presentation | Save frames omit camera motion, sound playback, arbitrary commands and callbacks. | Rebuild local effects from the restored state. Register callbacks locally. |

## Repeated live queries

| One complete sweep | Original median | Patched median | Change |
| --- | ---: | ---: | --- |
| Five [door partial states](../src/Gameplay/DoorControl.cs) | 37.32 µs | 1.88 µs | Cache field lookups and validate each live door once. |
| Five [room occupant lists](../src/Gameplay/RoomControl.cs) | 8.19 µs | 2.37 µs | Scan native fleet and salvage lists and wrap only matching drones. |

Each median uses six warmed batch averages from two runs per build in
reverse order with 1,024 door sweeps or 512 room sweeps per batch.
The fixture had four occupants across five rooms. Aggregate results
matched. These timings apply to these queries on this machine.

The [allocation probe](../tests/Integration/Probe/AllocationChecks.cs)
observed zero managed heap growth over 32,768 calls each to cached
`Mission.Current`, idle monitoring and same-frame plugin updates. Mono's
heap counter can miss allocations satisfied from free pages. The portable
benchmark recorded zero allocations when disabled or idle. Keeping room
identity added 80,000 bytes over 600,000 active frames. Reusing the
listener list saved 320,000 bytes in the same test, reducing total
allocations from 5,574,720 to 5,334,720 bytes with no collections.

## Verification and limits

- The Release build passed with both the installed libraries and the
  release workflow's reference assemblies. Portable mission tests,
  the five-launch portable campaign and [API checks](compatibility.md#verify-an-api-change)
  passed. The reference covers 242 public types in 21 topics.
- Against 1.1.0 the comparison found 98 added binary entries and 97 added
  source declarations. All 2,273 earlier binary entries and 2,223 source
  declarations matched, including `MissionCheckpoint.FormatVersion`.
- All 33 scenarios in the [Windows suite](verification.md#installed-game)
  passed. Nine additional runs with the plugin built against the release
  references passed. They covered travel, boarding, orders, abilities,
  the workshop, ship systems and checkpoint exchange. The local runner
  omitted optional tracing and supplied starter build paths through
  MSBuild. The portable campaign ran separately from the launcher
  configuration tests.
- Fresh Windows installs from manual release ZIPs and local Thunderstore
  packages both completed a campaign with example mods. All four platform
  archives passed internal and external checksum checks. Six guide examples
  compiled against the installed libraries.
- A probe compiled against 1.1.0 ran its cooperation scenario against
  1.2.0 without recompilation. A workshop sweep covered all 19 loaded
  drone definitions and six removable ship systems. The test checked
  20 jobs with fresh equipment and 47 with worn or depleted equipment.
  Each job charged its quoted price. Separate runs recharged Cannon,
  Decontaminate and Overload to two, three and four charges respectively.
- The transfer tests used separate processes and isolated profiles with
  seed 53121. This exercises a layout retry and recovery on a fresh host.
  A 1.2 reader loaded frames from both builds. A 1.1.0 reader restored
  the negotiated 2,038-byte frame from 1.2 and returned identical bytes.
  The legacy test harness stamped the game version to match the fixed
  session initialization. Live network delivery, latency and host
  election were outside these tests.
- On 1.2.1 the same two-process test passed on six layouts with five to
  seven rooms. The standard probe uses seed 53121. Disposable probe
  builds also tested 1, 1729, 13004, 77777 and 2147483647. Zero was
  rejected as required by `Determinism.Begin`.
- Only the Windows native game ran locally. Portable tests and archive
  checks cannot establish native Linux, macOS or Proton behavior.

### Published example packages

The local 1.2.0 ZIPs passed the installation tests. Checking the actual
downloads exposed a separate packaging error on all four platforms.
MSBuild inherited the release version, so the example assemblies and ZIPs
said 1.2.0 while BepInEx and the guides said 1.0.0. The examples worked
once installed. The first packaging attempt also stopped on an HTTP 503.

In 1.2.1 the projects specify their own versions. The [package tests](../tools/Thunderstore/DistributionTests.cs)
simulate an inherited version and check the example names. The new guide
check caught the mismatch in all four original downloads. The
[download tests](../tools/Thunderstore/DownloadTests.cs) cover transient
errors, server delays, missing files and corrupt responses.
