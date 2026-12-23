# Run code when a mission starts or ends

## Log the start and end of a mission

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
Start a mission, then extract. Search `BepInEx/LogOutput.log` for
`Boarded with` and `Finished`. You'll see one pair per attempt.

```csharp
Api.MissionStarted.Subscribe(mod, mission =>
    Logger.LogInfo("Boarded with " + mission.Drones.Count + " drones"));
MissionControl.Completed.Subscribe(mod, result =>
    Logger.LogInfo("Finished " + result.Outcome + ", scrap " + result.ScrapCollected));
```

If you see more lines on each new mission, check where you subscribed.
Register the handlers once per plugin. They stay registered across missions.

## When to use game objects

| When | What you can do |
| --- | --- |
| `Awake` | Call `Mods.Register(this, start: Setup)` once. BepInEx may still be loading other plugins. |
| `Setup(ModContext mod)` | Register commands, events and content after profile checks on Unity's main thread. The API also calls it if your plugin loads late. |
| `Campaign.MapReady` | Read fleet and cargo. This fires again when the player returns to the map. Use `Campaign.Started` for a new fleet only. |
| `Api.MissionLoaded` | Set starting conditions for a new boarding attempt. Live rooms and drones are available. |
| `Api.MissionStarted` | Start mission timers or create overlays. Wait until here for actions that require play to have started. |
| `Api.MissionUnloaded` | Clear your lists and release mission resources. Keep snapshots if you need a history. |
| `OnDestroy` | Call `mod?.Dispose()`. This removes the plugin's registrations. |

Use `Setup` for startup work. `Api.Ready` fires once after the initial plugins
start. A plugin loaded later would miss that event.

A **snapshot** is a copy you can keep. Read `Mission.Current` on the game
thread. It returns null between missions. A **handle** lets you change a
live object. After a delay, check `IsCurrent` or look it up again with
`World.Resolve(snapshot)`. A restart creates a new mission ID.

For example, in [Run](starters.md#how-to-use-the-examples) you can check the
selected drone and show the reason if the game refuses to stop it.

```csharp
var drone = World.SelectedDrone;
if (drone == null) { command.Alert("Select a drone first."); return; }
var result = drone.CancelMovement();
if (result.Succeeded) command.Reply(drone.Name + " stopped");
else command.Alert(result.Reason);
```

A successful request may start a longer action. For example, wait for
[DroneArrived](drone-control.md#events) before reporting that a route finished.

## Clean up after your plugin

`Subscribe(mod, …)` and `mod.Command(…)` return handles you can dispose early.
Use `mod.Own(resource)` for other disposable objects or `mod.OnDispose(cleanup)`
for a callback. When the mod stops, the API calls its stop callback and
releases resources in reverse order. A failed start also releases registrations.
The API checks for destroyed plugins and cleans up remaining contexts at shutdown.

## Get back to the game thread

If you read a file in the background, call `mod.Post(() => …)` to apply the
result on Unity's main thread. Look up game objects inside that callback.
Dispose the returned handle to cancel pending work. Each frame runs up to
128 queued tasks. Work posted during dispatch waits until the next frame.
Disposed owners receive no further callbacks.

## Intercept actions

To find out why a mod action was blocked, listen to `GameActions.After`.
This example in `Setup` creates a test action and deliberately cancels it.
Look for `Wait for repairs.` in the log. The action body never runs.

```csharp
string actionName = mod.ContentIdFor("depart");
GameActions.Before.Subscribe(mod, action =>
{
    if (action.Name == actionName) action.Cancel("Wait for repairs.");
}, priority: 10);
GameActions.After.Subscribe(mod, action =>
{
    if (action.Name == actionName) Logger.LogInfo(action.Result.Reason);
});
GameActions.Run(actionName, null, () => ActionResult.Success);
```

Higher priorities run first. Ties follow registration order. The first
cancellation reason wins. Later handlers still see the event. Calling the
same action recursively or from a worker thread returns `Unavailable`.
This only covers calls routed through `GameActions`. For native actions
use the relevant game event.

## Diagnose a mod

Start with **F3 → D** and `BepInEx/LogOutput.log`. To narrow the search,
inspect the following values in a debugger or write them to the log.

| Question | Where to look |
| --- | --- |
| Is the required hook installed? | [Check the build](compatibility.md) and `Api.Supports("terminal")`. |
| Which plugin failed? | `mod.LastError`, `mod.Errors` or the last 64 failures in `Api.Errors`. |
| Was my handler called? | Enable `Api.TraceEvents` and read the last 128 deliveries in `Api.RecentEvents`. |
| Is it slow? | Enable `Api.MeasureHandlers` and compare `mod.HandlerMilliseconds` over time. Both diagnostic switches default to off. |
| Do two Harmony patches overlap? | `ModDiagnostics.PatchOwners(method)` and `SharedTargets()` show which patches to inspect. A shared target can work correctly. |
| Which plugins loaded? | `ModDiagnostics.Plugins()` lists BepInEx components, order, dependencies and conflicts. `ModDiagnostics.Report()` combines these with patch and handler details. |
| Why is a plugin marked independent? | `ModInfo.UsesApi` is false when the API finds neither a registration nor an assembly reference to DuskersAPI. |

## Work with another plugin

Both plugins need the same interface assembly. For example, a provider
can call `Services.Provide<IFleet>(mod, "fleet", service)`. If its ID is
`example.fleet`, the consumer calls `Services.Find<IFleet>("example.fleet:fleet")`.
Handle null when the provider is missing or incompatible. `mod.Patch(typeof(MyPatch))`
applies a Harmony patch class and removes its patches on disposal.

[Lifecycle and action reference](reference/plugins.md) · [Guide index](README.md)
