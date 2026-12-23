# Compatibility guide

## Choose the right build

| Plugin uses | Required API |
| --- | --- |
| `Mission.Current`, snapshot lookups and original mission events | 0.2.1 or the development build |
| Commands, automatic save isolation, shared services and live gameplay | Development build |
| Named plugin selections at startup | Development build plus `DuskersAPI.Profiles.dll` in BepInEx patchers |

The development DLL still identifies itself as **0.2.1**. A version check
alone cannot distinguish the two. Build against the same development
revision you intend to install. For a plugin using the extended API, require
the development build in your installation instructions. Only keep one
copy of `DuskersAPI.dll` in BepInEx.

The local integration tests use Duskers 1.205, Unity 5.3.4f1 and BepInEx
5.4.23.6 on Windows. Build plugins for the game's .NET 3.5 Mono runtime.
Reference the assemblies from that installation with copy-local disabled.
[Starter projects](starters.md) include the build settings. Ship your own
plugin and its assets separately from the game and API.

## Update an existing plugin

- Keep `[BepInDependency(DuskersAPI.Plugin.PluginId)]`. Use
  `Mods.Register(this, start: StartMod)` in `Awake` and dispose the context
  in `OnDestroy`. Read game state in the start callback or later. If your
  plugin already uses the original snapshot events, they remain available.
- Loading the development API automatically isolates saves. You can remove
  `ModdedRun.Enable()` calls. Existing calls check activation. A missing mod
  or changed version triggers a backup and warning before play continues.
  Keep plugin IDs stable across updates. [Profile and restore rules](modded-runs.md)
  and [storage migrations](storage.md) explain recovery.
- Register commands once. Native commands and player aliases win conflicts.
  `Terminal.Register` still returns a disposable registration.
  `mod.Command` ties it to your context. See [terminal commands](terminal-commands.md).
- Keep snapshots for historical data. Resolve them with `World.Resolve` for
  current handles. Check `IsCurrent` before reading a handle after a callback
  or scene change. Reacquire fleet drones with `World.FindDroneById` using
  their persistent ID. `Mission.Id` changes on restart.
- Check the return value of every action. A handler can cancel it, a
  transition can expire a handle and the game can reject an invalid target.
  Use `mod.Post` for work arriving from a background thread.

## Handle a missing feature

Read `Api.Features` after startup. A feature indicates installed hooks.
The mission, target and menu still have to be ready. For example, defer a
camera extension when the view hooks could not be installed.

```csharp
private void StartMod(ModContext owner)
{
    if (!Api.Supports("views"))
    {
        Logger.LogWarning("Camera controls unavailable for Duskers " + Api.GameVersion);
        return;
    }
    Views.Changed.Subscribe(owner, change => Logger.LogInfo(change.After));
}
```

The example itself requires the development DLL. A plugin intended to load
on the original 0.2.1 release must keep new types out of its startup path.
Check `typeof(DuskersAPI.Plugin).Assembly.GetType("DuskersAPI.Mods")`
before loading a separate extension that references those types.

| Need | Check |
| --- | --- |
| Installed build and game | `Api.Version`, `Api.GameVersion`, `Api.IsCompatible(minimum, gameVersion)` |
| Terminal and input | `Api.Supports("terminal")` for registration, `"console"` for interception, `"menus"` for menu hooks |
| Live objects and travel | `"drones"`, `"navigation"`, `"rooms"`, `"doors"`, `"travel"`, `"maps"` |
| Gameplay | `"mission-control"`, `"equipment"`, `"enemies"`, `"weapons"`, `"hazards"`, `"ship-systems"` |
| Active load profile | `ModProfiles.Available`, `ModProfiles.Current`, `ModProfiles.Warning` |
| Startup failure | F3 then D, `ModDiagnostics.Report()`, `Api.Errors`, `BepInEx/LogOutput.log` |

## Verify an API change

The [API reference](api-reference.md) covers public declarations in the
development source. Run from the repository root with the game installed.

```sh
dotnet build -c Release
dotnet run --project tools/ApiChecks -c Release -- --assembly bin/Release/net35/DuskersAPI.dll
```

The checker reads metadata without executing the DLL. It compares exported
types, method signatures, property and event accessors, constants, parameter
names and defaults against historical builds from `2aab2ab` (0.2.1) and
`c388eb3`. It permits additional members. The portable CI check runs the
same baselines against shared source compiled with stand-ins. Neither check
proves that a given mod still behaves the same in a mission.

When adding a public type, place it under a topic in
`tools/ApiChecks/topics.txt`. Run
`dotnet run --project tools/ApiChecks -c Release -- --write` to regenerate
the reference pages. Review the documentation changes and rerun the
assembly check. Preserve the historical contracts in `tests/contracts`.
