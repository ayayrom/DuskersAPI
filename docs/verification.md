# Verifying a development build

Run commands from the DuskersAPI repository with .NET SDK 10.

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
