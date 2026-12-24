# Build a multiplayer integration

Use DuskersAPI 1.1.0 or later. The multiplayer plugin owns the connection,
lobby, player permissions, packet order and choice of the next host. The API
handles local game state. Do all game work on the main thread and use
`mod.Post` when a message arrives on a network thread.

## Register a controller

Declare `[BepInDependency(DuskersAPI.Plugin.PluginId, "1.1.0")]` and start with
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
return to the same slot.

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

| Section | What the receiver needs |
| --- | --- |
| Clock | The same mission start status. Start an approved mission before restoring its timer, speed and pause state. |
| Environment | The same room and door layout. |
| Drones and Enemies | The matching roster. Recreate or remove dynamic actors first, including swarms. Let the game initialize their brains. Restore health, positions and supported AI decisions after that. |
| Routes | Matching fleet drones and waypoints. Restoration clears queued native commands and stops an in-progress command approach. Use `Navigation.QueueFor` and `RestoreQueue` for just the remaining API stops and door waits. |
| Equipment | Matching installed upgrades and mod item keys. Transfer campaign inventory before applying charges, wear and clocks. |
| Projectiles | Matching sources, targets and weapon definitions. `Combat.InFlight` includes native and API shots. Reacquire an API shot with `Combat.TrackedShot` after restore. |
| Events and Random | Initialized mission managers and the game's supported Mono random streams. Restore these after creating actors. `Hazards.SupportsCheckpoint` identifies supported native event types. |
| Timers | Schedule the same mod hazards in the same order per ID. `HazardTimer.Sequence` distinguishes repeated names. The API never transmits callbacks. This section also includes door and microphone timers. |
| Mods | The same set of versioned state providers. |

Use `handle.Key` or `MissionEntities.Identify` to send the entity kind and
number within this mission. Fixed devices use layout slots. Match transient
enemies, loot, deployed devices and projectiles with `MissionEntities.Bind`
before resolving targets. Use `Resolve` to retrieve a live object. Discard
old keys and queued commands on restart. Unity instance IDs are local.
For paths outside the checkpoint, `Navigation.FindWaypoint` also resolves
the auxiliary door waypoints used by native pathfinding.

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
