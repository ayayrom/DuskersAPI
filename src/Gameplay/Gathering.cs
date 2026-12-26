using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    internal static class Gathering
    {
        private static readonly FieldInfo approaching = StateFields.Field(typeof(GathererUpgrade), "isNavigatingToFuelPump");
        private static readonly FieldInfo gathering = StateFields.Field(typeof(GathererUpgrade), "gathering");
        private static readonly FieldInfo next = StateFields.Field(typeof(GathererUpgrade), "gatheringLootCommand");

        // StopPriorNavigation clears the brain but leaves the gatherer's private
        // approach flag set. A subsequent gather-all can then wait forever.
        internal static void Interrupt(Drone drone)
        {
            Navigation.InterruptGather(drone);
            if (drone.Upgrades == null) return;
            drone.isGatheringLoot = false;
            foreach (var item in drone.Upgrades)
                if (item is GathererUpgrade unit && ((bool)approaching.GetValue(unit) ||
                    (bool)gathering.GetValue(unit) || next.GetValue(unit) != null))
                {
                    approaching.SetValue(unit, false);
                    gathering.SetValue(unit, false);
                    next.SetValue(unit, null);
                }
        }

        internal static void ResumeAfterPump(GathererUpgrade unit)
        {
            // The game's next pile routine expects a local, argument-free gather.
            // Never accept command text, selectors or callbacks from the checkpoint.
            next.SetValue(unit, DroneHandle.CommandFor(unit));
            unit.drone.isGatheringLoot = true;
        }
    }

    [HarmonyPatch(typeof(Drone), nameof(Drone.StopPriorNavigation))]
    internal static class GatheringStopPatch
    {
        private static void Prefix(Drone __instance) => Gathering.Interrupt(__instance);
    }
}
