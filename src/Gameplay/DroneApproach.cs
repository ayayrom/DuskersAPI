using System;
using System.Collections.Generic;
using System.Reflection;
using Duskers.DroneStates;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed partial class DroneHandle
    {
        private static readonly FieldInfo approachTarget = StateFields.Field(typeof(StateMoveToAndExecuteCommand), "_targetObject");
        private static readonly FieldInfo approachOrder = StateFields.Field(typeof(StateMoveToAndExecuteCommand), "_commandToExecute");
        private static readonly MethodInfo towTargets = AccessTools.Method(typeof(TowUpgrade), "GetTowableItemsInRange");

        // The native state retains the same command object until arrival. Keep
        // validation attached to that order alone, even if another mod takes over.
        private sealed class ApproachCommand : ExecutedCommand
        {
            internal readonly BaseDroneUpgrade Item;
            internal readonly Func<bool> Valid;

            internal ApproachCommand(BaseDroneUpgrade item, Func<bool> valid, string[] arguments)
                : base(CommandFor(item, arguments)) { Item = item; Valid = valid; }
        }

        // The steering target is not assigned until the first movement tick.
        private static bool Approaching(Drone drone, GameObject target) => target != null &&
            approachTarget.GetValue(drone.brain.StateMoveToAndExecuteCommand) as GameObject == target;

        internal static ExecutedCommand PendingCommand(Drone drone) =>
            approachOrder.GetValue(drone.brain.StateMoveToAndExecuteCommand) as ExecutedCommand;

        private static bool Approach(BaseDroneUpgrade item, GameObject target, Func<bool> valid, params string[] arguments)
        {
            if (!Api.Supports("drone-orders")) return false;
            var drone = item.drone;
            var command = new ApproachCommand(item, valid, arguments);
            item.ExecuteCommand(command, false);
            if (!ReferenceEquals(PendingCommand(drone), command)) return false;
            if (Approaching(drone, target)) return true;
            Stop(drone);
            return false;
        }

        private static bool CancelApproach(BaseDroneUpgrade item)
        {
            if (!(PendingCommand(item.drone) is ApproachCommand pending) || pending.Item != item) return false;
            Stop(item.drone);
            return true;
        }

        private static DungeonTerminal NearestTerminal(Drone drone)
        {
            if (drone.CurrentRoom == null) return null;
            DungeonTerminal nearest = null;
            float distance = float.MaxValue;
            foreach (var node in drone.CurrentRoom.roomItems)
            {
                if (!(node is DungeonTerminal panel) || panel == null || !panel.HasBeenSeen()) continue;
                float next = (panel.transform.position - drone.Position).sqrMagnitude;
                if (next >= distance) continue;
                nearest = panel;
                distance = next;
            }
            return nearest;
        }

        private static string TowName(ITowItem item) => item is IDrone drone ? drone.DroneName : item.TowId;

        private static bool TowMatches(TowUpgrade item, ITowItem target, string name, bool arrived)
        {
            var matches = (List<ITowItem>)towTargets.Invoke(item, new object[] { name });
            return matches.Count == 0 ? !arrived : ReferenceEquals(matches[0], target);
        }

        [HarmonyPatch(typeof(Drone), nameof(Drone.ExecuteCommandAfterState))]
        internal static class ApproachPatch
        {
            private static bool Prefix(Drone __instance, ExecutedCommand __0)
            {
                if (!(__0 is ApproachCommand pending)) return true;
                try
                {
                    var item = pending.Item;
                    if (item.drone == __instance && __instance.Upgrades.Contains(item) && !item.IsBroken &&
                        item.PoweredUp && !item.IsActivated && CanDrive(__instance) == null && pending.Valid()) return true;
                }
                catch (Exception error) { Api.Report(Plugin.PluginId, "drone.approach", error); }
                __instance.StopPriorNavigation();
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(DroneBrain), nameof(DroneBrain.NavigateToObjectAndExecuteCommand))]
    internal static class ApproachRoutePatch
    {
        // A native approach supersedes any queued API route, including a reached
        // leg which would otherwise start its next stop on the following frame.
        private static void Prefix(DroneBrain __instance, ExecutedCommand __1)
        {
            var drone = __instance.ThisDrone;
            Navigation.Cancel(drone);
            if (__1?.Command?.CommandName != "gather" && __1?.Command?.CommandName != "pickup")
                Gathering.Interrupt(drone);
        }
    }
}
