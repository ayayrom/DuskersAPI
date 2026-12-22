using System;
using DuskersAPI;

public sealed partial class Probe
{
    private int deployedId, reserveId, deployments;
    private Deployment deployment;
    private RoomHandle startRoom;

    private void CheckSurvey(DungeonInfo ship)
    {
        Check(Api.Supports("derelicts") && Boarding.Target == ship, "docked ship");
        var report = Derelicts.Inspect(ship);
        Log("survey " + report.Design + " " + report.Class + " age " + report.Age + " hull " + report.Hull +
            " infestations " + report.InfestationTypes + " scrap " + report.MinimumScrap + "-" + report.MaximumScrap);
        Check(!Derelicts.Configure(ship, age: -2).Succeeded && !Derelicts.Configure(ship, "").Succeeded, "invalid changes");
        Ok(Derelicts.Configure(ship, "Pilot", 216, HullIntegrity.Medium, true), "quarantine");
        Check(!Boarding.Open().Succeeded && !Boarding.Preparing, "missing bypass");
        Ok(Derelicts.Configure(ship, quarantined: false), "lift quarantine");
        Check(Derelicts.Inspect(ship).HasEquipment && ship.Age == 216 && ship.Name == "Pilot", "restored boarding");
    }

    private void CheckRoster(LocalPlayer player)
    {
        Check(Boarding.Preparing && Boarding.Roster.Length == 3, "boarding configuration");
        var first = Boarding.Roster[0];
        var second = Boarding.Roster[1];
        var reserve = Boarding.Roster[2];
        deployedId = second.InternalID;
        reserveId = reserve.InternalID;
        Check(!Boarding.Assign(first, 8).Succeeded, "invalid slot");
        Ok(Boarding.Assign(second, 1), "swap drone slots");
        Ok(Boarding.Assign(reserve, 5), "select reserve");
        Check(first.DroneNumber == 2 && second.DroneNumber == 1 && Boarding.Roster.Length == 2, "roster");
        Ok(DroneAbilities.Grant(DroneUpgradeType.AreaSensor, out var sensor), "motion gear");
        Ok(Cargo.Equip(second, 1, sensor), "equip motion");
        using (Boarding.Checking.Subscribe(mod, request => request.Cancel("Hold")))
            Check(Boarding.Ready(true).Status == ActionStatus.Cancelled && Boarding.Preparing, "veto");
        Boarding.Checking.Subscribe(mod, request =>
        {
            if (request.Roster.Length == 2) request.Warn("Only two drones.");
        });
        Check(Boarding.Ready().Reason == "Only two drones." && Boarding.Preparing, "warning before boarding");
        Boarding.Deploying.Subscribe(mod, initial =>
        {
            deployment = initial;
            startRoom = Array.Find(World.Rooms, room => !room.IsBoardingVessel);
            Ok(initial.Place(World.FindDroneById(deployedId), startRoom, 90), "initial deployment");
            deployments++;
        });
        Ok(Boarding.Ready(true), "acknowledge and depart");
    }

    private void CheckDeployment()
    {
        var scout = World.FindDroneById(deployedId);
        Log("deployments " + deployments + " room " + scout?.Room?.Label + " expected " + startRoom?.Label);
        Check(deployments == 1 && scout.Number == 1 && scout.Room.Native == startRoom.Native, "placed drone");
        Check(scout.Upgrade(DroneUpgradeType.AreaSensor) != null && World.FindDroneById(reserveId) == null, "loadout");
        Check(deployment.Place(scout, World.BoardingRoom).Status == ActionStatus.Stale, "closed deployment");
    }
}
