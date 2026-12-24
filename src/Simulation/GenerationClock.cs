using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace DuskersAPI
{
    // Restrict substitutions to native generation rolls. Do not change DateTime,
    // Unity's global random functions or the constructors used by other plugins.
    [HarmonyPatch]
    internal static class GenerationClock
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(GalaxyProcessor), "GenerateNurseryDungeonsForData");
            yield return AccessTools.Method(typeof(DroneManager), "RandomlyChooseUpgrades",
                new[] { typeof(List<Drone>), typeof(int), typeof(int), typeof(bool), typeof(bool), typeof(Random) });
            yield return AccessTools.Method(typeof(DungeonManager), "RandomlyPlaceLoot");
        }

        private static long SharedTicks(long ticks, string source)
        {
            if (!Determinism.Active) return ticks;
            return source == "GenerateNurseryDungeonsForData" ? Determinism.Seed.Value : Determinism.Stream(source);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            bool found = false;
            var ticks = AccessTools.PropertyGetter(typeof(DateTime), "Ticks");
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (!instruction.Calls(ticks)) continue;
                found = true;
                yield return new CodeInstruction(OpCodes.Ldstr, original.Name);
                yield return CodeInstruction.Call(typeof(GenerationClock), nameof(SharedTicks));
            }
            if (!found) throw new MissingMethodException("Missing generation seed in " + original.Name);
        }
    }
}
