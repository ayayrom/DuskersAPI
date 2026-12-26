using System;
using HarmonyLib;

namespace DuskersAPI
{
    public static partial class Travel
    {
        private static bool processing, repairing;
        // Native code reads the selection again after repair callbacks, when fuel
        // and elapsed days can no longer be rolled back.
        private static object destination;
        internal static bool Resolving => processing || destination != null;
        internal static bool CanSelect(object value) => destination == null ||
            !repairing && ReferenceEquals(destination, value);
        private static ActionResult lastResult, lastRepair;

        internal static bool Before(GalaxyMapManager map, bool system, out TravelPlan plan)
        {
            plan = null;
            var player = Cargo.Player;
            if (player?.CurrentStarSystem == null || player.Inventory == null) return true;
            if (system ? map.SelectedStarSystem == null : map.SelectedDungeon == null || player.CurrentDockedDungeon == null)
                return true;
            if (processing || InTransit != null || IsMoving ||
                !CanSelect(system ? (object)map.SelectedStarSystem : map.SelectedDungeon))
            {
                lastResult = World.Blocked("Travel is already in progress.");
                return false;
            }
            processing = true;
            var target = system ? map.SelectedStarSystem : player.CurrentStarSystem;
            var next = new TravelPlan(player, system ? null : map.SelectedDungeon, target)
            {
                Map = map,
                OriginalDistance = (int)distance.GetValue(map),
                StartDay = player.DaysAlive,
                InitialFuel = system ? player.Inventory.JumpFuel : player.Inventory.TotalPropulsionFuel,
                Participants = Array.ConvertAll(player.Drones.ToArray(), d => d.InternalID)
            };
            Departing.Raise(next);
            if (next.IsCancelled || next.Distance == 0 || !next.Reachable ||
                (system ? next.System != map.SelectedStarSystem : next.Destination != map.SelectedDungeon))
            {
                lastResult = next.IsCancelled ? ActionResult.Reject(next.Reason, ActionStatus.Cancelled) :
                    World.Blocked("Destination changed, invalid distance or insufficient fuel.");
                next.Cancel(lastResult.Reason);
                Interrupted.Raise(next);
                processing = false;
                return false;
            }
            destination = (object)next.Destination ?? next.System;
            distance.SetValue(map, next.Days);
            plan = next;
            return true;
        }

        private static bool AtDestination(TravelPlan plan, LocalPlayer player) => player != null &&
            (plan.IsSystemJump ? player.CurrentStarSystem == plan.System : player.CurrentDockedDungeon == plan.Destination);

        internal static void After(TravelPlan plan)
        {
            if (plan == null) return;
            destination = null;
            try
            {
                var player = Cargo.Player;
                if (player == null || !AtDestination(plan, player) && !IsMoving)
                {
                    if (plan.Map != null) distance.SetValue(plan.Map, plan.OriginalDistance);
                    plan.Cancel("Travel was rejected or awaits player confirmation.");
                    lastResult = World.Blocked(plan.Reason);
                    Interrupted.Raise(plan);
                    return;
                }
                plan.DaysSpent = player.DaysAlive - plan.StartDay;
                plan.FuelSpent = plan.InitialFuel - (plan.IsSystemJump ? player.Inventory.JumpFuel : player.Inventory.TotalPropulsionFuel);
                InTransit = plan;
                lastResult = ActionResult.Success;
                Departed.Raise(plan);
                Update();
            }
            finally { processing = false; }
        }

        internal static void Update()
        {
            var travel = InTransit;
            if (travel == null) return;
            if (travel.Map != null && travel.Map == GalaxyMapManager.Instance && IsMoving) return;
            InTransit = null;
            if (travel.Map == null || travel.Map != GalaxyMapManager.Instance || !AtDestination(travel, Cargo.Player))
            {
                travel.Cancel("The route was interrupted before arrival.");
                Interrupted.Raise(travel);
                return;
            }
            Fleet.Record(travel.Participants, null, travel.DaysSpent, travel.Destination, travel.System);
            Arrived.Raise(travel);
        }

        internal static bool Repairs(ref int days)
        {
            // Even re-selecting the same destination overwrites the price
            // approved by Departing. Native travel reads that field after repairs.
            if (repairing) return false;
            var request = new FleetRepair(days);
            repairing = true;
            try { Repairing.Raise(request); }
            finally { repairing = false; }
            if (request.IsCancelled || request.Days < 0 || request.Days > 3650)
            {
                lastRepair = request.IsCancelled ? ActionResult.Reject(request.Reason, ActionStatus.Cancelled) :
                    ActionResult.Reject("Repair duration out of range.");
                return false;
            }
            days = request.Days;
            lastRepair = ActionResult.Success;
            return true;
        }

        internal static void Abort()
        {
            destination = null;
            processing = false;
            if (InTransit == null) return;
            var plan = InTransit;
            InTransit = null;
            plan.Cancel("Campaign ended during travel.");
            Interrupted.Raise(plan);
        }
    }

    [HarmonyPatch(typeof(GalaxyMapManager), "TravelToDungeon", new[] { typeof(bool) })]
    internal static class VisitPatch
    {
        private static bool Prefix(GalaxyMapManager __instance, bool __runOriginal, out TravelPlan __state)
        {
            __state = null;
            return __runOriginal && Travel.Before(__instance, false, out __state);
        }
        private static void Postfix(TravelPlan __state) => Travel.After(__state);
        private static void Finalizer(Exception __exception) { if (__exception != null) Travel.Abort(); }
    }

    [HarmonyPatch(typeof(GalaxyMapManager), "TravelToStarSystem")]
    internal static class JumpPatch
    {
        private static bool Prefix(GalaxyMapManager __instance, bool __runOriginal, out TravelPlan __state)
        {
            __state = null;
            return __runOriginal && Travel.Before(__instance, true, out __state);
        }
        private static void Postfix(TravelPlan __state) => Travel.After(__state);
        private static void Finalizer(Exception __exception) { if (__exception != null) Travel.Abort(); }
    }

    [HarmonyPatch(typeof(GalaxyMapManager), "RepairDronesWithThePassageOfTime")]
    internal static class FleetRepairPatch
    {
        private static bool Prefix(ref int __0) => Travel.Repairs(ref __0);
    }
}
