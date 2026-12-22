using System;
using System.Reflection;
using DuskersAPI;

public sealed partial class Probe
{
    private int tripsStarted, tripsEnded, tripsCancelled, repairDays, tripStart, tripCost;
    private TravelPlan lastTrip;
    private StarSystemInfo firstSystem;
    private DungeonInfo firstTarget;

    private void StartTrip(LocalPlayer player)
    {
        Check(Api.Supports("travel"), "travel hooks");
        GameSaveFile.Save("HNT_DISABLE", true);
        Ok(Cargo.Set(Supply.Reserve, 30), "reserve");
        Ok(Cargo.Set(Supply.Jump, 100), "jump fuel");
        Ok(Travel.Recharge(), "recharge tank");
        Check(!Travel.RequestGate().Succeeded, "gate request away from a gate");
        Travel.Departed.Subscribe(mod, trip => tripsStarted++);
        Travel.Interrupted.Subscribe(mod, trip => tripsCancelled++);
        Travel.Arrived.Subscribe(mod, trip => { lastTrip = trip; tripsEnded++; });
        Travel.Repairing.Subscribe(mod, request => { if (!request.IsCancelled) repairDays += request.Days; });
        firstSystem = player.CurrentStarSystem;
        var routes = Travel.Routes(false, true);
        Check(routes.Length > 0, "reachable ships");
        firstTarget = routes[0].Destination;
        int fuel = player.Inventory.TotalPropulsionFuel;
        tripStart = player.DaysAlive;
        using (Travel.Departing.Subscribe(mod, plan => plan.Cancel("stand by")))
            Check(Travel.Visit(firstTarget).Status == ActionStatus.Cancelled, "cancel local travel");
        Check(player.Inventory.TotalPropulsionFuel == fuel && player.DaysAlive == tripStart &&
            tripsCancelled == 1 && Fleet.History().Length == 0 && !Travel.IsMoving, "cancelled trip charged");
        player.Drones[0].VideoSignalLost = true;
        using (Travel.Repairing.Subscribe(mod, r => r.Cancel("busy"), 100))
            Check(Travel.Repair(1).Status == ActionStatus.Cancelled && player.Drones[0].VideoSignalLost, "cancel repairs");
        tripCost = routes[0].Fuel == 2 ? 1 : 2;
        using (Travel.Departing.Subscribe(mod, plan => plan.Days = tripCost))
            Ok(Travel.Visit(firstTarget), "local travel");
        Log("departed for " + firstTarget.Name + " base cost " + routes[0].Fuel + " override " + tripCost);
    }

    private void CheckLocalTrip(GalaxyMapManager map, LocalPlayer player)
    {
        Check(tripsStarted == 1 && tripsEnded == 1 && player.CurrentDockedDungeon == firstTarget &&
            repairDays == tripCost && !player.Drones[0].VideoSignalLost, "travel and repairs");
        Check(lastTrip.FuelSpent == tripCost && lastTrip.DaysSpent == tripCost && player.DaysAlive - tripStart == tripCost, "propulsion and time");
        var history = Fleet.History(player.Drones[0].InternalID);
        Check(history.Length == 1 && history[0].Kind == FlightKind.Travel && history[0].ShipId == firstTarget.InternalId &&
            history[0].DaysTraveled == tripCost, "trip in fleet history");
        Log("arrived in " + lastTrip.DaysSpent + " days, repairs " + repairDays + " propulsion " + lastTrip.FuelSpent);
        typeof(GalaxyMapManager).GetMethod("SetMapState", BindingFlags.NonPublic | BindingFlags.Instance,
            null, new[] { typeof(GalaxyMapState), typeof(bool) }, null)
            .Invoke(map, new object[] { GalaxyMapState.StarSystems, true });
    }

    private void CheckJump(LocalPlayer player)
    {
        Check(tripsEnded == 2 && lastTrip.IsSystemJump && player.CurrentStarSystem == lastTrip.System &&
            lastTrip.FuelSpent == lastTrip.Fuel && lastTrip.DaysSpent == lastTrip.Days, "system jump");
        Log("arrived at " + lastTrip.System.Name + " jump " + lastTrip.FuelSpent + ", days " + lastTrip.DaysSpent);
        firstSystem.IsStargateVisited = true;
        player.CurrentStarSystem.IsStargateVisited = true;
        Ok(Cargo.Set(Supply.Jump, 0), "empty jump fuel");
        Check(Array.Exists(Travel.Routes(true, true), route => route.System == firstSystem && route.IsGateLink), "gate link");
        Ok(Travel.Jump(firstSystem), "gate return");
    }
}
