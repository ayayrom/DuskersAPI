# Live game checks

Run from the repository root with Duskers 1.205 and BepInEx 5 installed.

```sh
dotnet run --project tests/Integration/Runner -c Release -- --suite
```

The runner copies the game into `obj/validation`, redirects saves in the
copy and checks that a separate vanilla test save stays unchanged.
To override game discovery, add `-p:GameDir="D:\Games\Duskers"` before
`--` and substitute your installation path.

## Run one scenario

Replace `--suite` with the options below. Omit `-- --suite` for the
tutorial, missing-plugin warning and backup restore across three launches.

| Options | What to check |
| --- | --- |
| `--tutorial-only` | Commands, movement, mission restart and cleanup |
| `--api-only` | Save isolation with just the API. Add `--no-patcher` to test the plugin alone. |
| `--campaign-only --generated --restore-campaign` | Board a generated ship, remove an equipment provider and recover the original campaign and upgrade |
| `--campaign-only --cooperation` | Transfer checkpoints between two isolated sessions |
| `--examples` | Build the starter mods and try them in a mission |
| `--list` | Show all available scenarios |

See the [verification guide](../../docs/verification.md#installed-game)
for platform setup, travel, workshop, orders and ship systems.

## Test the release ZIPs

[Build the archives](../../docs/packaging.md#build-all-platforms) in the
same checkout. Then run the following command on the target platform.

```sh
dotnet run --project tests/Integration/Runner -c Release -- --release-packages
```

The runner checks the files, installs the loader, API, patcher and three
examples in a fresh copy, then plays through extraction. Use `--packages`
for [local Thunderstore ZIPs](../../docs/packaging.md#build-local-thunderstore-packages).

## Inspect a failure

Open the printed directory and check `game/probe.log`,
`game/BepInEx/LogOutput.log` and `game/unity.log`. Append `--keep`
to retain a successful test copy. Keep game files and logs local.
