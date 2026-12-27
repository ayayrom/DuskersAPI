# DuskersAPI

[Download the latest release](https://github.com/ayayrom/DuskersAPI/releases/latest) ·
[Build a mod](docs/starters.md) · [Guides](docs/README.md) ·
[API reference](docs/api-reference.md) · [Changelog](CHANGELOG.md)

DuskersAPI lets C# mods add terminal commands, control drones and ship
systems, and build custom campaigns in [Duskers](https://store.steampowered.com/app/254320/Duskers/).
It runs on BepInEx 5 and HarmonyX.

**Playing co-op on Windows?** Follow the [CoopPlay guide](https://github.com/ayayrom/DuskersCoopPlay/blob/main/INSTALL.md).
The [CoopPlay ZIP](https://github.com/ayayrom/DuskersCoopPlay/releases/latest)
already includes the API and patcher.

## Installation

Choose the [release ZIP](https://github.com/ayayrom/DuskersAPI/releases/latest)
for your **Duskers 1.205** executable. Each includes the loader, API,
profile patcher and three optional mods. Playing requires no SDK.

| Game | ZIP ending | Setup |
| --- | --- | --- |
| Windows, including 64-bit PCs | `-Windows-x86.zip` | [Windows](INSTALL.md) |
| Native Linux or Steam Deck | `-Linux.zip` | [Linux x64 or x86](docs/install-linux.md) |
| macOS | `-macOS.zip` | [macOS](docs/install-macos.md) |
| Windows game through Proton | `-Proton-SteamDeck.zip` | [Proton and Steam Deck](docs/install-proton.md) |

1. Close Duskers and extract the download outside the game folder.
2. Follow the included `INSTALL.md`. Install or replace both DLLs together.
3. Press **F3** at the main menu. Check for **Modded profile** and the
   version you downloaded. [Still seeing an older version?](docs/compatibility.md#an-upgrade-still-shows-the-old-version)

Manual installation and gameplay are verified on Windows x86.
Other platforms and mod managers still need in-game verification.

## Saves and the F3 menu

**Vanilla and modded campaigns stay separate.** On Windows, the original
saves stay in `Documents/My Games/Duskers`. The API uses
`Documents/My Games/Duskers-Modded` and disables Steam leaderboard,
statistics and achievement writes during modded runs.
[Return to your original campaign](INSTALL.md#saves-and-removal).

**Settings, aliases, custom drone names and boards carry over** at startup,
even when playing solo with only DuskersAPI installed. Session slots inherit
these preferences from your modded profile. [See how local edits work](docs/modded-runs.md#what-carries-over).

Press **F3** to see loaded mods or **F3 → L** to choose which ones load
next time. DuskersAPI 2.0.0 logs plugin changes and leaves backups to you.
Before changing mods or resetting a campaign, close the game and copy
`Duskers-Modded` somewhere safe. [Recover an existing backup manually](docs/modded-runs.md#restore-a-backup).

## Try a terminal command

With the game closed, merge the `BepInEx` folder from the optional
[Locator](examples/Locator/Locator.cs) ZIP into the game folder.
In a mission, enter `whereis 1 2` to see each drone's room.
Use `whereis` for the selected drone.

## Make a mod

[Build your first plugin](docs/starters.md) with the included templates.
Use `Mission.Current` for a snapshot and `World` for live controls.
If your mod used profile backups or restores, [check the methods and
properties removed in 2.0.0](docs/compatibility.md#upgrade-to-200) before rebuilding.

- [Register commands](docs/terminal-commands.md) and [handle events](docs/plugin-lifecycle.md).
- [Chain drone orders](docs/drone-control.md#chain-orders), [use the workshop](docs/cargo.md#use-the-native-workshop) or [control ship systems](docs/ship-systems.md).
- [Start a shared campaign](docs/multiplayer.md#start-a-shared-campaign) and [transfer mission checkpoints](docs/multiplayer.md#transfer-a-mission).

## Building from source

Install the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
and [set up the loader](#installation). From the repository root, run
`dotnet build -c Release` to build both DLLs under `bin/Release/net35/`.
To install them too, close Duskers and run the following command.

```sh
dotnet build -c Release -p:InstallMod=true
```

If discovery picks the wrong folder, append `-p:GameDir="D:\Games\Duskers"`
with your own path. See [packaging](docs/packaging.md) for release builds.

## Testing

```sh
dotnet run --project tests/MissionTests.csproj -c Release
dotnet run --project tests/Integration/Runner -c Release -- --suite
```

The first command runs portable checks. The second uses disposable game
copies and isolated saves. See [individual scenarios](tests/Integration/README.md),
[verification](docs/verification.md) and the [game coverage audit](docs/game-coverage-audit.md).
