using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private DroneHandle prior;
    private DroneInfo priorSnapshot;
    private int arrived;
    private int blocked;
    private int waiting;
    private bool testingBlocked;
    private float routeStart;

    private static void Ok(ActionResult result, string action) =>
        Check(result.Succeeded, action + " failed: " + result);

    private void CheckDrones()
    {
        Check(Api.Supports("drones"), "missing drone hooks");
        var d = World.FindDrone(1);
        var ally = World.FindDrone(2);
        var room = d.Room;
        prior = d;
        priorSnapshot = d.Snapshot();
        Check(World.Resolve(priorSnapshot).Native == d.Native &&
            World.Resolve(room.Snapshot()).Native == room.Native && World.FindRoom(room.Label).IsCurrent, "resolution");
        int selected = 0, changes = 0, down = 0, restored = 0, damage = 0;
        World.SelectionChanged.Subscribe(mod, e => selected++);
        World.DroneMoved.Subscribe(mod, e => { if (e.Drone.Number == d.Number) changes++; });
        World.DroneDown.Subscribe(mod, drone => down++);
        World.DroneRevived.Subscribe(mod, drone => restored++);
        Combat.AfterDamage.Subscribe(mod, hit => { if (ReferenceEquals(hit.Target, d.Native)) damage++; });
        Ok(ally.Select(), "select 2");
        Ok(d.Select(), "select 1");
        Check(selected >= 1 && World.SelectedDrone.Number == 1, "native selection event");
        d.Native.CurrentRoom = null;
        d.Native.CurrentRoom = room.Native;
        Check(changes == 2, "missed same-frame transit");
        string name = d.Name;
        float initial = d.Health;
        Ok(d.Rename("Pilot"), "rename");
        Check(d.Name == "Pilot", "name");
        Ok(d.Rename(name), "restore name");
        Ok(d.Configure(d.MaxHealth, d.Native.OriginalSpeed, d.Slots), "stats");
        Check(!d.Configure(0, -1, 99).Succeeded && !d.Damage(float.NaN).Succeeded, "bad input");
        using (Combat.Resist(mod, hit => ReferenceEquals(hit.Target, d.Native), 1))
        {
            Ok(d.Damage(4), "intercept");
            Check(d.Health == initial, "immunity");
        }
        Ok(d.Damage(4), "damage");
        Check(d.Health < initial && damage == 2, "damage delivery " + d.Health + "/" + initial + " events " + damage);
        Ok(d.Repair(4), "repair");
        Check(Mathf.Approximately(d.Health, initial), "repair failed");
        Ok(d.Turn(5), "turn");
        Ok(d.Move(), "move");
        Ok(d.Brake(), "brake");
        Ok(d.CancelMovement(), "cancel");
        Check(d.IsManual, "control");
        Ok(ally.Disable(), "disable");
        Check(ally.Native.IsDead && down == 1 && !ally.Move().Succeeded, "disable effects");
        Ok(ally.Revive(10), "revive");
        Check(!ally.Native.IsDead && restored == 1 && ally.Health == 10, "revive effects");
        Ok(ally.Repair(ally.MaxHealth), "restore");
        Ok(ally.Select(), "reselect");
        Ok(d.Select(), "return control");
        var roster = MissionCheckpoint.Capture(CheckpointParts.Drones);
        var slot = d.Key;
        Ok(d.SwapNumber(2), "swap");
        Check(World.FindDrone(2).Native == d.Native && World.Drones[0].Native == ally.Native, "number swap");
        Check(MissionEntities.Resolve(slot) == ally.Native, "drone key did not follow slot");
        Log("roster " + d.Native.InternalID + "/" + ally.Native.InternalID + " " +
            d.Native.DroneName + "/" + ally.Native.DroneName);
        bool refused = false;
        try { roster.Prepare(); }
        catch (System.IO.InvalidDataException) { refused = true; }
        Check(refused, "drone-only checkpoint accepted swapped actors");
        Ok(d.SwapNumber(1), "undo swap");
        roster.Prepare();
        Ok(World.SpawnSalvage(World.FindRoom("r2"), true, out var wreck), "salvage spawn");
        Check(wreck.IsSalvage && wreck.Room.Label == "r2", "spawned wreck");
        Ok(wreck.Recover(), "salvage recovery");
        Check(wreck.Room.Native.boardingVessel, "salvage position");
        Ok(wreck.Remove(), "remove salvage");
        Log("Drone selection, transit, damage, repair, salvage and revival passed");
    }

    private void CheckRoutes()
    {
        Check(Api.Supports("navigation"), "navigation hooks unavailable");
        var d = World.FindDrone(1);
        var room = d.Room;
        var next = World.FindRoom("r2");
        int costs = 0;
        using (Navigation.EdgeCost.Subscribe(mod, edge => { costs++; edge.Weight *= 1.1f; }))
        {
            var path = Navigation.Path(room, next, true);
            Check(path.Length > 0 && costs > 0, "path length " + path.Length + " costs " + costs);
        }
        Check(!d.Navigate(room, new Vector2(float.NaN, 1)).Succeeded, "invalid target");
        Ok(d.Navigate(next), "navigate");
        Ok(d.CancelMovement(), "cancel route");
        Ok(d.AvoidObstacles(true), "avoidance");
        World.DroneArrived.Subscribe(mod, actor => { if (actor.InstanceId == d.InstanceId) arrived++; });
        Navigation.Blocked.Subscribe(mod, actor => blocked++);
        Navigation.DoorWait.Subscribe(mod, actor => waiting++);
        routeStart = Time.realtimeSinceStartup;
        Ok(d.Follow(new RouteStop(room, d.Position), new RouteStop(room, d.Position)), "two stops");
    }

    private bool RoutesComplete()
    {
        if (testingBlocked)
        {
            if (blocked == 0 && Time.realtimeSinceStartup - routeStart < 5) return false;
            Check(waiting == 1 && blocked == 1, "door waits " + waiting + " blocked " + blocked +
                " brain " + prior.MovementState);
            Log("Door wait and route timeout passed");
            return true;
        }
        if (arrived < 2 && Time.realtimeSinceStartup - routeStart < 6 && blocked == 0) return false;
        Check(arrived == 2 && blocked == 0, "arrivals " + arrived + ", blocked " + blocked +
            ", drone state " + prior.MovementState + ", control " + prior.IsManual);
        Log("Path costs, cancellation and two arrivals passed");
        var target = World.FindRoom("r2");
        foreach (var corridor in prior.Room.Native.corridors)
            if (corridor.door != null && corridor.door.state == DoorState.Open) corridor.door.close();
        Check(Navigation.Path(prior.Room, target).Length == 0, "expected a closed route");
        testingBlocked = true;
        routeStart = Time.realtimeSinceStartup;
        Ok(prior.Follow(new RouteStop(target, doorTimeout: 0.05f)), "door wait");
        return false;
    }

    private void CheckStale()
    {
        Check(!prior.IsCurrent && prior.Move().Status == ActionStatus.Stale &&
            World.Resolve(priorSnapshot) == null, "stale drone");
    }
}
