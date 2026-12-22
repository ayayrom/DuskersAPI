# Campaigns and difficulty

`Campaign.Started` runs once for a newly equipped fleet, including a player
reset. `Campaign.MapReady` also runs when loading an existing fleet or
returning from a derelict. Subscribe before starting the run.

```csharp
Campaign.Started.Subscribe(mod, player =>
{
    if (Campaign.Mode != GameModeEnum.Normal || player.Drones.Count == 0) return;
    var scout = player.Drones[0];
    scout.DroneName = "Surveyor";
    Cargo.Set(Supply.Scrap, 10);
    if (DroneAbilities.Grant(DroneUpgradeType.Scanner, out var scanner).Succeeded)
        Cargo.Equip(scout, 0, scanner);
});
```

Read `DaysAlive`, `UniverseDays`, `BestDays` and `ThreatLevel`.
`DaysChanged` reports travel. `IncreaseThreat()` unlocks the next native
infestation tier up to 4. `ThreatChanged` also covers normal progression.
`Discover(type)` updates the game's upgrade lists and help manual.
`Discovered` fires on first discovery. Check `Knows(type)` or `KnownUpgrades`.

## Ending a run

```csharp
Campaign.Evaluating.Subscribe(mod, check =>
{
    if (check.Days >= 50) check.Conclude(CampaignOutcome.Victory, "Survived 50 days");
});
Campaign.Ended.Subscribe(mod, result => Logger.LogInfo(result.Reason));
```

Rules run on map load, after travel advances time and on `Campaign.Evaluate()`.
Use the latter after a mod objective changes. The first victory or defeat
wins. A native game over also records defeat for an active campaign.
`Outcome` and `EndReason` persist with the player. A modded result records
the ending and raises the event. It leaves the player in control of
extraction, returning to the menu or resetting. No platform score is sent.

## Replays and resets

On a fresh normal profile at the main menu, call `Campaign.StartSeeded(53121)`.
A seed of -1 is reserved. Read `Seeded`, `UniverseSeed` and `GalaxySeed`.
The replay fixes universe generation, starting location rolls and galaxy
and system seeds. Installed mods, difficulty, profile unlocks, player choices
and live combat randomness still matter.

On the system map, while stopped at a ship in normal mode, call
`Campaign.Reset(scope)`. This is destructive to the active modded save.
`Resetting` can cancel. Before clearing anything the API copies the profile
and reports the backup directory through `ResetStarted`. A backup failure
stops the reset. Wait for `MapReady` and acquire fresh references.

| Scope | Effect |
| --- | --- |
| `CampaignReset.Player` | Replace the fleet and supplies in the same universe. |
| `CampaignReset.Galaxy` | Regenerate the current galaxy with its saved layout and seed. Keep the player. |
| `CampaignReset.Universe` | Start a new campaign with a new ID and fleet. Optionally pass a second argument for the seed. |

Use [F3 restore](modded-runs.md) to restore a backup on restart.
`ModdedRun.Backup()` also creates an on-demand snapshot.

## Difficulty

`Campaign.Difficulty` returns a snapshot. Modify it and call `Apply()` to
save native settings in the modded profile. Apply before generating a ship.
Keep the original snapshot to restore it later.

```csharp
var preset = new DifficultyPreset {
    Scrap = ChallengeLevel.Hard, UpgradeWear = ChallengeLevel.Easy,
    Vents = false, ObstaclesInStartRoom = false
};
DifficultyPreset.Presets.Register(mod, "scarcity", preset);
preset.Apply();
ShipGeneration.Configuring.Subscribe(mod, rules => rules.Obstacles(0.5f, 1));
```

`Obstacles(large, debris)` scales large objects and small clutter separately
from 0 to 4. One preserves normal density. The game also applies its graphics
settings. For fixed salvage counts see [ship generation](generation.md).
Use [hazard timers and native event rates](hazards.md) and
[slot failure chances](ship-systems.md) for more precise tuning.
