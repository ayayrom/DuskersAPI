# Plugin lifecycle and actions

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Run code when a mission starts or ends](../plugin-lifecycle.md)

[`Api`](#api) · [`Plugin`](#plugin) · [`Mods`](#mods) · [`ModContext`](#modcontext) · [`GameThread`](#gamethread) · [`GameEvent`](#gameevent) · [`Change`](#change) · [`GameActions`](#gameactions) · [`ActionResult`](#actionresult) · [`ActionStatus`](#actionstatus) · [`ActionRequest`](#actionrequest) · [`Cancellable`](#cancellable) · [`Services`](#services)

## Api

```csharp
public static class Api
{
    public static GameEvent<Change<string>> CampaignChanged { get; }
    public static string[] Errors { get; }
    public static string[] Features { get; }
    public static string GameVersion { get; }
    public static bool IsReady { get; }
    public static bool MeasureHandlers { get; set; }
    public static GameEvent<MissionSnapshot> MissionLoaded { get; }
    public static GameEvent<MissionSnapshot> MissionStarted { get; }
    public static GameEvent<MissionSnapshot> MissionUnloaded { get; }
    public static GameEvent<Version> Ready { get; }
    public static string[] RecentEvents { get; }
    public static GameEvent<Change<string>> SceneChanged { get; }
    public static GameEvent<Version> ShuttingDown { get; }
    public static bool TraceEvents { get; set; }
    public static Version Version { get; }

    public static bool IsCompatible(Version minimum, string gameVersion = null);
    public static bool Supports(string feature);
}
```

[Api.cs](../../src/Core/Api.cs)

## Plugin

```csharp
public sealed class Plugin : BaseUnityPlugin
{
    // Created by BepInEx.
    public Plugin();

    public const string PluginId = "ayayrom.duskers.api";
}
```

[Plugin.cs](../../src/Core/Plugin.cs) · [MapCanvas.cs](../../src/UI/MapCanvas.cs)

## Mods

```csharp
public static class Mods
{
    public static ModContext[] Registered { get; }

    public static ModContext Find(string id);
    public static ModContext Register(BaseUnityPlugin plugin, string author = null,
        string description = null, Action<ModContext> start = null, Action<ModContext> stop = null);
}
```

[ModContext.cs](../../src/Core/ModContext.cs)

## ModContext

Resources owned by one plugin. Register from Awake or Start.

```csharp
public sealed class ModContext : IDisposable
{
    public string Author { get; }
    public long Calls { get; }
    public string Description { get; }
    public int Errors { get; }
    public double HandlerMilliseconds { get; }
    public string Id { get; }
    public bool IsDisposed { get; }
    public bool IsStarted { get; }
    public string LastError { get; }
    public string[] RegisteredContent { get; }
    public int RegistrationCount { get; }
    public string[] Subscriptions { get; }

    public IDisposable Command(string name, string description, string example,
        Action<CommandContext> handler, Func<MissionSnapshot, bool> availableWhen = null);
    public string ContentIdFor(string name);
    public void Dispose();
    public IDisposable OnDispose(Action release);
    // Dispose the resource in reverse registration order on shutdown.
    public T Own<T>(T resource) where T : IDisposable;
    // Apply one Harmony patch class. Disposal only removes patches created by this call.
    public IDisposable Patch(Type patchClass);
    // Thread-safe. The returned handle cancels a task that has yet to start.
    public IDisposable Post(Action action);
    // Derive a repeatable independent seed for one named stream.
    public int Seed(string stream, int worldSeed);
    public ModStorage Storage(SaveScope scope);
}
```

[ContentRegistry.cs](../../src/Content/ContentRegistry.cs) · [ModContext.cs](../../src/Core/ModContext.cs) · [ModDiagnostics.cs](../../src/Runtime/ModDiagnostics.cs)

## GameThread

```csharp
public static class GameThread
{
    public static bool IsCurrent { get; }

    public static void Require();
}
```

[GameThread.cs](../../src/Core/GameThread.cs)

## GameEvent

Higher priority runs first. Equal priorities preserve registration order.

```csharp
public sealed class GameEvent<T>
{
    public int Count { get; }
    public string Name { get; }

    public IDisposable Subscribe(ModContext owner, Action<T> handler, int priority = 0);
}
```

[GameEvent.cs](../../src/Core/GameEvent.cs)

## Change

```csharp
public sealed class Change<T>
{
    public T After { get; }
    public T Before { get; }
}
```

[GameEvent.cs](../../src/Core/GameEvent.cs)

## GameActions

```csharp
public static class GameActions
{
    public static GameEvent<ActionRequest> After { get; }
    public static GameEvent<ActionRequest> Before { get; }

    // Run synchronously after readiness. Validate the target inside the callback, after
    // interception.
    public static ActionResult Run(string name, object target, Func<ActionResult> action);
}
```

[GameActions.cs](../../src/Core/GameActions.cs)

## ActionResult

```csharp
public sealed class ActionResult
{
    public static readonly ActionResult Success;

    public string Reason { get; }
    public ActionStatus Status { get; }
    public bool Succeeded { get; }

    public static ActionResult Reject(string reason, ActionStatus status = ActionStatus.Invalid);
    public override string ToString();
}
```

[GameActions.cs](../../src/Core/GameActions.cs)

## ActionStatus

```csharp
public enum ActionStatus
{
    Success = 0,
    Invalid = 1,
    Unavailable = 2,
    Stale = 3,
    Cancelled = 4,
    Failed = 5,
}
```

[GameActions.cs](../../src/Core/GameActions.cs)

## ActionRequest

```csharp
public sealed class ActionRequest : Cancellable
{
    public string Name { get; }
    public ActionResult Result { get; }
    public object Target { get; }
}
```

[GameActions.cs](../../src/Core/GameActions.cs)

## Cancellable

```csharp
public class Cancellable
{
    public Cancellable();

    public bool IsCancelled { get; }
    public string Reason { get; }

    // First cancellation wins. Later handlers can inspect the reason.
    public void Cancel(string reason);
}
```

[GameActions.cs](../../src/Core/GameActions.cs)

## Services

Share typed services. Consumers reference a common interface assembly.

```csharp
public static class Services
{
    public static int Count { get; }

    // Look up plugin.id:name. Returns null for missing or incompatible services.
    public static T Find<T>(string id) where T : class;
    public static IDisposable Provide<T>(ModContext owner, string name, T service) where T : class;
}
```

[Services.cs](../../src/Core/Services.cs)
