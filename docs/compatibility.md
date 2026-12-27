# Fix a plugin that won't load

If **F3** opens but your plugin is missing, press **D** and search
`BepInEx/LogOutput.log` for the plugin ID. If F3 itself is missing, check
the [loader configuration](../INSTALL.md#1-set-up-the-loader) first.

| Symptom | Try this |
| --- | --- |
| A plugin reports a missing dependency, method or type | Check its minimum API version. Close Duskers, install a compatible [API and patcher](../INSTALL.md#2-install-the-api) and remove duplicate copies of `DuskersAPI.dll` under `BepInEx/plugins`. |
| Plugin is installed but absent from F3 | Check **F3 → L**. Enable it in the active list and restart. Check its required plugins and versions. |
| F3 reports a missing profile patcher | Put `DuskersAPI.Profiles.dll` in `BepInEx/patchers/DuskersAPI`. The main DLL stays in `BepInEx/plugins/DuskersAPI`. |
| The plugin appears but its command doesn't | Start a mission and [check the command name and availability](terminal-commands.md#my-command-is-missing). |

## An upgrade still shows the old version

Check the `Loading [DuskersAPI ...]` line in `BepInEx/LogOutput.log`
before opening a campaign. The 1.2.0 and 1.2.1 ZIPs gave the DLLs the
same timestamp. BepInEx could reuse the old plugin version and
reject mods that require the new version.

1. Close Duskers and replace both DLLs with the pair from the latest
   [API ZIP](../INSTALL.md#2-install-the-api). Keep one copy of each.
2. Restart and check the log. If the old version still appears, close
   the game, move `BepInEx/cache/chainloader_typeloader.dat` outside the
   game folder and start again. BepInEx rebuilds that file.
3. Leave both save folders intact.

## Choose the right build

The [multiplayer hooks](multiplayer.md) require DuskersAPI 1.1.0. Use
1.2.0 for format 2 checkpoints, drone order queues or native investigation
progress. Check the [2.0.0 changes](#upgrade-to-200) before upgrading older mods.
Install the plugin and patcher together. Open **F3** to confirm the version. Early
development builds shared the number 0.2.1 even when they exposed different
features. None satisfies a 1.0.0 dependency.

The local integration tests use Duskers 1.205, Unity 5.3.4f1 and BepInEx
5.4.23.6 on Windows. Build plugins for the game's .NET 3.5 Mono runtime.
Reference the assemblies from that installation with copy-local disabled.
[Starter projects](starters.md) include the build settings. Ship your own
plugin and its assets separately from the game and API.

## Upgrade to 2.0.0

DuskersAPI 2.0.0 removes `ModdedRun.Backup()`, `ScheduleRestore()`,
`Backups`, `BackupDirectory`, `PendingRestore`, `RestoredFrom` and
`ResetRequest.Backup`. Remove those references and rebuild affected mods.
Use `ModdedRun.CompatibilityWarning` to report changed plugins. A campaign
reset now proceeds without creating a recovery copy.

## The 1.x compatibility policy

The documented [public API](api-reference.md) in 1.0.0 is the baseline for
1.x. Mods built against that API should keep working without a rebuild on
later 1.x releases on the supported Windows x86 setup.

Updates that only change Markdown (`.md`) files keep the current version.
For other updates, choose the bump based on the largest change outside
Markdown files.

| Release | When to use it | Example |
| --- | --- | --- |
| Patch | Bug fixes, corrections to existing features and other small changes | 1.1.0 → 1.1.1 |
| Minor | New features such as new hooks, types or overloads | 1.1.1 → 1.2.0 |
| Major | Reserved for big features | 1.2.3 → 2.0.0 |

Patch and minor releases preserve the documented API. Breaking changes
such as removing a member, renaming a parameter or changing an event's
meaning must wait for a major release.

This covers DuskersAPI's public contracts. Game internals reached through
`Native`, reflection or Harmony patches can change independently. Use
[mod storage](storage.md) for your own data. The on-disk layout of the
API's internal files can change. Other game builds and platforms need
[separate verification](verification.md#installed-game).

Declare the oldest API version your plugin needs. BepInEx checks that
minimum before loading your code. `Api.IsCompatible` also checks a minimum
and an optional exact game version. Neither sets an upper bound. If your
mod needs a specific major version, check `Api.Version.Major` at startup.

## Update an existing plugin

- Declare `[BepInDependency(DuskersAPI.Plugin.PluginId, "1.0.0")]`. Use
  `Mods.Register(this, start: Setup)` in `Awake` and dispose the context
  in `OnDestroy`. Read game state in the start callback or later. If your
  plugin already uses the original snapshot events, they remain available.
- Loading DuskersAPI automatically isolates saves. You can remove
  `ModdedRun.Enable()` calls. Existing calls check activation. A missing mod
  or changed version triggers a warning before play continues.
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

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
Switch cameras in a mission. Check the log for the new view or a warning
that the camera hooks are unavailable.

```csharp
if (Api.Supports("views"))
{
    Views.Changed.Subscribe(mod, change => Logger.LogInfo("View: " + change.After));
}
else Logger.LogWarning("Camera controls unavailable for Duskers " + Api.GameVersion);
```

`Api.Features` lists installed hooks. The mission, target and menu still
have to be ready. Use `Api.Supports` to skip an optional feature when its
game hook failed to load.

| Need | Check |
| --- | --- |
| Installed build and game | `Api.Version`, `Api.GameVersion`, `Api.IsCompatible(minimum, gameVersion)` |
| Terminal and input | `Api.Supports("terminal")` for registration, `"console"` for interception, `"menus"` for menu hooks |
| Live objects and travel | `"drones"`, `"navigation"`, `"rooms"`, `"doors"`, `"travel"`, `"maps"` |
| Gameplay | `"mission-control"`, `"equipment"`, `"enemies"`, `"weapons"`, `"hazards"`, `"ship-systems"` |
| Active load profile | `ModProfiles.Available`, `ModProfiles.Current`, `ModProfiles.Warning` |
| Startup failure | F3 then D, `ModDiagnostics.Report()`, `Api.Errors`, `BepInEx/LogOutput.log` |

## Verify an API change

Run from the repository root with Duskers and BepInEx installed.

```sh
dotnet build -c Release
dotnet run --project tools/ApiChecks -c Release -- --assembly bin/Release/net35/DuskersAPI.dll
```

The checker excludes only the seven retired members listed in
`tests/contracts/2.0.0.removals.txt`. It compares the DLL with the remaining
2,029 entries from 1.0.0,
237 additions from 1.1.0 and 98 from 1.2.0. It checks signatures, accessors,
constants, parameter names and defaults. It also checks the older contracts
from `2aab2ab` and `c388eb3`. Additional members are allowed.

Windows, Linux and macOS CI check the remaining 1,985 public declarations from 1.0.0,
231 additions from 1.1.0 and 97 from 1.2.0. This includes game-specific
code that the portable tests cannot compile. Look for `public entries ... are compatible`
and a verified type count. Then [test the behavior in a mission](verification.md#installed-game).

When adding a public type, place it under a topic in
`tools/ApiChecks/topics.txt`. Run
`dotnet run --project tools/ApiChecks -c Release -- --write` to regenerate
the reference pages. Review the documentation changes and rerun the
assembly check. Regenerating the reference leaves the release baselines
in `tests/contracts` intact. Keep those files unchanged.

[Guide index](README.md) · [Plugin setup and diagnostics](plugin-lifecycle.md)
