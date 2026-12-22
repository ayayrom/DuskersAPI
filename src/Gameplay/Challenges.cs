using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    public sealed class ChallengeScoring
    {
        public ChallengeRun Run { get; }
        public MissionSummary Mission { get; }
        public int Points { get; set; }
        public int Progress { get; set; }
        public bool Failed { get; set; }
        internal ChallengeScoring(ChallengeRun run, MissionSummary mission)
        {
            Run = run;
            Mission = mission;
            Failed = mission.Outcome != MissionOutcome.Extracted && mission.Outcome != MissionOutcome.Commandeered;
            if (!Failed)
            {
                Progress = 1;
                Points = mission.ScrapCollected;
            }
        }
    }

    /// <summary>Local scores only. The API never calls a Steam leaderboard for these runs.</summary>
    public static class Challenges
    {
        private static readonly ScopedRecord data = new ScopedRecord("challenges", SaveScope.Profile);
        private static string scheduled, name;
        private static long deadline;
        private static bool scoring;
        public static ContentRegistry<ChallengeRules> Rules { get; } = new ContentRegistry<ChallengeRules>();
        public static GameEvent<ChallengeRun> Started { get; } = new GameEvent<ChallengeRun>("challenge.started");
        public static GameEvent<ChallengeScoring> Scoring { get; } = new GameEvent<ChallengeScoring>("challenge.scoring");
        public static GameEvent<ChallengeRun> Changed { get; } = new GameEvent<ChallengeRun>("challenge.changed");
        public static GameEvent<ChallengeRun> Completed { get; } = new GameEvent<ChallengeRun>("challenge.completed");

        public static ChallengeWindow Window(string id)
        {
            var rules = ContentId.IsValid(id) ? Rules.Get(id) : null;
            return rules == null ? null : new ChallengeWindow(id, rules.Period, DateTime.UtcNow);
        }

        public static ChallengePeriod NativePeriod => Campaign.Mode == GameModeEnum.DailyChallenge ? ChallengePeriod.Daily :
            Campaign.Mode == GameModeEnum.WeeklyChallenge ? ChallengePeriod.Weekly : ChallengePeriod.Open;
        public static int WeeklySeconds => NativePeriod == ChallengePeriod.Weekly ? GameSaveFile.Get("CH_WKLY_TIME", 0) : 0;
        public static int DailyHiddenScrap => DailyChallengeManager.IsActive ? DailyChallengeManager.HiddenScrapAmount : 0;
        public static int DailySentryScrap => DailyChallengeManager.IsActive ? DailyChallengeManager.SentryScrapAmount : 0;
        public static ChallengeRun Current => GameThread.IsCurrent ? Lookup(data.Read(), Campaign.Id) : null;

        private static ChallengeRun Lookup(ContentState table, string campaign)
        {
            string value = campaign == null ? null : table?["run/" + campaign];
            return value == null ? null : new ChallengeRun(ContentState.Parse(value));
        }

        public static ChallengeRun[] Leaderboard(string id, string window = null)
        {
            if (!ContentId.IsValid(id)) return new ChallengeRun[0];
            string key = window ?? Window(id)?.Key;
            string value = key == null ? null : data.Read()?["scores/" + id + "/" + key];
            return value == null ? new ChallengeRun[0] :
                Array.ConvertAll(value.Split('\n'), row => new ChallengeRun(ContentState.Parse(row)));
        }

        private static bool Pilot(string pilot) => !string.IsNullOrEmpty(pilot) && pilot.Trim().Length != 0 &&
            pilot.Length <= 64 && pilot.IndexOfAny(new[] { '\r', '\n' }) < 0;

        private static bool HasAttempt(string id, ChallengeWindow window, ContentState table, out int next)
        {
            int used = table.Integer("attempts/" + id + "/" + window.Key);
            next = used == int.MaxValue ? 0 : used + 1;
            int limit = Rules.Get(id).Attempts;
            return next != 0 && (limit == 0 || next <= limit);
        }

        /// <summary>Use a fresh profile to launch directly into the current window's seeded universe.</summary>
        public static ActionResult Launch(string id, string pilot) => GameActions.Run("challenge.launch", id, () =>
        {
            var window = Window(id);
            if (window == null || !Pilot(pilot) || scheduled != null || !HasAttempt(id, window, data.Read(), out _))
                return ActionResult.Reject("Check challenge, pilot and remaining attempts.");
            scheduled = id;
            name = pilot;
            var result = Campaign.StartSeeded(window.Seed);
            if (!result.Succeeded) scheduled = name = null;
            return result;
        });

        public static ActionResult Start(string id, string pilot) => GameActions.Run("challenge.start", id, () =>
        {
            string campaign = Campaign.Id;
            var window = Window(id);
            if (campaign == null || !Cargo.Available || World.IsLoaded || Travel.IsMoving || window == null || !Pilot(pilot))
                return ActionResult.Reject("Choose a registered challenge and a pilot on the system map.");
            if (NativePeriod != ChallengePeriod.Open && NativePeriod != window.Period)
                return ActionResult.Reject("Use rules for the active native challenge period.");
            var rules = Rules.Get(id);
            if (rules.RequireSeed && window.Seed != Campaign.UniverseSeed) return ActionResult.Reject("Different universe seed.");
            CheckDeadline();
            var table = data.Read();
            if (Lookup(table, campaign)?.Outcome == ChallengeOutcome.Active || scoring ||
                !HasAttempt(id, window, table, out int attempt)) return ActionResult.Reject("Active run or no attempts left.");
            var run = ChallengeRun.Begin(id, rules, window, campaign, pilot.Trim(), Campaign.UniverseSeed, attempt, DateTime.UtcNow);
            var draft = ScopedRecord.Copy(table);
            draft["run/" + campaign] = run.State.Serialize();
            draft.Set("attempts/" + id + "/" + window.Key, attempt);
            if (!data.Save(table, draft)) return ScopedRecord.Expired();
            deadline = window.EndsUtc.Ticks;
            Started.Raise(run);
            return ActionResult.Success;
        });

        public static ActionResult Credit(int points, int progress = 0) => GameActions.Run("challenge.credit", null,
            () => Change(Campaign.Id, points, progress, null, false));

        public static ActionResult Abandon() => GameActions.Run("challenge.abandon", null,
            () => Change(Campaign.Id, 0, 0, null, true));

        internal static void OnMap()
        {
            try
            {
                var current = Current;
                deadline = current?.Outcome == ChallengeOutcome.Active ? current.EndsUtc.Ticks : 0;
                CheckDeadline();
                if (scheduled == null) return;
                string id = scheduled, pilot = name;
                scheduled = name = null;
                if (Window(id)?.Seed != Campaign.UniverseSeed) return;
                var result = Start(id, pilot);
                if (!result.Succeeded) UnityEngine.Debug.LogWarning("DuskersAPI could not start challenge. " + result.Reason);
            }
            catch (Exception error) { Api.Report(Plugin.PluginId, "challenge.map", error); }
        }

        internal static void CheckDeadline()
        {
            if (deadline == 0 || deadline == DateTime.MaxValue.Ticks || DateTime.UtcNow.Ticks < deadline || scoring) return;
            deadline = 0;
            try
            {
                if (Current?.Outcome == ChallengeOutcome.Active && DateTime.UtcNow >= Current.EndsUtc)
                    Change(Campaign.Id, 0, 0, null, false);
            }
            catch (Exception error) { Api.Report(Plugin.PluginId, "challenge.deadline", error); }
        }

        internal static void FinishMission(MissionSummary summary)
        {
            if (summary.CampaignId == null) return;
            try { Change(summary.CampaignId, 0, 0, summary, false); }
            catch (Exception error) { Api.Report(Plugin.PluginId, "challenge.score", error); }
        }

        private static ActionResult Change(string campaign, int points, int progress, MissionSummary mission, bool abandon)
        {
            var table = data.Read();
            var run = Lookup(table, campaign);
            if (run?.Outcome != ChallengeOutcome.Active || scoring || progress < 0)
                return ActionResult.Reject("Use an active challenge and nonnegative progress.");
            bool failed = false;
            int seconds = 0;
            if (!abandon && DateTime.UtcNow < run.EndsUtc && Rules.Get(run.Id) == null)
                return ActionResult.Reject("Missing challenge provider.", ActionStatus.Unavailable);
            if (mission != null && DateTime.UtcNow < run.EndsUtc)
            {
                var change = new ChallengeScoring(run, mission);
                scoring = true;
                try { Scoring.Raise(change); }
                finally { scoring = false; }
                points = change.Points;
                progress = Math.Max(0, change.Progress);
                failed = change.Failed;
                seconds = (int)Math.Min(int.MaxValue, Math.Ceiling(Math.Max(0, mission.Seconds)));
            }
            var next = run.Apply(points, progress, mission != null, seconds, failed, abandon, DateTime.UtcNow);
            var draft = ScopedRecord.Copy(table);
            draft["run/" + campaign] = next.State.Serialize();
            if (next.Outcome == ChallengeOutcome.Won)
            {
                var scores = new List<ChallengeRun>(Leaderboard(next.Id, next.Window)) { next };
                scores.Sort(ChallengeRun.Compare);
                if (scores.Count > 100) scores.RemoveRange(100, scores.Count - 100);
                draft["scores/" + next.Id + "/" + next.Window] =
                    string.Join("\n", scores.ConvertAll(item => item.State.Serialize()).ToArray());
            }
            if (!data.Save(table, draft)) return ScopedRecord.Expired();
            if (next.Outcome != ChallengeOutcome.Active) deadline = 0;
            Changed.Raise(next);
            if (next.Outcome != ChallengeOutcome.Active) Completed.Raise(next);
            return ActionResult.Success;
        }
    }
}
