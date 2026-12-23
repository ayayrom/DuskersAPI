# Live game checks

Run from the repository root with a local Duskers installation and BepInEx 5.

```powershell
dotnet run --project tests/Integration/Runner -c Release
```

Set `DUSKERS_GAME_DIR` to override game discovery. The runner builds the
plugin and probe and copies the game and loader into a fresh directory under
`obj/validation`. Only the copied game assembly gets a fixed, verified
test profile path. The runner loads only the API and probe plugins. It
checks a vanilla sentinel after every process.

The first launch checks F3 search and settings, native saves, data migration,
tutorial startup, command reattachment, restart, abort and cleanup. The second
simulates a missing plugin, queues a restore through F3 and replays a
universe seed. The third checks the restored campaign and rollback copy.
Add `-- --tutorial-only` for just the first launch. Test setup skips
the boot animation when possible and initializes missing tutorial settings
on the disposable profile.

Run with `-- --campaign-only` for a fresh generated universe. This checks
resource limits, cargo transfers and boarding. The probe initializes missing
visual lists for unvisited systems before pressing Ready in batch mode.
It dismisses mission logs, verifies pause and cancellation, requests exit
and compares the debrief against the actual cargo transfer. The log includes
the number of pumps tested. Add `--generated` to request a procedural
starting ship with extra airlocks for redocking. On authored layouts
the probe skips redocking if no second airlock exists.

For a full campaign round trip run
`dotnet run --project tests/Integration/Runner -c Release -- --campaign-only --generated --restore-campaign`.
This adds a separate equipment supplier, crafts and activates an upgrade,
then removes the supplier DLL from the fixture. A second process verifies
the warning, missing content fallback and continued campaign play. It changes
the inventory and schedules restoration. A third process verifies the
original fleet, ship, materials, equipment, metadata and remaining charges
and activates the restored upgrade with the supplier back in place.

On failure, inspect `game/probe.log`, `game/BepInEx/LogOutput.log` and
`game/unity.log` in the printed directory. Add `-- --keep` to retain a
successful fixture. Never distribute the fixture or its game libraries.
Windows with Duskers 1.205 is verified locally. Native Linux requires
a local game copy and its BepInEx startup script.

## Test the Windows 1.0.0 ZIPs

Keep the original BepInEx x86 archive and replace the example path below.
Run both commands from the same checkout.

```powershell
dotnet run --project tools/Thunderstore -c Release -- --release --loader "C:\Downloads\BepInEx_win_x86_5.4.23.6.zip"
dotnet run --project tests/Integration/Runner -c Release -- --release-packages
```

The runner verifies checksums and DLLs, installs the loader, API, profile patcher and
all three examples in a disposable copy and plays through extraction. Look
for `1/1 Windows scenarios passed.` Use `--packages` for the separate
[local Thunderstore packages](../../docs/packaging.md#install-the-zips).
