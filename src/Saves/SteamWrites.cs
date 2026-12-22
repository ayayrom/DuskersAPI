using System;
using System.Collections.Generic;
using System.Reflection;

namespace DuskersAPI
{
    internal static class SteamWrites
    {
        // A skipped call returns false or an invalid (zero) Steam call handle.
        internal static bool Allow() => !ModdedRun.IsActive;

        // Include all overloads, especially both versions of SetStat. Leave reads alone.
        internal static IEnumerable<MethodInfo> Find(Type stats)
        {
            var methods = stats.GetMethods(BindingFlags.Public | BindingFlags.Static);
            foreach (string name in new[] {
                "UploadLeaderboardScore", "AttachLeaderboardUGC", "SetAchievement", "ClearAchievement",
                "IndicateAchievementProgress", "SetStat", "UpdateAvgRateStat", "ResetAllStats", "StoreStats"
            })
            {
                bool found = false;
                foreach (var method in methods)
                {
                    if (method.Name != name) continue;
                    found = true;
                    yield return method;
                }
                if (!found) throw new MissingMethodException(stats.FullName, name);
            }
        }
    }
}
