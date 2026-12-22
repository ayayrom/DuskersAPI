# Challenges and records

All results stay in the modded profile. The API does not submit scores,
statistics or achievements to Steam.

## Start a daily challenge

```csharp
var id = mod.ContentIdFor("rescue");
Challenges.Rules.Register(mod, "rescue", new ChallengeRules(
    "Bring them home", ChallengePeriod.Daily, goal: 2, maxMissions: 2,
    maxSeconds: 600, requireSeed: true, attempts: 3));

Challenges.Scoring.Subscribe(mod, e => {
    if (e.Run.Id != id || e.Failed) return;
    e.Points = e.Mission.ScrapCollected * 10;
    e.Progress = e.Mission.StrandedDroneIds.Length == 0 ? 1 : 0;
});
```

Call `Challenges.Launch(id, "Pilot")` from a fresh modded main menu. It
starts a normal seeded universe and activates the challenge on the map.
It refuses to replace an existing universe. Use `Challenges.Start(id, "Pilot")`
on the map to begin an attempt in an existing campaign. A seed requirement
checks `Campaign.UniverseSeed` against `Challenges.Window(id).Seed`.

| Period | Window |
| --- | --- |
| `Daily` | Midnight to midnight UTC |
| `Weekly` | Monday at 00:00 UTC to the next Monday |
| `Open` | No deadline |

Only one attempt can run in a campaign at once. The seed and attempt budget
belong to the challenge ID and window. Zero limits mean unlimited. A successful
extraction or takeover adds one progress and awards one point per scrap by
default. Other outcomes fail the attempt. Modify those values in `Scoring`.
Time is mission seconds rounded up for each mission. Finishing exactly at a
mission or time limit counts. The UTC deadline is exclusive.

`Challenges.Credit(points, progress)` handles other events.
`Challenges.Current` includes saved progress and outcome. `Completed` fires
on a win, failure, expiry or `Abandon()`. `Challenges.Leaderboard(id)` returns
the best 100 wins this window, ranked by points, then shorter time, then
earlier attempt. Pass the saved `run.Window` to inspect an older board.
The game's own mode is available as `Challenges.NativePeriod`. In native
daily or weekly mode, start rules for that same period. Use `DailyHiddenScrap`,
`DailySentryScrap` and `WeeklySeconds` when writing native mode scoring rules.

## Counters and unlocks

```csharp
var counter = mod.ContentIdFor("rescues");
Achievements.Definitions.Register(mod, "crew",
    new AchievementSpec("Full crew", counter, goal: 4));
Achievements.Unlocked.Subscribe(mod, e => Logger.LogInfo(e.Title));
Statistics.Add(counter);
```

`Statistics.Get(counter)` reads a lifetime counter. Pass `SaveScope.Campaign`
or `SaveScope.Mission` to both Add and Get for shorter lifetimes. Only profile
counters trigger automatic awards. For an achievement without a counter, call
`Achievements.Unlock(id)`. Repeating an unlock does not repeat the event.
`Achievements.Get(id)` returns a local record or null. The native
`AchievementId` overload reports game unlock requests recorded locally.

`Statistics.Mission` is the live summary or the last finished mission.
`Statistics.Campaign` and `Statistics.Lifetime` read the game's own local
survival, fuel, scrap, travel and drone loss counters for the current mode.
