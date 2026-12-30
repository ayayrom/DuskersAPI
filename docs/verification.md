# Test DuskersAPI

Run these commands from the directory containing `DuskersAPI.csproj`
with the .NET 10 SDK. Pick the smallest check that covers your change.

| I changed… | Run |
| --- | --- |
| Commands, events, saves or other API behavior | `dotnet run --project tests/MissionTests.csproj -c Release`. Look for `Mission checks passed.` |
| A plugin's save data or upgrade behavior | [Portable campaign](#portable-campaign). This simulates removing, restoring and upgrading a plugin. |
| A public method or type | [API compatibility check](compatibility.md#verify-an-api-change). It also checks the generated reference. |
| A starter project or game hook | [Launch an isolated copy of Duskers](#installed-game). Choose a scenario below. |
| The loader or package contents | [Build and verify the ZIPs](packaging.md#check-the-installation). |
| Code that runs every frame | [Memory checks](#memory-checks). |

## Portable campaign

```sh
dotnet run --project tests/MissionTests.csproj -c Release -- --gameplay
```

Look for `Portable campaign passed across five launches`. If a phase fails,
use the table below to see what changed on that launch.

[Mission tests](../.github/workflows/mission-tests.yml) runs this on
Windows, Ubuntu and macOS. Five separate processes share a temporary profile. In
each process the API loads, a drone crosses a passage on the saved ship,
the [Locator example](../examples/Locator/Locator.cs) reports its position,
and an upgrade tries to draw power. The test checks mission cleanup and the
original save after each run.

| Launch | Expected result |
| --- | --- |
| New campaign | Craft and install a scanner. Use one of three charges. |
| Provider removed | Warn and continue with the scanner inert. Keep new progress. |
| Provider restored | Recover the original equipment and spend a second charge. |
| Provider updated | Warn about the change. Spend the last charge. |
| Same versions again | Keep the empty scanner. Skip the warning. |

The test exercises production API code with stand-ins for Unity, BepInEx
and game objects. It checks all four launcher configurations. On Linux
and macOS it also starts a local shell fixture from a directory with spaces.

## Installed game

Use a local Duskers 1.205 installation with BepInEx 5.4.23.6. Set
`DUSKERS_GAME_DIR` to the game directory if discovery picks the wrong copy.
The [isolated runner](../tests/Integration/Runner/Program.cs) builds the API,
copies the game and points that copy at a temporary save folder. It checks
an original test save after every launch. Keep game files and logs local.

### Try one mission

For a first check, build and play the three starter mods in a disposable
copy. This uses the example projects in the repository. It leaves the
plugins in your regular game folder alone.

```sh
dotnet run --project tests/Integration/Runner -c Release -- --examples
```

On Windows, look for `whereis returned two native console replies`,
`Shift+F7 cancelled the pilot route`, `example cleanup passed` and
`1/1 Windows scenarios passed.`

### Choose a different test

Replace `--examples` with `--list` to see valid combinations. Use `--suite`
for all 33 scenarios or choose one. For example, the last command below
tests a campaign with a generated ship and a supplier reinstall.

```sh
dotnet run --project tests/Integration/Runner -c Release -- --list
dotnet run --project tests/Integration/Runner -c Release -- --suite
dotnet run --project tests/Integration/Runner -c Release -- --campaign-only --generated --restore-campaign
```

**If a test fails**, find the directory printed after `Isolated game in`
under `obj/validation`. Read `game/probe.log` for the last action,
`game/BepInEx/LogOutput.log` for plugin errors and `game/unity.log` for game
errors. A suite finishes the remaining scenarios before returning a nonzero
exit code. Use `--keep` to preserve a successful run too. Camera and asset
tests enable graphics automatically.

| Run one scenario | What to check |
| --- | --- |
| No arguments | Tutorial, commands, movement, doors, mission restart, profile reload and plugin removal. Use `--tutorial-only` for just the first launch. |
| `--api-only` or `--blocked` | Check preference imports across restarts, campaign isolation and blocked-folder handling. Repeat with `--no-patcher`. |
| `--profiles` | Load selections, dependency rules and recovery from a damaged selection |
| `--release-packages` | Verify the [platform release ZIPs](packaging.md#build-all-platforms) in a clean game copy |
| `--packages` | Verify the [local Thunderstore packages](packaging.md#install-the-zips) in a clean Windows game copy |
| `--campaign-only --restore-campaign` | Board, extract, remove the supplier DLL, continue, reinstall it and reactivate equipment |

For the following checks, add **one** option after `--campaign-only`.

| Options | What to check |
| --- | --- |
| `--generated`, `--board` | Procedural or authored layouts, vent timers, discovery, scanner outages, salvage, swarm cleanup, combat and redocking |
| `--travel`, `--trade`, `--progression`, `--maps` | Travel vetoes and costs, linked gates, merchant transactions, seeded resets and saved systems |
| `--workshop` | Crafting, repairs, refills, recycling, stale prices, cancellations and saved modifications after a restart |
| `--boarding`, `--takeover` | Deployment checks, warnings and commandeering |
| `--story`, `--records` | Native investigation progress, custom objectives, logs, challenges and scores after reloading |
| `--screens`, `--views`, `--assets` | Panels, cameras, signal loss, graphics, audio and cleanup |
| `--drops`, `--abilities` | Sensor and trap teleportation, slot swaps, native upgrade events, revival and active ability restoration |
| `--orders` | Console navigation after `gather` and `gather all`, scrap discovered while pumping, interrupted and completed order queues, pumping with two gatherers and restoring a tow |
| `--systems` | Choose one of `--cannon`, `--soder`, `--overload`, `--collector`, `--decontaminate` or `--power`. The last three cover disabled drone rescue, delayed group transport and shared power grids. |
| `--cooperation` | [Session slots, steering, action vetoes, prompts, simulation suspension and mission recovery](multiplayer.md). A second game loads the same seeded mission in a separate profile and applies the first game's format 1 and format 2 checkpoints. |
| `--allocations` | [Memory checks](#memory-checks) |

### Host setup

- **Windows** uses the Windows game, BepInEx core and `winhttp.dll`. The
  runner writes a fresh loader configuration inside each disposable copy.
- **Native Linux** requires the executable matching `libdoorstop.so` and
  [BepInEx's launch script](https://github.com/BepInEx/BepInEx/blob/v5.4.23.6/doorstop/run_bepinex.sh).
  The runner checks for `Duskers_linux.x86_64` or `Duskers_linux.x86` and
  accepts `Duskers.x86_64` and `Duskers.x86` as well. Use an
  executable filesystem and a graphical session for the full suite.
- **macOS** needs `Duskers_mac.app`, `libdoorstop.dylib` and `run_bepinex.sh`
  in the same directory. The runner copies the app and uses the managed
  assemblies in the bundle. See the [macOS guide](install-macos.md).
- **Proton on Linux** uses a Windows game and Windows BepInEx. Set
  `DUSKERS_PROTON` to the local `proton` executable and add `--proton`.
  Set `STEAM_COMPAT_CLIENT_INSTALL_PATH` if Steam is outside the detected
  locations. Each fixture uses its own compatibility directory and the
  [BepInEx winhttp override](https://docs.bepinex.dev/articles/advanced/proton_wine.html).

Hosted CI has no copy of Duskers. Live verification so far covers Windows.
Native Linux, macOS, Proton and Steam Deck still need runs on those systems.

## Memory checks

```sh
dotnet run --project tests/MissionTests.csproj -c Release
dotnet run --project tests/MissionTests.csproj -c Release -- --benchmark
dotnet run --project tests/Integration/Runner -c Release -- --campaign-only --allocations
```

The first command checks cache invalidation and limits a steady snapshot refresh
to 96 managed bytes on average over 10,000 calls. The second simulates 600,000
frames at 60 Hz with four drones and 32 rooms. One drone moves each second.
The active loop reads the snapshot every frame and listens for room changes.
On Windows x64, an active run allocated 5,334,720 bytes over 600,000
frames with no collections. The previous build allocated 5,574,720
bytes. Disabled and idle sampling stayed at zero.
See the [coverage audit](game-coverage-audit.md) for live room and door
query timings. These are .NET thread allocation counts
using stand-in game objects. The [released build measurements](../tests/Validation.md)
cover an older implementation.

The last command runs [a disposable campaign](../tests/Integration/README.md)
and measures inside one Unity update. It warms each call, requests a collection
before measurement, then rejects batches interrupted by a reported collection.
The probe retains 128 separate 4 KiB buffers to check that the counter can
detect growth. It checks for unexpected snapshot copies, missed refreshes and
spurious movement events.

| Windows Duskers 1.205, Unity 5.3.4f1 | Calls | Observed managed heap change in one run |
| --- | ---: | ---: |
| Control buffers | 128 | 1,048,576 B |
| Cached `Mission.Current` | 32,768 | 0 B |
| Idle monitor, forced samples | 32,768 | 0 B |
| Plugin `LateUpdate`, same frame | 32,768 | 0 B |
| Unchanged fleet with room listener | 32,768 | 0 B |
| Retained new snapshots, three drones and five rooms | 8,192 | 266,240 B |

Unity's bundled Mono reports approximate heap growth through
`GC.GetTotalMemory(false)`. Free pages can hide allocations. The probe allows
32 KiB growth per steady batch and 512 bytes per retained refresh on average.
The zero readings mean that the counter detected no growth. These measurements
exclude rendering and native allocations.

[Guide index](README.md) · [Integration test details](../tests/Integration/README.md)
