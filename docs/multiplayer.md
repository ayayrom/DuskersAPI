# Build a multiplayer integration

The multiplayer hooks start in 1.1.0. Use DuskersAPI 1.2.0 on every peer
for the expanded mission checkpoints. The multiplayer plugin owns the connection,
lobby, player permissions, packet order and choice of the next host. The API
handles local game state. Do all game work on the main thread and use
`mod.Post` when a message arrives on a network thread.

## Register a controller

Declare `[BepInDependency(DuskersAPI.Plugin.PluginId, "1.2.0")]` and start with
`Mods.Register(this, start: Setup)`. If Setup throws, the API releases the mod's
subscriptions, patches and controller. Keep the context and dispose it when
your plugin unloads.

```csharp
private bool replica;
private int remoteDrone;
private SteeringInput buttons;

private void Setup(ModContext mod)
{
    if (!Api.Supports("checkpoints") || !Api.Supports("native-actions"))
        throw new InvalidOperationException("Missing multiplayer hooks.");

    Multiplayer.Register(mod);
    Simulation.Control(mod,
        () => replica ? SimulationSystem.All : SimulationSystem.None,
        drone => drone.DroneNumber == remoteDrone
            ? SteeringInput.Manual | buttons
            : SteeringInput.Native);
}
```

Only one controller can hold the simulation. Keep its callbacks fast and
read-only. `Simulation.Suspended` is a mask. Choose individual systems such
as `Enemies`, `Navigation`, `Hazards`, `Doors`, `Devices`, `Equipment`,
`Combat`, `Projectiles`, `Environment`, `Boarding` or `Scenarios`. Rendering,
input and menus continue. On the campaign map, only `Equipment` applies.
It also stops local mod item cooldowns and travel wear. You must
still reject unauthorized commands and UI actions. If a callback throws,
the API blocks simulation and reports `Simulation.Faulted`. End the session
and release the controller before restarting it.

Supply direction flags with `Manual`. An empty manual input lets the game
brake. `Blocked` prevents manual control. `Native` leaves input to Duskers
when navigation is running. Only add `Predict` for a locally controlled drone
that should move while replica navigation is suspended. Reconcile its pose
with the host when new data arrives. The native movement loop still handles
collisions, towing and disabled drones.

## Start a shared campaign

1. At the main menu, call `SessionProfile.Open(mod, "MyCoop", Guid.NewGuid())`.
   Store the slot GUID locally for resuming a campaign. Choose the group and
   GUID on the local machine. Never use a path sent by another player.
2. Call `Determinism.Begin(mod, seed)` with the same positive seed on each
   client. Use `Campaign.StartSeeded(seed)` for a new campaign. Check every
   action result. On failure dispose the generation scope and profile.
3. Keep the generation scope for the session. Dispose it when the session
   ends. Closing a profile during play defers the return to solo until the
   main menu. The slot stays on disk. Subscribe to `SessionProfile.Changed`
   to reacquire storage and campaign handles.

`ModdedRun.ProfileDirectory` and the native save path point to the same
active slot. `ModdedRun.RootDirectory` continues to identify the original
modded profile. Old storage handles expire on every switch, including a
return to the same slot. A new session slot records the current game
version so the native generator uses the same ship classes and cargo
limits as a fresh single-player campaign. An existing nonzero game
version is preserved.

Generation covers normal campaigns, starting derelicts, map and layout
rolls, device placement, transporter receivers, salvage, enemy spawns and
native event seeds. In a seeded mission, projectile accuracy, stun durations,
enemy decisions and environmental rolls use a separate checkpointed stream.
The game's Unity version exposes no complete global random state. Camera
effects and arbitrary calls to Unity random functions are outside the checkpoint.
Use the same game build, generation hooks and content
on each peer. The game still uses frame time, physics and local input.
Choose one simulation authority and reconcile against it.

## Transfer a mission

```csharp
var parts = CheckpointParts.Events | CheckpointParts.Random |
    CheckpointParts.Timers | CheckpointParts.Projectiles | CheckpointParts.Mods;
byte[] outgoing = MissionCheckpoint.Capture(parts).ToBytes();

// On the receiving game thread, after matching the scene and dynamic actors
var checkpoint = MissionCheckpoint.FromBytes(incoming);
if (checkpoint.Parts != parts) throw new InvalidDataException("Incomplete mission.");
Action apply = checkpoint.Prepare();
apply();
```

`Capture()` defaults to every section. The versioned envelope is limited to
4 MiB. `FromBytes` validates its format, lengths and flags. `Prepare` checks
the selected payloads, universe, location, layout and live references before
writing state. Invoke the returned action once in the same frame. The
`Restore` convenience method also goes through `GameActions`. Check
`MissionCheckpoint.Restoring` in observers that might echo an update.

For frequent captures in 2.1 or later, call `MissionCheckpoint.CaptureTo(writer, parts)`
with a `BinaryWriter` at the end of a writable `MemoryStream`. It appends the same
bytes as `Capture(parts).ToBytes()`, returns their length and leaves the writer
open. A failed capture rolls back to the original length. Copy the completed
frame before reusing a buffer that another thread or peer still needs.

### Choose a compatible checkpoint

Advertise `MissionCheckpoint.LatestFormatVersion` at runtime. The original
`MissionCheckpoint.FormatVersion` constant stays at 1 because compiled
plugins embed that value. Read `checkpoint.DataVersion` for the actual
frame. By default, 1.2.0 writes format 2 when the selection includes
Environment, Drones or Equipment. Other selections still use format 1.

A 1.1 reader rejects format 2. When sending to an older reader, pass its
highest supported version to `CaptureForPeer`. For example, this sends
the original drone and room state to a 1.1 reader.

```csharp
var parts = CheckpointParts.Environment | CheckpointParts.Drones;
byte[] outgoing = MissionCheckpoint.CaptureForPeer(parts, peerVersion: 1).ToBytes();
```

Format 1 omits the extra fields described below. A 1.2 reader can restore
an older frame and forward it unchanged, but cannot recover omitted state.
Use matching builds and format 2 for a full handover.

For a linked ship and fleet, capture Environment, Drones, Equipment and
Routes together. Format 2 checks the type, room and placement of fixed
devices along with room and door geometry. A peer with the same room
shapes can still have different devices. Rebuild a mismatched scene
before applying any state.

| Section | What the receiver needs |
| --- | --- |
| Clock | The same mission start status. Start an approved mission before restoring its timer, speed and pause state. |
| Environment | Matching fixed devices. Restores flags and label colors, power grids and suppliers, receivers, terminal access and capabilities, defensive guns, fuel levels, device discovery, stuns and vent schedules. Restoring a vent does not create or remove swarms. |
| Drones and Enemies | Match fleet and salvage slots, then recreate or remove dynamic actors including swarms. Let the game initialize their brains. Format 2 also checks the fleet drone ID in each slot. Tutorial drones without IDs use names. |
| Routes | Matching fleet drones and waypoints. Restoration clears queued native commands, local `DroneOrder` sequences and command approaches. Use `Navigation.QueueFor` and `RestoreQueue` for just the remaining API stops and door waits. |
| Equipment | Matching installed upgrades, mod item keys and tow targets. Transfer campaign inventory first. Restores charges, wear, clocks, pending ship transports, power and terminal links, speed boosts, sensor coverage, shields, stealth, tow attachments and active pumps. A pump can continue to the next pile using local game logic. |
| Projectiles | Matching sources, targets and weapon definitions. `Combat.InFlight` includes native and API shots. Reacquire an API shot with `Combat.TrackedShot` after restore. |
| Events and Random | Initialized mission managers and the game's supported Mono random streams. Restore these after creating actors. `Hazards.SupportsCheckpoint` identifies supported native event types. |
| Timers | Schedule the same mod hazards in the same order per ID. `HazardTimer.Sequence` distinguishes repeated names. The API never transmits callbacks. This section also includes door and microphone timers. |
| Mods | The same set of versioned state providers. |

Use `handle.Key` or `MissionEntities.Identify` to send the entity kind and
number within this mission. Drone keys follow numbered slots when the
fleet changes order. Restore the original order before applying drone
health, position, disability and towability. Fixed devices use layout slots. Match transient
enemies, loot, deployed devices, loose ship upgrades and projectiles with `MissionEntities.Bind`
before resolving targets. Use `Resolve` to retrieve a live object. Discard
old keys and queued commands on restart. Unity instance IDs are local.
For paths outside the checkpoint, `Navigation.FindWaypoint` also resolves
the auxiliary door waypoints used by native pathfinding.

Reconcile collected scrap and the presence of loose objects separately.
Restoring a pump needs Equipment for its target and carried fuel, and
Environment for the fuel still in the room. When a drone carries two
gatherers, only the first operates the pump. Equipment also records which
upgrades were off before a drone went down so revival preserves that
choice. Checkpoints exclude arbitrary commands, local callbacks, camera
animations and sound playback.

These checkpoints resume an existing compatible scene. The transport must
verify the sender, session, epoch, packet order and size, regenerate the
scene on a replacement host, and handle rejected checkpoints. Keep a
known-good recovery point. A failure while applying native game setters can
require reloading the scene. Keep player commands, save files and executable
objects out of the payload.

## Declare mod compatibility and state

A gameplay mod can register one provider in its start callback. A plugin
that only changes local presentation can use `MultiplayerRole.Cosmetic`
or `MultiplayerRole.Interface` with no state or configuration.

```csharp
byte difficulty = 2;
byte objectives = 0;
Multiplayer.Register(mod,
    configuration: () => "difficulty=" + difficulty,
    stateVersion: 1,
    capture: () => new byte[] { objectives },
    prepare: bytes =>
    {
        if (bytes.Length != 1 || bytes[0] > 10)
            throw new InvalidDataException("Invalid progress.");
        byte value = bytes[0];
        return () => objectives = value;
    });
```

Compare plugin IDs, versions, content and `ConfigurationHash` before play.
The hash covers the declared configuration and state version. Only include
settings that affect shared behavior. Keep secrets local. Validate every
field in `prepare` without side effects. Return a repeatable assignment.
`Multiplayer.PrepareState` validates all providers first and attempts to
restore their previous values in reverse order if an assignment fails.
State is limited to 64 KiB per provider and 128 KiB total.

Use `Multiplayer.CaptureState` and `PrepareState` on the map. For standard
API items and stories use `CampaignContent.Capture` and `Restore`. Transfer
`CaptureClocks` and `RestoreClocks` separately for frequent updates. These
restores require a session profile. Set `persistInventory` when promoting
a replica to host. Item data, arbitrary files and private storage stay
local. Story choices use local definitions and do not replay rewards.

## Handle input and presentation

- Intercept map and mission transitions with `NativeActions.Navigating`.
  Cancel `Ready` to reject boarding or call `DeferLaunch` on `Launch` to
  hold an approved request while peers acknowledge the loadout. Release
  the barrier before calling `Boarding.Ready` again.
- Cancel `MissionControl.GeneratingBriefing` on replicas that will show
  the host's log. When rebuilding a mission the crew has already read,
  use `MissionControl.CompleteBriefing()` to release the suppressed overlay.
- Use `NativeActions.EditingFleet` to intercept swaps, names, installation
  and modification queues. Drone slots are one-based. A handler can
  replace a modification queue with `HandleQueue`.
- Use `Terminal.Output` for console responses and system banners. Check
  `IsBanner` and `DuringCommand`. Display received output directly and
  suppress local echoes. Never execute received display text as a command.
- Observe `PresentationEvents.Playing`, `PresentationEvents.Exploding` and
  `Combat.ProjectileLaunched`. A replicated visual cue must never apply
  damage again. Cancelling a native explosion also suppresses its gameplay.
- Use `Dialogs.Prompt` with a character limit, a character filter and
  `password: true` for private input. Cancellation returns no input. Never
  log the answer or include it in compatibility settings.

Run the [cooperation scenario](verification.md#installed-game) against a
local game copy before testing the full transport.
