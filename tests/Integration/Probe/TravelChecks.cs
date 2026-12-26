using System;
using DuskersAPI;

public sealed partial class Probe
{
    private int tripsStarted, tripsEnded, tripsCancelled, repairDays, tripStart, tripCost;
    private TravelPlan lastTrip;
    private StarSystemInfo firstSystem;
    private DungeonInfo firstTarget;
    private DungeonInfo realGate;

    private void Veto(NavigationAction action, Func<ActionResult> attempt)
    {
        int calls = 0;
        using (NativeActions.Navigating.Subscribe(mod, request =>
        {
            if (request.Action != action) return;
            calls++;
            request.Cancel("stand by");
        }))
        {
            var result = attempt();
            Check(calls == 1 && result.Status == ActionStatus.Cancelled && result.Reason == "stand by",
                "ignored " + action + " veto: " + result);
        }
    }

    private void CheckJumpVeto(LocalPlayer player, TravelPlan[] routes)
    {
        var star = routes[0].System;
        var other = Array.Find(routes, r => r.System != star && r.System.galaxyNode != null);
        Check(other != null, "two visible destinations for jump veto");
        int fuel = player.Inventory.JumpFuel, days = player.DaysAlive;
        Ok(Maps.Select(star), "highlight first system");
        Veto(NavigationAction.SelectSystem, () => Maps.Preview(other.System));
        Veto(NavigationAction.SelectSystem, () => Travel.Jump(other.System));
        Veto(NavigationAction.SelectSystem, () => Travel.Jump(star));
        Veto(NavigationAction.TravelToSystem, () => Travel.Jump(star));
        Check(!Travel.IsMoving && Travel.InTransit == null && tripsStarted == 1 && player.DaysAlive == days &&
            player.Inventory.JumpFuel == fuel && Maps.SelectedSystem == star && Maps.CurrentSystem == firstSystem,
            "vetoed jump changed the campaign");
    }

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
        var other = Array.Find(routes, route => route.Destination != firstTarget);
        Check(other != null, "two destinations for travel veto");
        Veto(NavigationAction.SelectShip, () => Travel.Visit(other.Destination));
        Veto(NavigationAction.SelectShip, () => Travel.Visit(firstTarget));
        Veto(NavigationAction.TravelToShip, () => Travel.Visit(firstTarget));
        var docked = player.CurrentDockedDungeon;
        var kind = docked.DungeonType;
        try
        {
            docked.DungeonType = DungeonTypeEnum.Stargate;
            Veto(NavigationAction.SelectShip, Travel.RequestGate);
        }
        finally { docked.DungeonType = kind; }
        Check(!Travel.IsMoving && Travel.InTransit == null && tripsStarted == 0 && player.DaysAlive == tripStart &&
            player.Inventory.TotalPropulsionFuel == fuel && Maps.SelectedShip == firstTarget &&
            player.CurrentDockedDungeon == docked, "vetoed travel changed the campaign");
        player.Drones[0].VideoSignalLost = true;
        using (Travel.Repairing.Subscribe(mod, r => r.Cancel("busy"), 100))
            Check(Travel.Repair(1).Status == ActionStatus.Cancelled && player.Drones[0].VideoSignalLost, "cancel repairs");
        tripCost = routes[0].Fuel == 2 ? 1 : 2;
        bool retargeted = false;
        using (Travel.Repairing.Subscribe(mod, _ =>
        {
            retargeted = Maps.Select(other.Destination).Succeeded || Maps.Select(firstTarget).Succeeded ||
                Maps.SwitchTo(GalaxyMapState.StarSystems).Succeeded || Travel.Repair(1).Succeeded;
            GalaxyMapManager.Instance.SetSelectedDungeon(firstTarget, true);
        }))
        using (Travel.Departing.Subscribe(mod, plan => plan.Days = tripCost))
            Ok(Travel.Visit(firstTarget), "local travel");
        Check(!retargeted, "repair callback redirected a paid trip");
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
        Veto(NavigationAction.SetMapState, () => Maps.SwitchTo(GalaxyMapState.StarSystems));
        Check(Maps.View == GalaxyMapState.Dungeons, "map changed despite veto");
        Ok(Maps.SwitchTo(GalaxyMapState.StarSystems), "open galaxy map");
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

    private void StartGateTrip()
    {
        var system = Array.Find(Maps.Systems, s => s != firstSystem && s.galaxyNode != null && Maps.GateDestination(s) != null);
        Check(system != null, "linked stargate system");
        Ok(Cargo.Set(Supply.Jump, 100), "refill jump fuel");
        Ok(Travel.Jump(system), "jump to linked stargate system");
    }

    private void DockAtGate(LocalPlayer player)
    {
        realGate = Array.Find(Maps.Locations, ship => ship.DungeonType == DungeonTypeEnum.Stargate);
        Check(realGate != null && Maps.GateDestination(realGate.Parent) != null, "generated gate on local map");
        Ok(Cargo.Set(Supply.Reserve, 100), "refill propulsion");
        if (player.CurrentDockedDungeon != realGate) Ok(Travel.Visit(realGate), "fly to gate");
    }

    private void CheckGateTravel(LocalPlayer player)
    {
        int days = player.DaysAlive, fuel = player.Inventory.JumpFuel;
        Check(player.CurrentDockedDungeon == realGate, "dock at real gate");
        Veto(NavigationAction.SelectShip, Travel.RequestGate);
        Veto(NavigationAction.BoardOrTravel, Travel.RequestGate);
        Veto(NavigationAction.ExecuteBoardOrTravel, Travel.RequestGate);
        Veto(NavigationAction.SetMapState, Travel.RequestGate);
        Veto(NavigationAction.BeginTravel, Travel.RequestGate);
        Check(Maps.View == GalaxyMapState.Dungeons && !Maps.Universe.IsInTravelMode &&
            player.DaysAlive == days && player.Inventory.JumpFuel == fuel, "gate veto left travel open");
        Ok(Travel.RequestGate(), "open real gate");
        Check(Maps.Universe.IsInTravelMode && Maps.View == GalaxyMapState.Universe, "gate travel selection");
        Maps.Universe.EndTravelMode(true);
        Check(!Maps.Universe.IsInTravelMode && player.CurrentDockedDungeon == realGate &&
            player.DaysAlive == days && player.Inventory.JumpFuel == fuel, "cancel gate selection");
        Log("real gate opened and dismissed without travel");
    }
}
