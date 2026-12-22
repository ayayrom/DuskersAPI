using System;
using HarmonyLib;

namespace DuskersAPI
{
    internal static class RunProtection
    {
        internal static void Install()
        {
            // Keep these patches through Unity teardown. The game can still save
            // after the API plugin receives OnDestroy.
            var harmony = new Harmony(Plugin.PluginId + ".profile");
            try
            {
                var stats = Type.GetType("Steamworks.SteamUserStats, Assembly-CSharp-firstpass", true);
                var guard = new HarmonyMethod(typeof(SteamWrites), nameof(SteamWrites.Allow));
                foreach (var method in SteamWrites.Find(stats))
                    if (harmony.Patch(method, prefix: guard) == null)
                        throw new InvalidOperationException("Could not protect Steam method " + method.Name);

                var root = typeof(GameFileHelper).GetMethod(nameof(GameFileHelper.GetBaseGameFileLocation));
                if (harmony.Patch(root, prefix: new HarmonyMethod(typeof(RunProtection), nameof(UseProfile))) == null)
                    throw new InvalidOperationException("Could not redirect the Duskers profile.");
            }
            catch
            {
                harmony.UnpatchSelf();
                throw;
            }
        }

        private static bool UseProfile(ref string __result)
        {
            if (!ModdedRun.IsActive) return true;
            __result = ModdedRun.ProfileDirectory;
            return false;
        }
    }
}
