# Verifying a development build

Run commands from the DuskersAPI repository with .NET SDK 10.

## Portable campaign on Windows and Linux

```sh
dotnet run --project tests/MissionTests.csproj -c Release -- --gameplay
```

[Mission tests](../.github/workflows/mission-tests.yml) runs this on both
Windows and Ubuntu. Five separate processes share a temporary profile. In
each process the API loads, a drone crosses a passage on the saved ship,
the [Locator example](../examples/Locator/Locator.cs) reports its position,
and an upgrade tries to draw power. The test checks mission cleanup and the
original save after each run.

| Launch | Expected result |
| --- | --- |
| New campaign | Craft and install a scanner. Use one of three charges. |
| Provider removed | Back up the profile and warn. Continue with the scanner inert. Queue a restore. |
| Provider restored | Recover the original equipment and spend a second charge. |
| Provider updated | Back up the old versions and warn. Spend the last charge. |
| Same versions again | Keep the empty scanner. Skip the backup and warning. |

The test exercises production API code with stand-ins for Unity, BepInEx
and game objects. It checks all three launcher configurations. On Linux
it also starts a local shell fixture from a directory with spaces.

## Installed game

Use a local Duskers 1.205 installation with BepInEx 5.4.23.6. Set
`DUSKERS_GAME_DIR` to the game directory if discovery picks the wrong copy.
The [isolated runner](../tests/Integration/Runner/Program.cs) builds the API,
copies the game, redirects the copy to a scratch profile, then checks the
vanilla test save after every launch. Keep the game files and logs local.

```sh
dotnet run --project tests/Integration/Runner -c Release -- --list
dotnet run --project tests/Integration/Runner -c Release -- --suite
dotnet run --project tests/Integration/Runner -c Release -- --campaign-only --generated --restore-campaign
```

The suite runs 28 scenarios in separate directories. A failure keeps its
fixture under `obj/validation`, prints the last log lines and causes a nonzero
exit after the remaining scenarios run. Use `--keep` to preserve a successful
fixture too. The camera and asset scenarios enable graphics automatically.

| Run one scenario | What to check |
| --- | --- |
| No arguments | Tutorial, commands, movement, doors, mission restart, profile reload and restore |
| `--api-only` or `--blocked` | Automatic protection and blocked-folder handling. Repeat with `--no-patcher`. |
| `--profiles` | Load selections, dependency rules and recovery from a damaged selection |
| `--examples` | Generate and compile the three starter mods and exercise them in a mission |
| `--packages` | Separately verify the [five local ZIPs](packaging.md) on a clean 32-bit Windows game copy |
| `--campaign-only --restore-campaign` | Board, extract, remove the supplier DLL, continue, restore and reactivate equipment |

For the following checks, add **one** option after `--campaign-only`.

| Options | What to check |
| --- | --- |
| `--generated`, `--board` | Procedural or authored layouts, salvage, enemies, combat and redocking |
| `--travel`, `--trade`, `--progression`, `--maps` | Journeys, merchant transactions, seeded resets and saved systems |
| `--boarding`, `--takeover` | Deployment checks, warnings and commandeering |
| `--story`, `--records` | Objectives, logs, challenges and scores after reloading |
| `--screens`, `--views`, `--assets` | Panels, cameras, signal loss, graphics, audio and cleanup |
| `--drops`, `--abilities` | Deployed devices and drone upgrades |
| `--systems` | Ship systems with one of `--cannon`, `--soder`, `--overload` or `--collector` |
| `--allocations` | [Memory checks](#memory-checks) |

### Host setup

- **Windows** uses the Windows game, BepInEx core and `winhttp.dll`. The
  runner writes a fresh loader configuration inside each disposable copy.
- **Native Linux** requires the executable matching `libdoorstop.so` and
  [BepInEx's launch script](https://github.com/BepInEx/BepInEx/blob/v5.4.23.6/doorstop/run_bepinex.sh).
  The runner passes the copied executable as the first argument. Use an
  executable filesystem and a graphical session for the full suite.
- **Proton on Linux** uses a Windows game and Windows BepInEx. Set
  `DUSKERS_PROTON` to the local `proton` executable and add `--proton`.
  Set `STEAM_COMPAT_CLIENT_INSTALL_PATH` if Steam is outside the detected
  locations. Each fixture uses its own compatibility directory and the
  [BepInEx winhttp override](https://docs.bepinex.dev/articles/advanced/proton_wine.html).

Hosted CI has no copy of Duskers. Live verification so far covers Windows.
Native Linux, Proton and Steam Deck still need runs on those systems.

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
For repeatable timing, set the environment variable `DOTNET_TieredCompilation`
to `0` before starting the process.

On Windows x64, five active runs each allocated 5,574,720 bytes with no
collections. The previous development build at `1347353` allocated 87,656,400
bytes. Idle sampling stayed at zero. These are .NET thread allocation counts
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
