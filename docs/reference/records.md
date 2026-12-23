# Challenges and records

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Create a daily challenge](../challenges.md)

[`Challenges`](#challenges) · [`ChallengeOutcome`](#challengeoutcome) · [`ChallengePeriod`](#challengeperiod) · [`ChallengeRules`](#challengerules) · [`ChallengeRun`](#challengerun) · [`ChallengeScoring`](#challengescoring) · [`ChallengeWindow`](#challengewindow) · [`Statistics`](#statistics) · [`SurvivalStats`](#survivalstats) · [`CounterChange`](#counterchange) · [`Achievements`](#achievements) · [`AchievementSpec`](#achievementspec) · [`AchievementUnlock`](#achievementunlock)

## Challenges

Local scores only. The API never calls a Steam leaderboard for these runs.

```csharp
public static class Challenges
{
    public static GameEvent<ChallengeRun> Changed { get; }
    public static GameEvent<ChallengeRun> Completed { get; }
    public static ChallengeRun Current { get; }
    public static int DailyHiddenScrap { get; }
    public static int DailySentryScrap { get; }
    public static ChallengePeriod NativePeriod { get; }
    public static ContentRegistry<ChallengeRules> Rules { get; }
    public static GameEvent<ChallengeScoring> Scoring { get; }
    public static GameEvent<ChallengeRun> Started { get; }
    public static int WeeklySeconds { get; }

    public static ActionResult Abandon();
    public static ActionResult Credit(int points, int progress = 0);
    // Use a fresh profile to launch directly into the current window's seeded universe.
    public static ActionResult Launch(string id, string pilot);
    public static ChallengeRun[] Leaderboard(string id, string window = null);
    public static ActionResult Start(string id, string pilot);
    public static ChallengeWindow Window(string id);
}
```

[Challenges.cs](../../src/Gameplay/Challenges.cs)

## ChallengeOutcome

```csharp
public enum ChallengeOutcome
{
    Active = 0,
    Won = 1,
    Failed = 2,
    Expired = 3,
    Abandoned = 4,
}
```

[ChallengeRules.cs](../../src/Content/ChallengeRules.cs)

## ChallengePeriod

```csharp
public enum ChallengePeriod
{
    Open = 0,
    Daily = 1,
    Weekly = 2,
}
```

[ChallengeRules.cs](../../src/Content/ChallengeRules.cs)

## ChallengeRules

```csharp
public sealed class ChallengeRules
{
    public ChallengeRules(string title, ChallengePeriod period, int goal, int maxMissions = 0,
        int maxSeconds = 0, bool requireSeed = false, int attempts = 0);

    public int Attempts { get; }
    public int Goal { get; }
    public int MaxMissions { get; }
    public int MaxSeconds { get; }
    public ChallengePeriod Period { get; }
    public bool RequireSeed { get; }
    public string Title { get; }
}
```

[ChallengeRules.cs](../../src/Content/ChallengeRules.cs)

## ChallengeRun

Saved attempt. Its targets and deadlines are fixed when play begins.

```csharp
public sealed class ChallengeRun
{
    public int Attempt { get; }
    public string CampaignId { get; }
    public DateTime EndsUtc { get; }
    public DateTime? FinishedUtc { get; }
    public int Goal { get; }
    public string Id { get; }
    public int Missions { get; }
    public ChallengeOutcome Outcome { get; }
    public string Pilot { get; }
    public int Progress { get; }
    public int Score { get; }
    public int Seconds { get; }
    public int Seed { get; }
    public DateTime StartedUtc { get; }
    public string Window { get; }
}
```

[ChallengeRules.cs](../../src/Content/ChallengeRules.cs)

## ChallengeScoring

```csharp
public sealed class ChallengeScoring
{
    public bool Failed { get; set; }
    public MissionSummary Mission { get; }
    public int Points { get; set; }
    public int Progress { get; set; }
    public ChallengeRun Run { get; }
}
```

[Challenges.cs](../../src/Gameplay/Challenges.cs)

## ChallengeWindow

Daily windows roll at midnight UTC. Weekly windows begin on Monday.

```csharp
public sealed class ChallengeWindow
{
    public ChallengeWindow(string id, ChallengePeriod period, DateTime nowUtc);

    public DateTime EndsUtc { get; }
    public string Key { get; }
    public ChallengePeriod Period { get; }
    public int Seed { get; }
}
```

[ChallengeRules.cs](../../src/Content/ChallengeRules.cs)

## Statistics

```csharp
public static class Statistics
{
    public static SurvivalStats Campaign { get; }
    public static GameEvent<CounterChange> Changed { get; }
    public static SurvivalStats Lifetime { get; }
    public static MissionSummary Mission { get; }

    // Increment a signed custom counter and commit any profile awards in the same write.
    public static ActionResult Add(string id, int delta = 1, SaveScope scope = SaveScope.Profile);
    public static int Get(string id, SaveScope scope = SaveScope.Profile);
}
```

[Statistics.cs](../../src/Gameplay/Statistics.cs)

## SurvivalStats

```csharp
public sealed class SurvivalStats
{
    public int Days { get; }
    public int Galaxies { get; }
    public int JumpFuel { get; }
    public int LostDrones { get; }
    public int Propulsion { get; }
    public int Scrap { get; }
    public int Systems { get; }
}
```

[Statistics.cs](../../src/Gameplay/Statistics.cs)

## CounterChange

```csharp
public sealed class CounterChange
{
    public int After { get; }
    public int Before { get; }
    public string Id { get; }
    public SaveScope Scope { get; }
}
```

[Statistics.cs](../../src/Gameplay/Statistics.cs)

## Achievements

```csharp
public static class Achievements
{
    public static ContentRegistry<AchievementSpec> Definitions { get; }
    public static GameEvent<AchievementUnlock> Unlocked { get; }

    public static AchievementUnlock Get(AchievementId native);
    public static AchievementUnlock Get(string id);
    public static ActionResult Unlock(string id);
}
```

[Statistics.cs](../../src/Gameplay/Statistics.cs)

## AchievementSpec

```csharp
public sealed class AchievementSpec
{
    public AchievementSpec(string title, string counter = null, int goal = 1);

    public string Counter { get; }
    public int Goal { get; }
    public string Title { get; }
}
```

[Statistics.cs](../../src/Gameplay/Statistics.cs)

## AchievementUnlock

```csharp
public sealed class AchievementUnlock
{
    public string Id { get; }
    public string Title { get; }
    public DateTime UnlockedUtc { get; }
}
```

[Statistics.cs](../../src/Gameplay/Statistics.cs)
