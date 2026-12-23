# Customize a campaign

## Give a new fleet a starting bonus

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples) and
start a fresh normal test campaign. Check the first drone's name and the
scrap balance. Return from a mission and check the log. You should get
another map entry without receiving the bonus twice.

```csharp
Campaign.Started.Subscribe(mod, player =>
{
    if (Campaign.Mode != GameModeEnum.Normal || player.Drones.Count == 0) return;
    player.Drones[0].DroneName = "Surveyor";
    var result = Cargo.Add(Supply.Scrap, 3);
    if (!result.Succeeded) Logger.LogWarning(result.Reason);
});
Campaign.MapReady.Subscribe(mod, player =>
    Logger.LogInfo("Day " + Campaign.DaysAlive + " | scrap " + Cargo.Get(Supply.Scrap)));
```

- `Started` runs once per newly equipped fleet, including after a player
  reset. Use it for [starting upgrades](cargo.md#move-equipment).
- `MapReady` also runs when loading an existing game or returning from a
  derelict. Use it to refresh displays and reacquire fleet members.
- `DaysChanged` reports travel. `ThreatChanged` tracks infestation tiers.
  `IncreaseThreat()` advances the tier up to four. `Discover(type)` adds
  an upgrade to the manual. Check `Knows(type)` before offering a tutorial.

## Ending a run

This example **records a victory in the campaign save**. Try it in a test
run. Add the following in **Setup**. To test sooner, change 50 in both
places to a day you can reach in one trip.

```csharp
Campaign.Evaluating.Subscribe(mod, check =>
{
    if (check.Days >= 50) check.Conclude(CampaignOutcome.Victory, "Survived 50 days");
});
Campaign.Ended.Subscribe(mod, result => Logger.LogInfo(result.Reason));
```

The game checks on map load and after travel. Call `Campaign.Evaluate()`
after a custom objective changes. The first victory or defeat wins.
A native game over also records defeat for an active campaign.
`Outcome` and `EndReason` persist. The player still controls extraction
and returning to the menu. Steam scores stay disabled.

## Replays and resets

From the main menu, `Campaign.StartSeeded(53121)` starts a fresh normal
universe. It refuses to replace an existing one. The seed `-1` is reserved.
The same seed repeats universe generation and starting location rolls.
Difficulty, mods, profile unlocks, player choices and combat can still differ.

**Reset changes the active modded save.** Use `Campaign.Reset(scope)` only
after the player chooses a reset while stopped at a ship on the normal
system map. Choose the smallest scope that fits.

| Scope | What changes |
| --- | --- |
| `CampaignReset.Player` | Replace the fleet and supplies in this universe. |
| `CampaignReset.Galaxy` | Regenerate the current galaxy with its saved layout and seed. Keep the player. |
| `CampaignReset.Universe` | Create a new campaign ID and fleet. Only this scope accepts an optional seed. |

`Resetting` can cancel. A failed backup stops the reset. `ResetStarted`
reports the backup directory. Wait for `MapReady` before looking up the
new objects. To undo the reset, [restore the backup](modded-runs.md#restore-a-backup).

## Difficulty

`Campaign.Difficulty` gives you a copy of the current settings. To try
harder scrap scarcity while preserving the other settings, add this in
**Setup**. **Shift+F8** on the map saves the change in the modded profile.
Open the game's difficulty settings to check or reverse it.

```csharp
Controls.Bind(mod, "scarcity", KeyCode.F8, key =>
{
    var settings = Campaign.Difficulty;
    if (settings == null) return;
    settings.Scrap = ChallengeLevel.Hard;
    var result = settings.Apply();
    Screens.Notify(mod, result.Succeeded ? "Scrap difficulty set to Hard" : result.Reason);
}, InputLayer.Map, KeyModifiers.Shift);
```

Apply settings before generating a ship. To adjust clutter only, use
`rules.Obstacles(0.5f, 1)` in [ShipGeneration.Configuring](generation.md#use-native-generation).
That halves large obstacles and keeps normal debris density. Both multipliers
range from 0 to 4. Graphics settings also affect the result.

[Campaign methods](reference/campaign.md) · [Difficulty settings](reference/stories.md#difficultypreset) · [Guide index](README.md)
