using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace DuskersAPI
{
    public static partial class Campaign
    {
        internal const string SeededKey = "DUSKERSAPI_SEEDED";

        /// <summary>Only API-seeded normal runs opt into deterministic galaxy and system seeds.</summary>
        public static bool Seeded => GameThread.IsCurrent && Mode == GameModeEnum.Normal &&
            !GlobalSettings.IsTutorial && UniverseSaveFile.Instance != null && UniverseSaveFile.Get(SeededKey, false);

        internal static int DeriveSeed(string stream)
        {
            int result = ModContext.SeedFor(Plugin.PluginId, stream, UniverseSeed);
            return result == -1 ? 0 : result;
        }

        internal static int MapSeed(int native)
        {
            if (!Seeded || string.IsNullOrEmpty(GalaxyProcessor.GalaxyFolderName)) return native;
            return DeriveSeed("galaxy:" + GalaxyProcessor.GalaxyFolderName);
        }

        internal static int SavedMapSeed(int native)
        {
            if (!Seeded) return native;
            string map = GalaxySaveFile.Get("DATA", "");
            return string.IsNullOrEmpty(map) ? MapSeed(native) : DeriveSeed("galaxy:" + map);
        }
    }

    // The normal universe processor picks a new wall-clock seed even if the
    // universe is seeded. Use the same value for its preview and the saved map.
    [HarmonyPatch(typeof(GalaxyProcessor), "BuildStarSystems", new[] { typeof(int) })]
    internal static class GalaxyBuildPatch
    {
        private static void Prefix(ref int __0) => __0 = Campaign.MapSeed(__0);
    }

    [HarmonyPatch(typeof(GalaxySaveFile), "SaveGalaxySeed")]
    internal static class GalaxySeedPatch
    {
        private static void Prefix(ref int __0) => __0 = Campaign.SavedMapSeed(__0);
    }

    [HarmonyPatch(typeof(GalaxySaveFile), "GetGalaxySeed")]
    internal static class GalaxyLoadSeedPatch
    {
        private static void Postfix(ref int __result) => __result = Campaign.SavedMapSeed(__result);
    }

    [HarmonyPatch(typeof(GalaxySaveFile), "SaveSystemSeed")]
    internal static class SystemSeedPatch
    {
        private static void Prefix(string __0, ref int __1)
        {
            if (!Campaign.Seeded || GalaxySaveFile.GetSystemSeed(__0, -1) != -1) return;
            __1 = Campaign.DeriveSeed("system:" + GalaxyProcessor.GalaxyFolderName + "/" + __0);
            UnityEngine.Random.seed = __1;
        }
    }

    [HarmonyPatch]
    internal static class StartLocationPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(UniverseMapManager), "ChooseStartingGalaxy");
            yield return AccessTools.Method(typeof(GalaxyMapManager), "DetermineStartupStarSystem");
        }

        private static int StartSeed(int ticks, string name) => Campaign.Seeded ? Campaign.DeriveSeed(name) : ticks;

        // Only replace the local wall-clock roll. Preserve native seed restoration.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            var ticks = AccessTools.PropertyGetter(typeof(DateTime), "Ticks");
            var setSeed = AccessTools.PropertySetter(typeof(UnityEngine.Random), "seed");
            for (int i = 2; i < code.Count; i++)
            {
                if (!code[i - 2].Calls(ticks) || code[i - 1].opcode != OpCodes.Conv_I4 || !code[i].Calls(setSeed)) continue;
                code.Insert(i, new CodeInstruction(OpCodes.Ldstr, original.Name));
                code.Insert(i + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(StartLocationPatch), "StartSeed")));
                return code;
            }
            throw new MissingMethodException("Cannot locate the startup seed in " + original.Name);
        }
    }
}
