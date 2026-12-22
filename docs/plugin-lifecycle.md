# Plugin lifecycle

Register once in `Awake`. The start callback runs after profile checks
on Unity’s main thread. A plugin registering after startup gets the callback
immediately. A failed start releases the plugin's registrations.

```csharp
using BepInEx;
using DuskersAPI;

[BepInPlugin("example.fleet", "Fleet notes", "1.0.0")]
[BepInDependency(DuskersAPI.Plugin.PluginId)]
public sealed class FleetNotes : BaseUnityPlugin
{
    private ModContext mod;

    private void Awake()
    {
        mod = Mods.Register(this, "Example author", "Reports fleet size.", start: StartNotes);
    }

    private void StartNotes(ModContext owner)
    {
        Api.MissionStarted.Subscribe(owner, m => Logger.LogInfo(m.Drones.Count));
        Api.CampaignChanged.Subscribe(owner, e => Logger.LogInfo(e.After ?? "No campaign"));
    }

    private void OnDestroy() => mod?.Dispose();
}
```

| Need | Call |
| --- | --- |
| Minimum API and exact game version | `Api.IsCompatible(new System.Version(0, 2), "1.205")` |
| Detect installed features | `Api.Features`, `Api.Supports("terminal")` |
| Observe startup or shutdown | `Api.Ready.Subscribe(mod, ...)`, `Api.ShuttingDown.Subscribe(mod, ...)` |
| Observe scene or campaign changes | `Api.SceneChanged`, `Api.CampaignChanged` with `Before` and `After` |
| Observe missions | `Api.MissionLoaded`, `Api.MissionStarted`, `Api.MissionUnloaded` |
| Register a command | `mod.Command(name, description, example, handler)` |
| Manage other registrations | `mod.Own(disposable)` or `mod.OnDispose(cleanup)` |
| Share an interface | `Services.Provide<IFleet>(mod, "fleet", service)` |
| Find that service | `Services.Find<IFleet>("example.fleet:fleet")`, null when unavailable |
| Apply one Harmony patch class | `mod.Patch(typeof(MyPatch))` |
| Inspect Harmony owners | `ModDiagnostics.PatchOwners(method)`, `ModDiagnostics.SharedTargets()` |

Dispose handles to unregister early. Context disposal runs the stop callback
and releases owned resources in reverse order. DuskersAPI also checks for
destroyed plugin components and releases all remaining contexts at shutdown.
Use the start callback for setup that must work even when `Api.Ready` has
already fired.

## Dispatch work

`var pending = mod.Post(() => ...);` queues a main-thread callback from
any thread. Call `pending.Dispose()` to cancel before execution. Up to
128 queued tasks run per frame. Work posted during dispatch waits until
the next frame. Disposed owners cannot receive work.

## Intercept actions

```csharp
GameActions.Before.Subscribe(mod, action =>
{
    if (action.Name == "example.fleet:depart") action.Cancel("Wait for repairs.");
}, priority: 10);

ActionResult result = GameActions.Run("example.fleet:depart", null, () =>
{
    // Validate and perform the action here.
    return ActionResult.Success;
});
if (!result.Succeeded) Logger.LogWarning(result.Reason);
```

Higher priorities run first. Ties follow registration order. The first
cancellation reason wins. Later subscribers still receive the event.
`GameActions.After` sees the result even on cancellation. Recursive calls
to the same action and off-thread calls return `Unavailable`. This covers
actions routed through `GameActions`. Native game calls need the relevant
game hook.

## Diagnose a mod

`ModDiagnostics.Plugins()` reports component load order, metadata,
dependencies and detected conflicts. `UsesApi` detects registered contexts
and assemblies referencing DuskersAPI. Independent BepInEx plugins still
appear in the saved manifest. This cannot detect arbitrary code loaded
outside BepInEx. Shared Harmony targets merit inspection and may be compatible.

Enable `Api.TraceEvents` for the last 128 deliveries or `Api.MeasureHandlers`
for cumulative callback time in `mod.HandlerMilliseconds`. Both default to
off. `Api.Errors` retains the last 64 API failures. `ModDiagnostics.Report()`
combines plugin, patch, dependency, handler and trace information.
