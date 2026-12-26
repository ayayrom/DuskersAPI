using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private RoomHandle testRoom;
    private int changesSeen, impactsSeen, pulses;
    private HazardTimer pending;
    private bool hazardsReady;

    private void TestHazards()
    {
        Check(Api.Supports("hazards"), "environment hooks");
        Ok(swarm.Remove(), "remove remaining swarm");
        Check(!swarm.IsCurrent, "removed swarm still current");
        testRoom = Array.Find(World.Rooms, room => !room.IsBoardingVessel &&
            Array.TrueForAll(room.Doors, door => door.State == DoorState.Closed) && !room.IsVacuum);
        Check(testRoom != null, "sealed room");
        Hazards.Changed.Subscribe(mod, change => changesSeen++);
        Hazards.Impact.Subscribe(mod, room => impactsSeen++);
        using (Hazards.Radiating.Subscribe(mod, request => request.Cancel("contained")))
            Check(testRoom.Radiate("test").Status == ActionStatus.Cancelled && !testRoom.IsContaminated,
                "stop contamination");
        Ok(testRoom.Impact("integration", 0, 0), "puncture");
        Check(testRoom.IsPunctured && testRoom.IsVacuum && impactsSeen == 1, "loss of pressure");
        Ok(testRoom.SealBreach(true), "seal");
        Check(!testRoom.IsVacuum && !testRoom.IsPunctured, "pressure recovery");
        Ok(testRoom.Radiate("test", 0.5f), "flood");
        Check(testRoom.IsContaminated && testRoom.RadiationContained && testRoom.RadiationFactor == 0.5f,
            "contained source");
        Ok(testRoom.Decontaminate(), "decontamination");
        Hazards.Schedule(mod, "pulse", timer =>
        {
            pulses++;
            if (pulses == 2) timer.Dispose();
        }, 0.05f, interval: 0.05f, cooldown: 0.1f);
        pending = Hazards.Schedule(mod, "pending", timer => pulses++, 3600f);
        var models = Hazards.DebrisModels();
        if (models.Length > 0)
        {
            Ok(Hazards.Debris(testRoom, models[0], testRoom.Center, Vector2.zero, out var piece), "debris");
            Check(piece != null, "debris instance");
            UnityEngine.Object.Destroy(piece);
        }
        Log("pressure restored, native events " + Hazards.NativeEvents.Length + " debris models " + models.Length);
        Ok(MissionControl.SetSpeed(5), "hazard speed");
        Ok(MissionControl.Pause(), "pause hazard clock");
    }

    private bool HazardsComplete()
    {
        if (frames < 15) return false;
        if (frames == 15)
        {
            Check(pulses == 0 && pending.Remaining == 3600, "timer advanced while paused");
            Ok(MissionControl.Resume(), "resume hazard clock");
        }
        if (testRoom.IsContaminated || (testRoom.HazardsNow & RoomHazard.Decontaminating) != 0 || pulses < 2)
        {
            if (frames > 4000) throw new Exception("pending " + testRoom.HazardsNow + " pulses " + pulses);
            return false;
        }
        Check(changesSeen >= 6 && pulses == 2, "hazard changes " + changesSeen + " pulses " + pulses);
        hazardsReady = true;
        Log("decontaminated with " + changesSeen + " changes, timer ran twice");
        return true;
    }
}
