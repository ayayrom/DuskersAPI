# Create a daily challenge

## Start a daily challenge

Give the player two missions and ten minutes of mission time to bring
everyone home twice. Each scrap collected earns ten points. The score
stays in the [modded profile](modded-runs.md).

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
On the system map of a normal test campaign, press **Shift+F8** once.
This starts an attempt and counts toward today's limit of three.

```csharp
var id = mod.ContentIdFor("rescue");
Challenges.Rules.Register(mod, "rescue", new ChallengeRules(
    "Bring them home", ChallengePeriod.Daily, goal: 2,
    maxMissions: 2, maxSeconds: 600, attempts: 3));

Controls.Bind(mod, "rescue", KeyCode.F8, key =>
{
    var started = Challenges.Start(id, "Pilot");
    Screens.Notify(mod, started.Succeeded ? "Bring them home started" : started.Reason);
}, InputLayer.Map, KeyModifiers.Shift);

Challenges.Scoring.Subscribe(mod, score =>
{
    if (score.Run.Id != id || score.Failed) return;
    score.Points = score.Mission.ScrapCollected * 10;
    score.Progress = score.Mission.StrandedDroneIds.Length == 0 ? 1 : 0;
});
Challenges.Changed.Subscribe(mod, run =>
{
    if (run.Id == id)
        Logger.LogInfo(run.Outcome + " | progress " + run.Progress + "/2 | points " + run.Score);
});
```

Extract with the whole crew. Check `BepInEx/LogOutput.log` for `progress 1/2`.
Do it again before time runs out to see `Won`. To test in one mission,
change the goal and the log text to one. An extraction or takeover can
score. Other mission outcomes fail the attempt.

## Control attempts and deadlines

| Question | Rule |
| --- | --- |
| When does the score reset? | Daily windows roll at midnight UTC. Weekly windows start Monday at 00:00 UTC. `Open` has no deadline. |
| Why can't I start again? | One active attempt per campaign. The attempt budget follows the challenge ID and window. Check `Challenges.Current`. `Abandon()` ends the active attempt. |
| How does timing work? | Mission seconds round up per mission. Finishing exactly at a time or mission limit counts. The UTC deadline itself is too late. Zero limits mean unlimited. |
| Can everyone use the same universe? | Set `requireSeed: true` and use `Challenges.Launch(id, "Pilot")` from a fresh normal main menu. It won't replace a universe. On an existing map, `Start` checks the current seed against `Challenges.Window(id).Seed`. |

Use `Challenges.Credit(points, progress)` for events outside mission scoring.
`Completed` reports wins, failures, expiry and abandonment. `Leaderboard(id)`
returns the top 100 wins for the current window. Ties favor shorter times,
then earlier attempts. Pass `run.Window` to look up a past board.

In the game's own daily or weekly mode, match `Challenges.NativePeriod`.
The game exposes `DailyHiddenScrap`, `DailySentryScrap` and `WeeklySeconds`
for scoring.

## Counters and unlocks

For a separate local achievement, add this to **Setup**. It counts successful
extractions with no stranded drones. Check the log after the fourth one
for `Full crew`. There's no Steam submission.

```csharp
var counter = mod.ContentIdFor("rescues");
Achievements.Definitions.Register(mod, "crew",
    new AchievementSpec("Full crew", counter, goal: 4));
Achievements.Unlocked.Subscribe(mod, award => Logger.LogInfo(award.Title));
MissionControl.Completed.Subscribe(mod, mission =>
{
    if (mission.Outcome != MissionOutcome.Extracted || mission.StrandedDroneIds.Length != 0) return;
    var result = Statistics.Add(counter);
    if (!result.Succeeded) Logger.LogWarning(result.Reason);
});
```

`Statistics.Get(counter)` reads the total. Only profile counters grant
automatic awards. For shorter-lived totals pass `SaveScope.Campaign` or
`SaveScope.Mission` to both `Add` and `Get`. A manual `Achievements.Unlock(id)`
only raises an event on the first unlock. `Statistics.Campaign` and
`Statistics.Lifetime` expose the game's local survival and resource totals.

[Challenge and record methods](reference/records.md) · [Guide index](README.md)
