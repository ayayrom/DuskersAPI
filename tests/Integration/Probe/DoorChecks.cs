using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private DoorHandle panel;
    private bool originalPower;
    private int doorEvents;
    private int warnings;
    private float doorStart;

    private void CheckDoors()
    {
        Check(Api.Supports("doors"), "door hooks unavailable");
        World.DoorChanged.Subscribe(mod, change => doorEvents++);
        World.VacuumWarning.Subscribe(mod, door => warnings++);
        int outside = 0;
        foreach (var door in World.Doors)
        {
            if (door.Label.Length == 0 || door.Label.Contains("?")) continue;
            Check(World.FindDoor(door.Label.ToUpperInvariant()) != null, "door lookup " + door.Label);
            if (door.IsAirlock && !door.IsDocked && door.State == DoorState.Closed)
            {
                outside++;
                Check(!door.Open().Succeeded && door.State == DoorState.Closed, "unsafe airlock opened");
                if (door.Health > 0)
                {
                    Ok(door.FailSeal(3, true), "schedule seal failure");
                    Ok(door.CancelSealFailure(), "cancel seal failure");
                }
            }
            if (panel == null && !door.IsAirlock && door.State == DoorState.Closed && !door.IsObstructed &&
                !door.IsDisconnected && !door.ExposesVacuum && door.Health > 1) panel = door;
        }
        if (outside == 0)
        {
            // Training has one docked airlock. Temporarily simulate the disconnected
            // state to exercise preflight checks without exposing any rooms.
            var dock = World.DockedAirlock;
            Check(dock != null && dock.IsDocked, "missing training airlock");
            var bay = BoardingShip.Instance;
            var link = bay.CurrentAirlock;
            if (dock.State == DoorState.Open) dock.Native.close();
            var setter = typeof(BoardingShip).GetProperty("CurrentAirlock").GetSetMethod(true);
            setter.Invoke(bay, new object[] { null });
            try
            {
                Check(dock.ExposesVacuum && !dock.Open().Succeeded, "vacuum preflight");
                Ok(dock.FailSeal(3, true), "seal failure");
                Ok(dock.CancelSealFailure(), "stop failure");
            }
            finally { setter.Invoke(bay, new object[] { link }); }
        }
        Check(warnings > 0 && warnings >= outside, "missing airlock warning");
        Check(panel != null && panel.Rooms.Length == 2, "no internal door");
        originalPower = panel.IsPowered;
        Ok(panel.SetPower(true), "door power");
        Ok(panel.Open(), "open");
        Ok(panel.Close(), "close");
        float health = panel.Health;
        Ok(panel.Damage(1, DamageType.Impact), "door damage");
        Check(panel.Health < health, "ineffective damage");
        Ok(panel.Repair(1), "door repair");
        Check(panel.Health == health, "door health");
        Ok(panel.Weld(), "door weld");
        Check(panel.IsWelded && !panel.Open().Succeeded, "weld was ignored");
        Ok(panel.Repair(panel.MaxHealth), "repair weld");
        Ok(panel.SetPower(true), "restore electricity");
        Ok(panel.MovePartway(0.05f), "partial door");
        Check(panel.IsPartial && panel.State == DoorState.Closed, "partial motion");
        Ok(panel.Stun(0.05f), "stun");
        Check(panel.IsStunned && !panel.Native.open(), "stun ignored");
        doorStart = Time.realtimeSinceStartup;
        Log("Door checks started with " + outside + " unconnected airlocks and " + doorEvents + " changes");
    }

    private bool DoorsComplete()
    {
        if ((panel.IsPartial || panel.IsStunned) && Time.realtimeSinceStartup - doorStart < 3) return false;
        Check(!panel.IsStunned && !panel.IsPartial && doorEvents >= 5, "motion, stun, or door transitions");
        Ok(panel.Disconnect(), "begin disconnect");
        Ok(panel.Reconnect(), "reconnect");
        Ok(panel.SetPower(originalPower), "restore original power");
        Log("Door operations and state changes passed");
        return true;
    }
}
