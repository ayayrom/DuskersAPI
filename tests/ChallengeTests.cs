using System;
using DuskersAPI;

internal static class ChallengeTests
{
    static void Check(bool value, string reason)
    {
        if (!value) throw new Exception(reason);
    }

    internal static void Run()
    {
        const string id = "test.a:rescue";
        var monday = new DateTime(2024, 12, 30, 0, 0, 0, DateTimeKind.Utc);
        var sunday = monday.AddDays(7).AddTicks(-1);
        var week = new ChallengeWindow(id, ChallengePeriod.Weekly, monday);
        var day = new ChallengeWindow(id, ChallengePeriod.Daily, monday);
        Check(week.Key == "week-20241230" && week.EndsUtc == monday.AddDays(7) &&
            week.Seed == new ChallengeWindow(id, ChallengePeriod.Weekly, sunday).Seed &&
            week.Seed != new ChallengeWindow(id, ChallengePeriod.Weekly, sunday.AddTicks(1)).Seed &&
            week.Seed != day.Seed && day.EndsUtc == monday.AddDays(1), "UTC rollover at year boundary");
        var rules = new ChallengeRules("Rescue", ChallengePeriod.Daily, 4, 2, 60, true);
        var run = ChallengeRun.Begin(id, rules, day, "a", "pilot", day.Seed, 1, monday);
        var first = run.Apply(7, 1, true, 25, false, false, monday);
        var next = new ChallengeRun(ContentState.Parse(first.State.Serialize()));
        Check(next.Progress == 1 && next.Score == 7 && next.Missions == 1 && next.Seconds == 25 && run.Progress == 0,
            "saved progress");
        var win = next.Apply(4, 3, true, 35, false, false, monday);
        Check(win.Outcome == ChallengeOutcome.Won && win.Apply(10, 1, false, 0, false, false, monday) == null &&
            win.Score == 11 && win.FinishedUtc == monday, "win on limit");
        Check(next.Apply(4, 2, true, 15, false, false, monday).Outcome == ChallengeOutcome.Failed &&
            next.Apply(4, 3, true, 36, false, false, monday).Outcome == ChallengeOutcome.Failed &&
            next.Apply(4, 3, true, 1, true, false, monday).Outcome == ChallengeOutcome.Failed &&
            next.Apply(4, 3, true, 1, false, false, day.EndsUtc).Outcome == ChallengeOutcome.Expired, "loss precedence");
        var fast = next.Apply(4, 5, true, 10, false, false, monday);
        var more = next.Apply(int.MaxValue, int.MaxValue, true, 20, false, false, monday);
        Check(ChallengeRun.Compare(fast, win) < 0 && ChallengeRun.Compare(more, fast) < 0 &&
            more.Score == int.MaxValue && more.Progress == 4, "ranking and overflow");
        Console.WriteLine("Daily and weekly deadlines, mission limits and ranking passed.");
    }
}
