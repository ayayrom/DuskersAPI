using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    internal static class Gathering
    {
        private static readonly FieldInfo approaching = StateFields.Field(typeof(GathererUpgrade), "isNavigatingToFuelPump");
        private static readonly FieldInfo gathering = StateFields.Field(typeof(GathererUpgrade), "gathering");
        private static readonly FieldInfo next = StateFields.Field(typeof(GathererUpgrade), "gatheringLootCommand");
        private static readonly AccessTools.FieldRef<Drone, bool> busy =
            AccessTools.FieldRefAccess<Drone, bool>("currentlyProcessingACommand");
        private static readonly AccessTools.FieldRef<Drone, List<ExecutedCommand>> queue =
            AccessTools.FieldRefAccess<Drone, List<ExecutedCommand>>("queuedCommands");

        private static bool Collecting(Drone drone) => drone.isPumpingFuel || drone.isGatheringLoot;

        // Native dispatch replays the command chain at the pump and each pile.
        // It clears isGatheringLoot before checking the movement queue, then
        // rejects navigation during pumping. Defer only native follow-ups here.
        [HarmonyPatch(typeof(Drone), nameof(Drone.ExecuteCommand), typeof(ExecutedCommand), typeof(bool))]
        internal static class NativeCommand
        {
            private static bool Prefix(Drone __instance, ExecutedCommand __0, bool __1, out bool __state)
            {
                __state = false;
                if (__0?.GetType() != typeof(ExecutedCommand) || __0.Command == null || __instance.IsDead ||
                    __0.DroneNumbers?.Count > 0 && __0.Command.CommandTarget != ConsoleCommandTarget.OtherDrone)
                    return true;

                string name = __0.Command.CommandNameLower;
                if (__1 && Collecting(__instance))
                {
                    if (__instance.QueryAvailableCommands().Exists(c => c?.CommandNameLower == name))
                    {
                        queue(__instance).Add(new ExecutedCommand(__0));
                        __0.Handled = __0.Queued = true;
                    }
                    return false;
                }

                // The gatherer clears the shared argument list during dispatch.
                var args = __0.Arguments;
                __state = !__instance.isPumpingFuel && (name == "gather" || name == "pickup") &&
                    args?.Count > 0 && string.Equals(args[args.Count - 1], "all", StringComparison.OrdinalIgnoreCase);
                return true;
            }

            private static void Postfix(Drone __instance, ExecutedCommand __0, bool __state)
            {
                // Keep "all" even if no scrap was visible until the pump started.
                if (__state && __0.Handled && !__0.Queued &&
                    __instance.GetUpgrade(DroneUpgradeType.Gatherer) is GathererUpgrade unit &&
                    (__instance.isPumpingFuel || (bool)approaching.GetValue(unit)))
                    __instance.isGatheringLoot = true;
            }
        }

        [HarmonyPatch(typeof(GathererUpgrade), nameof(GathererUpgrade.Update))]
        internal static class Finished
        {
            private static void Prefix(GathererUpgrade __instance, bool ___isNavigatingToFuelPump, out bool __state)
            {
                var drone = __instance.drone;
                __state = false;
                if (drone == null || !Collecting(drone) || !Simulation.Runs(SimulationSystem.Equipment)) return;
                if (___isNavigatingToFuelPump && !drone.isPumpingFuel && drone.brain?.CurrentState != "MoveAndExecuteCommand")
                {
                    Interrupt(drone);
                    if (drone.IsUnderPlayerControl && busy(drone)) drone.StopPriorNavigation();
                    return;
                }
                __state = true;
            }

            private static void Postfix(GathererUpgrade __instance, bool __state)
            {
                if (!__state) return;
                var drone = __instance.drone;
                if (drone == null || Collecting(drone) || busy(drone)) return;
                // Other mods own their derived commands and decide when to replay them.
                var pending = queue(drone);
                if (pending.Count > 0 && pending.TrueForAll(c => c?.GetType() == typeof(ExecutedCommand)))
                    drone.ArrivedAtDestination();
            }
        }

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
