using System;
using System.Globalization;

namespace DuskersAPI
{
    public enum ChallengePeriod { Open, Daily, Weekly }
    public enum ChallengeOutcome { Active, Won, Failed, Expired, Abandoned }

    /// <summary>Daily windows roll at midnight UTC. Weekly windows begin on Monday.</summary>
    public sealed class ChallengeWindow
    {
        public ChallengePeriod Period { get; }
        public string Key { get; }
        public DateTime EndsUtc { get; }
        public int Seed { get; }

        public ChallengeWindow(string id, ChallengePeriod period, DateTime nowUtc)
        {
            if (!ContentId.IsValid(id) || nowUtc.Kind != DateTimeKind.Utc || !Enum.IsDefined(typeof(ChallengePeriod), period))
                throw new ArgumentException("Supply a challenge ID, period and UTC time.");
            Period = period;
            DateTime start = nowUtc.Date;
            if (period == ChallengePeriod.Weekly) start = start.AddDays(-(((int)start.DayOfWeek + 6) % 7));
            Key = period == ChallengePeriod.Open ? "open" :
                (period == ChallengePeriod.Weekly ? "week-" : "day-") + start.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            EndsUtc = period == ChallengePeriod.Open ? DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc) :
                start.AddDays(period == ChallengePeriod.Daily ? 1 : 7);
            Seed = ModContext.SeedFor(id, Key, 0) & int.MaxValue;
        }
    }

    public sealed class ChallengeRules
    {
        public string Title { get; }
        public ChallengePeriod Period { get; }
        public int Goal { get; }
        public int MaxMissions { get; }
        public int MaxSeconds { get; }
        public bool RequireSeed { get; }
        public int Attempts { get; }

        public ChallengeRules(string title, ChallengePeriod period, int goal, int maxMissions = 0, int maxSeconds = 0,
            bool requireSeed = false, int attempts = 0)
        {
            if (string.IsNullOrEmpty(title) || !Enum.IsDefined(typeof(ChallengePeriod), period) ||
                goal <= 0 || maxMissions < 0 || maxSeconds < 0 || attempts < 0)
                throw new ArgumentException("Supply a title, valid period, positive goal and nonnegative limits.");
            Title = title;
            Period = period;
            Goal = goal;
            MaxMissions = maxMissions;
            MaxSeconds = maxSeconds;
            RequireSeed = requireSeed;
            Attempts = attempts;
        }
    }

    /// <summary>Saved attempt. Its targets and deadlines are fixed when play begins.</summary>
    public sealed class ChallengeRun
    {
        internal readonly ContentState State;
        public string Id => State.Id;
        public string Window => State["window"];
        public string Pilot => State["pilot"];
        public string CampaignId => State["campaign"];
        public int Seed => State.Integer("seed");
        public int Progress => State.Integer("progress");
        public int Goal => State.Integer("goal");
        public int Score => State.Integer("score");
        public int Missions => State.Integer("missions");
        public int Seconds => State.Integer("seconds");
        public int Attempt => State.Integer("attempt");
        public ChallengeOutcome Outcome => (ChallengeOutcome)State.Integer("outcome");
        public DateTime EndsUtc => Date("expires");
        public DateTime StartedUtc => Date("started");
        public DateTime? FinishedUtc => State["finished"] == null ? (DateTime?)null : Date("finished");
        private DateTime Date(string key) => new DateTime(long.Parse(State[key], CultureInfo.InvariantCulture), DateTimeKind.Utc);

        internal ChallengeRun(ContentState state) { State = state; }
        internal static ChallengeRun Begin(string id, ChallengeRules rules, ChallengeWindow window, string campaign,
            string pilot, int seed, int attempt, DateTime nowUtc)
        {
            var data = new ContentState(id)
            {
                ["window"] = window.Key,
                ["pilot"] = pilot,
                ["campaign"] = campaign,
                ["expires"] = window.EndsUtc.Ticks.ToString(CultureInfo.InvariantCulture),
                ["started"] = nowUtc.Ticks.ToString(CultureInfo.InvariantCulture)
            };
            data.Set("goal", rules.Goal);
            data.Set("max-missions", rules.MaxMissions);
            data.Set("max-time", rules.MaxSeconds);
            data.Set("seed", seed);
            data.Set("attempt", attempt);
            return new ChallengeRun(data);
        }

        internal ChallengeRun Apply(int score, int progress, bool mission, int seconds, bool failed, bool abandon, DateTime nowUtc)
        {
            if (Outcome != ChallengeOutcome.Active || seconds < 0 || progress < 0) return null;
            var data = ScopedRecord.Copy(State);
            data.Set("score", Clamp((long)Score + score));
            data.Set("missions", Clamp((long)Missions + (mission ? 1 : 0)));
            data.Set("progress", (int)Math.Min(Goal, (long)Progress + progress));
            data.Set("seconds", Clamp((long)Seconds + seconds));
            int limit = State.Integer("max-missions");
            int time = State.Integer("max-time");
            var next = new ChallengeRun(data);
            var end = ChallengeOutcome.Active;
            if (nowUtc >= EndsUtc) end = ChallengeOutcome.Expired;
            else if (abandon) end = ChallengeOutcome.Abandoned;
            else if (failed || time > 0 && next.Seconds > time) end = ChallengeOutcome.Failed;
            else if (next.Progress >= Goal) end = ChallengeOutcome.Won;
            else if (limit > 0 && next.Missions >= limit || time > 0 && next.Seconds >= time) end = ChallengeOutcome.Failed;
            data.Set("outcome", (int)end);
            if (end != ChallengeOutcome.Active) data["finished"] = nowUtc.Ticks.ToString(CultureInfo.InvariantCulture);
            return next;
        }

        private static int Clamp(long n) => (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, n));
        internal static int Compare(ChallengeRun a, ChallengeRun b)
        {
            int order = b.Score.CompareTo(a.Score);
            if (order == 0) order = a.Seconds.CompareTo(b.Seconds);
            if (order == 0) order = a.Attempt.CompareTo(b.Attempt);
            return order;
        }
    }
}
