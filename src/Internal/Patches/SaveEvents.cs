using System;
using HarmonyLib;

namespace DuskersAPI
{
    [HarmonyPatch(typeof(SettingsFile), "LoadSettingFile")]
    internal static class LoadPatch
    {
        private static void Postfix(SettingsFile __instance, string __0, bool __result)
        {
            if (__result && __instance is UniverseSaveFile universe)
                SeedPatch.Identify(universe);
            if (__result && (__instance is GameSaveFile || __instance is UniverseSaveFile || __instance is GalaxySaveFile))
                Campaign.Notify(__instance.GetType().Name, __0, true);
        }
    }

    [HarmonyPatch(typeof(SettingsFile), "SaveSetting", new[] { typeof(string), typeof(string) })]
    internal static class SeedPatch
    {
        private static void Postfix(SettingsFile __instance, string __0)
        {
            if (__0 == "UNIVERSE_SEED" && __instance is UniverseSaveFile universe)
                Identify(universe);
        }

        internal static void Identify(UniverseSaveFile universe)
        {
            try
            {
                Campaign.Identify(universe);
                // A menu action can change modes again before the next LateUpdate.
                Api.RefreshCampaign();
            }
            catch (Exception error) { Mission.ReportError?.Invoke(error); }
        }
    }

    [HarmonyPatch(typeof(SettingsFile), "SaveSettingFile")]
    internal static class SavePatch
    {
        private static void Postfix(SettingsFile __instance, string __0, bool __result)
        {
            if (__result && (__instance is GameSaveFile || __instance is UniverseSaveFile || __instance is GalaxySaveFile))
                Campaign.Notify(__instance.GetType().Name, __0, false);
        }
    }
}
