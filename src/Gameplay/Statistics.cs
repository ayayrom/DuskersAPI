using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed class SurvivalStats
    {
        public int Days { get; }
        public int Scrap { get; }
        public int JumpFuel { get; }
        public int Propulsion { get; }
        public int Systems { get; }
        public int Galaxies { get; }
        public int LostDrones { get; }

        internal SurvivalStats(string prefix)
        {
            Days = GameSaveFile.Get(prefix + "DAYS", 0);
            Scrap = GameSaveFile.Get(prefix + "SCRAP_COL", 0);
            JumpFuel = GameSaveFile.Get(prefix + "JFUEL_COL", 0);
            Propulsion = GameSaveFile.Get(prefix + "PFUEL_COL", 0);
            Systems = GameSaveFile.Get(prefix + "SYS_VISITED", 0);
            Galaxies = GameSaveFile.Get(prefix + "GAL_VISITED", 0);
            LostDrones = GameSaveFile.Get(prefix + "DRN_DEAD", 0);
        }
    }

    public sealed class CounterChange
    {
        public string Id { get; }
        public SaveScope Scope { get; }
        public int Before { get; }
        public int After { get; }
        internal CounterChange(string id, SaveScope scope, int before, int after)
        { Id = id; Scope = scope; Before = before; After = after; }
    }

    public static class Statistics
    {
        private static readonly ScopedRecord profile = new ScopedRecord("statistics", SaveScope.Profile);
        private static readonly ScopedRecord campaign = new ScopedRecord("statistics", SaveScope.Campaign);
        private static readonly ScopedRecord mission = new ScopedRecord("statistics", SaveScope.Mission);

        public static GameEvent<CounterChange> Changed { get; } = new GameEvent<CounterChange>("statistics.changed");
        public static MissionSummary Mission => GameThread.IsCurrent ? MissionControl.Preview() ?? MissionControl.Last : null;
        public static SurvivalStats Campaign => GameThread.IsCurrent && DuskersAPI.Campaign.Id != null ?
            new SurvivalStats("ST_CUR_") : null;
        public static SurvivalStats Lifetime => GameThread.IsCurrent && GameSaveFile.Instance != null ?
            new SurvivalStats("ST_TTL_") : null;

        private static ScopedRecord Store(SaveScope scope) => scope == SaveScope.Mission ? mission :
            scope == SaveScope.Campaign ? campaign : scope == SaveScope.Profile ? profile : null;

        public static int Get(string id, SaveScope scope = SaveScope.Profile) =>
            ContentId.IsValid(id) ? Store(scope)?.Read()?.Integer(id) ?? 0 : 0;

        /// <summary>Increment a signed custom counter and commit any profile awards in the same write.</summary>
        public static ActionResult Add(string id, int delta = 1, SaveScope scope = SaveScope.Profile) =>
            GameActions.Run("statistics.add." + id, id, () =>
            {
                var store = Store(scope);
                var table = store?.Read();
                if (table == null || !ContentId.IsValid(id)) return ActionResult.Reject("Use a valid ID and active scope.");
                int old = table.Integer(id);
                long value = (long)old + delta;
                if (value > int.MaxValue || value < int.MinValue) return ActionResult.Reject("Counter overflow.");
                if (value == old) return ActionResult.Success;
                var draft = ScopedRecord.Copy(table);
                draft.Set(id, (int)value);
                var awards = new List<AchievementUnlock>();
                if (scope == SaveScope.Profile && delta > 0)
                    foreach (string key in Achievements.Definitions.Ids)
                    {
                        var rule = Achievements.Definitions.Get(key);
                        if (rule?.Counter != id || value < rule.Goal) continue;
                        var award = Record(draft, key, rule.Title);
                        if (award != null) awards.Add(award);
                    }
                if (!store.Save(table, draft)) return ScopedRecord.Expired();
                Changed.Raise(new CounterChange(id, scope, old, (int)value));
                foreach (var award in awards) Achievements.Unlocked.Raise(award);
                return ActionResult.Success;
            });

        internal static AchievementUnlock Find(string id)
        {
            string saved = ContentId.IsValid(id) ? profile.Read()?["award/" + id] : null;
            return saved == null ? null : new AchievementUnlock(ContentState.Parse(saved));
        }

        private static AchievementUnlock Record(ContentState draft, string id, string title)
        {
            string field = "award/" + id;
            if (draft[field] != null) return null;
            var award = new ContentState(id)
            {
                ["name"] = title,
                ["utc"] = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)
            };
            draft[field] = award.Serialize();
            return new AchievementUnlock(award);
        }

        internal static ActionResult Award(string id, string title)
        {
            var table = profile.Read();
            if (table == null) return World.Blocked("No active profile.");
            if (table["award/" + id] != null) return ActionResult.Success;
            var draft = ScopedRecord.Copy(table);
            var award = Record(draft, id, title);
            if (!profile.Save(table, draft)) return ScopedRecord.Expired();
            Achievements.Unlocked.Raise(award);
            return ActionResult.Success;
        }
    }

    public sealed class AchievementSpec
    {
        public string Title { get; }
        public string Counter { get; }
        public int Goal { get; }

        public AchievementSpec(string title, string counter = null, int goal = 1)
        {
            if (string.IsNullOrEmpty(title) || counter != null && !ContentId.IsValid(counter) || goal <= 0)
                throw new ArgumentException("Use a title, optional profile counter ID and positive goal.");
            Title = title;
            Counter = counter;
            Goal = goal;
        }
    }

    public sealed class AchievementUnlock
    {
        public string Id { get; }
        public string Title { get; }
        public DateTime UnlockedUtc { get; }
        internal AchievementUnlock(ContentState row)
        {
            Id = row.Id;
            Title = row["name"];
            UnlockedUtc = new DateTime(long.Parse(row["utc"], CultureInfo.InvariantCulture), DateTimeKind.Utc);
        }
    }

    public static class Achievements
    {
        public static ContentRegistry<AchievementSpec> Definitions { get; } = new ContentRegistry<AchievementSpec>();
        public static GameEvent<AchievementUnlock> Unlocked { get; } = new GameEvent<AchievementUnlock>("achievement.unlocked");
        public static AchievementUnlock Get(string id) => Statistics.Find(id);
        public static AchievementUnlock Get(AchievementId native) => Get(NativeId(native));
        internal static string NativeId(AchievementId id) => ContentId.Create(Plugin.PluginId, "native." + id);

        public static ActionResult Unlock(string id) => GameActions.Run("achievement.unlock." + id, id, () =>
        {
            var rule = ContentId.IsValid(id) ? Definitions.Get(id) : null;
            if (rule == null || rule.Counter != null && Statistics.Get(rule.Counter) < rule.Goal)
                return ActionResult.Reject("Unknown achievement or unmet target.");
            return Statistics.Award(id, rule.Title);
        });
    }

    // Observe the local game request even when Steam is offline. All Steam
    // writes remain blocked independently by RunProtection.
    [HarmonyPatch(typeof(AchievementsManager), "UnlockAchievement", typeof(AchievementId))]
    internal static class AchievementPatch
    {
        private static void Prefix(AchievementId __0)
        {
            if (!GameThread.IsCurrent || !Api.IsReady || !Enum.IsDefined(typeof(AchievementId), __0)) return;
            try { Statistics.Award(Achievements.NativeId(__0), __0.ToString()); }
            catch (Exception error) { Api.Report(Plugin.PluginId, "achievement.native", error); }
        }
    }
}
