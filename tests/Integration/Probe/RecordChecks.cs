using DuskersAPI;

public sealed partial class Probe
{
    private string daily, weekly, awardId, counterId;
    private int awards, finishes, scored;
    private void PrepareRecords()
    {
        Check(Api.Supports("records"), "records hooks");
        daily = mod.ContentIdFor("daily");
        weekly = mod.ContentIdFor("weekly");
        awardId = mod.ContentIdFor("award");
        counterId = mod.ContentIdFor("points");
        Challenges.Rules.Register(mod, "daily", new ChallengeRules("Recovery", ChallengePeriod.Daily, 3, 1, 180,
            requireSeed: true, attempts: 2));
        Challenges.Rules.Register(mod, "weekly", new ChallengeRules("Relay", ChallengePeriod.Weekly, 10, 10, 300));
        Challenges.Scoring.Subscribe(mod, change =>
        {
            Check(change.Run.Id == daily && change.Mission.Outcome == MissionOutcome.Extracted, "mission scoring");
            change.Points = 25;
            change.Progress = 2;
            scored++;
        });
        Challenges.Completed.Subscribe(mod, run => finishes++);
        Achievements.Definitions.Register(mod, "award", new AchievementSpec("Two points", counterId, 2));
        Achievements.Unlocked.Subscribe(mod, e => awards++);
        if (scenario.EndsWith("reload"))
        {
            GalaxyMapManager.PreserveData = true;
            MainMenu.LaunchGameFinal();
        }
        else Ok(Challenges.Launch(daily, "Pilot"), "launch daily");
    }

    private void CheckPoints()
    {
        var run = Challenges.Current;
        Log("daily " + run?.Window + " seed " + run?.Seed + " universe " + Campaign.UniverseSeed);
        Check(run?.Id == daily && run.Seed == Challenges.Window(daily).Seed && run.Seed == Campaign.UniverseSeed &&
            run.Outcome == ChallengeOutcome.Active && !Challenges.Start(weekly, "Pilot").Succeeded, "seed and active run");
        Ok(Challenges.Credit(5, 1), "first point");
        Check(!Achievements.Unlock(awardId).Succeeded, "unmet counter");
        Ok(Statistics.Add(counterId, 2), "profile count");
        Ok(Statistics.Add(counterId, 3, SaveScope.Campaign), "campaign count");
        Ok(Achievements.Unlock(awardId), "repeat award");
        Check(awards == 1 && Statistics.Get(counterId) == 2 && Statistics.Get(counterId, SaveScope.Campaign) == 3 &&
            !Statistics.Add(counterId, int.MaxValue).Succeeded, "profile and campaign counters");
        var native = AchievementsManager.Instance ?? new AchievementsManager();
        native.UnlockAchievement(AchievementId.Survive365Days);
        native.UnlockAchievement(AchievementId.Survive365Days);
        Check(awards == 2 && Achievements.Get(AchievementId.Survive365Days) != null &&
            Statistics.Campaign != null && Statistics.Lifetime != null, "local achievement");
    }

    private void CheckMissionPoints()
    {
        Ok(Statistics.Add(counterId, 4, SaveScope.Mission), "mission count");
        Check(Statistics.Get(counterId, SaveScope.Mission) == 4 && Statistics.Mission.Seconds >= 12 &&
            Statistics.Mission.MissionId == Mission.Id, "mission stats");
        var exit = MissionControl.Extract();
        if (!exit.Succeeded) Ok(MissionControl.Extract(), "extract records");
    }

    private void VerifyScores()
    {
        Check(Challenges.Current?.Score == 30 && Challenges.Current.Outcome == ChallengeOutcome.Won && finishes == 1 &&
            scored == 1 && !Challenges.Credit(100).Succeeded, "score at extraction");
        Log("on map mission " + Mission.Id + " live " + World.IsLoaded + " counter " +
            Statistics.Get(counterId, SaveScope.Mission) + " summary " + Statistics.Mission?.Outcome);
        Check(Mission.Id == null && Statistics.Get(counterId, SaveScope.Mission) == 0, "mission counter expired");
        Check(Statistics.Mission.Outcome == MissionOutcome.Extracted, "final statistics");
        Ok(Challenges.Start(daily, "Other"), "second attempt");
        Ok(Challenges.Credit(70, 3), "second win");
        Check(!Challenges.Start(daily, "Third").Succeeded && Challenges.Leaderboard(daily).Length == 2, "limit");
        Ok(Challenges.Start(weekly, "Runner"), "weekly");
        Ok(Challenges.Credit(15, 5), "unfinished weekly");
        Log("two daily scores, active weekly, awards " + awards);
    }

    private void CheckScoreReload()
    {
        var rows = Challenges.Leaderboard(daily);
        var active = Challenges.Current;
        Check(rows.Length == 2 && rows[0].Pilot == "Other" && rows[0].Score == 70 && rows[1].Score == 30 &&
            rows[1].Missions == 1 && rows[1].Seconds > 0, "ranked daily scores");
        Check(active?.Id == weekly && active.Progress == 5 && Challenges.Leaderboard(weekly).Length == 0, "weekly resume");
        Check(Achievements.Get(awardId).Title == "Two points" && Statistics.Get(counterId, SaveScope.Campaign) == 3 &&
            Statistics.Get(counterId) == 2 && awards == 0, "saved award and counts");
        Ok(Challenges.Abandon(), "abandon");
        Check(Challenges.Current.Outcome == ChallengeOutcome.Abandoned && Challenges.Leaderboard(weekly).Length == 0,
            "abandoned run excluded");
        Log("local leaderboard and saved counters passed");
    }
}
