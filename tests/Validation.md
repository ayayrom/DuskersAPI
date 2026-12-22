<!-- Last edited: 2026-12-22T09:13:39Z by Aaron Ba -->
# DuskersAPI 0.2.1 validation

Tested on Windows with SDK 10.0.405. The baseline was the local 0.2.0
mission code before this change. Both builds used the same game libraries.
The installed plugin directory and player saves were left alone.

## Managed allocation benchmark

Run from the API directory in PowerShell.

```powershell
dotnet run --project tests/MissionTests.csproj -c Release
$env:DOTNET_TieredCompilation = "0"
dotnet run --project tests/MissionTests.csproj -c Release -- --benchmark
```

The benchmark simulates four drones and 32 rooms at 60 updates per simulated
second, moving one drone every second. Each mode warms up for 60,000 frames
and measures 600,000 more. Disabled skips the monitor. Idle runs it with no
readers or subscribers. Active reads the selected drone every frame and
subscribes to room changes. The same benchmark and game stand-ins ran with
each version's Mission source files.

| Mode | Median ns per simulated frame | Thread bytes allocated | GC counts 0/1/2 |
| --- | ---: | ---: | ---: |
| Disabled (0.2.0 harness) | 2.29 | 0 | 0/0/0 |
| Disabled (0.2.1 harness) | 2.26 | 0 | 0/0/0 |
| 0.2.0 idle | 57.82 | 84,222,992 | 5/0/0 |
| 0.2.1 idle | 4.26 | 0 | 0/0/0 |
| 0.2.0 active | 56.79 | 97,072,120 | 5/0/0 |
| 0.2.1 active | 45.27 | 73,843,840 | 4/0/0 |

Five runs per build produced identical allocation and collection counts.
Timing varied across processes. These measurements cover the managed loop
on .NET 10 and exclude rendering and Unity's native calls. The regression
suite separately asserts zero idle allocations, including after unsubscribing.

## Live tutorial

An isolated copy of Duskers ran Unity 5.3.4f1 in Windows batch mode with
BepInEx 5.4.23.6 using the installed MonoBehaviour entry point. A temporary
test plugin redirected the game file directory to a scratch profile, selected
Drone Operator Training, and called the game's StartMission method. Each
configuration used a fresh process. Active runs included the separate 0.2.0
example overlay and a test observer reading Current every frame and listening
for lifecycle and room events.

| Configuration | Mean ms per game frame | Managed heap change (bytes) | Gen 0 collections |
| --- | ---: | ---: | ---: |
| API disabled | 0.9107 | 2,068,480 | 0 |
| 0.2.0 idle | 0.9039 | 2,084,864 | 0 |
| 0.2.1 idle | 0.9320 | 2,031,616 | 0 |
| 0.2.0 active | 0.9036 | 2,052,096 | 0 |
| 0.2.1 active | 0.9032 | 2,060,288 | 0 |

Each row covers one 3,000-frame window in the first tutorial after 500
warm-up frames and a forced collection. Stopwatch measured elapsed time.
GC.GetTotalMemory(false) measures heap size across the game and all plugins.
Its change can differ from total allocations. Idle frame time rose in this
sample. These short batch runs cannot establish a player-visible FPS change.

Each run entered training twice, invoked the native exit command, then
loaded MenuScene to repeat the test. The active observer recorded exactly
one Loaded, Started and Unloaded per mission, with two drones and five rooms.
Both unload callbacks saw IsExiting true and Current null. Each menu had
one F3 entry with the API enabled. Invoking its action displayed the right
plugin count. Simulated F8 key reads toggled the example overlay.

The automated suite also covers same-manager restarts, replacements between
frames, destroyed objects, reassigned drone numbers, disabled drones,
subscriber failures and main-thread access. The game tests did not cover
physical keyboard input, visual layout, a full campaign, Linux or Steam Deck.

## Hook choice

In the installed game, DungeonManager.DroneEnteredRoom carries only a Room.
It cannot identify a particular drone or a transition into transit.
DungeonManager.StartMission delegates to GameplayManager, which owns the
start flag. ResetPerDungeonState clears it. Reading the instance fields and
flags in LateUpdate covers already-running missions and manager replacement
without adding gameplay patches. Room comparisons use instance IDs only
while a listener is attached. Transitions shorter than 0.2 seconds may be
missed.
