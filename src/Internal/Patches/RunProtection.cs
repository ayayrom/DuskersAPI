using System;
using HarmonyLib;

namespace DuskersAPI
{
    internal static class RunProtection
    {
        internal static void Install()
        {
            // The game can still save during a failed startup or after OnDestroy.
            // Never remove the profile guard when installing a later patch fails.
            var harmony = new Harmony(Plugin.PluginId + ".profile");
            var root = typeof(GameFileHelper).GetMethod(nameof(GameFileHelper.GetBaseGameFileLocation));
            if (harmony.Patch(root, prefix: new HarmonyMethod(typeof(RunProtection), nameof(UseProfile))) == null)
                throw new InvalidOperationException("Could not redirect the Duskers profile.");

            // Some storefront builds omit Steamworks entirely. Keep the profile
            // redirect above and still fail closed for incompatible Steam bindings.
            var stats = Type.GetType("Steamworks.SteamUserStats, Assembly-CSharp-firstpass", false);
            if (stats == null) return;
            var guard = new HarmonyMethod(typeof(SteamWrites), nameof(SteamWrites.Allow));
            foreach (var method in SteamWrites.Find(stats))
                if (harmony.Patch(method, prefix: guard) == null)
                    throw new InvalidOperationException("Could not protect Steam method " + method.Name);
        }

        private static bool UseProfile(ref string __result)
        {
            __result = ModdedRun.RequireProfile();
            return false;
        }
    }
}
