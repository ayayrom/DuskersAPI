using System;
using DuskersAPI;

public sealed partial class Probe
{
    private int departed, reports;
    private string attempt;

    private void CheckMission()
    {
        attempt = Mission.Id;
        Check(Api.Supports("mission-control") && MissionControl.Preview().MissionId == attempt, "mission controls");
        Ok(MissionControl.Pause(), "pause");
        Check(MissionControl.IsPaused, "paused");
        Ok(MissionControl.Resume(), "resume");
        Check(!MissionControl.IsPaused && !MissionControl.SetSpeed(float.NaN).Succeeded, "speed guard");
        Ok(MissionControl.SetSpeed(2), "speed");
        Ok(MissionControl.SetTimer(12), "time");
        Check(MissionControl.Speed == 2 && MissionControl.Seconds == 12, "clock");
        Ok(Cargo.Add(Supply.Rations, 1), "mission supplies");
        Check(MissionControl.Preview().Change(Supply.Rations) == 1, "mission delta");
        using (MissionControl.ExitRequested.Subscribe(mod, request => request.Cancel("test")))
            Check(MissionControl.Extract().Status == ActionStatus.Cancelled && !DungeonManager.Instance.IsExiting,
                "cancel native extraction");
        MissionControl.Exiting.Subscribe(mod, preview => departed++);
        MissionControl.Completed.Subscribe(mod, final => reports++);
    }

    private void CheckReport()
    {
        var report = MissionControl.Last;
        Log("summary " + report.Outcome + " changes " + report.Changes.Length +
            " propulsion " + report.PropulsionCollected + " jump " + report.JumpCollected +
            " delta " + report.Change(Supply.Jump));
        Check(departed == 1 && reports == 1 && report.MissionId == attempt &&
            report.Outcome == MissionOutcome.Extracted && report.StrandedDroneIds.Length == 0 &&
            report.PropulsionCollected == pumped && report.JumpCollected == pumped &&
            report.Change(Supply.Jump) == pumped && report.Change(Supply.Reserve) == pumped &&
            report.Change(Supply.Rations) == 1 && report.Seconds >= 12 && MissionControl.Speed == 1,
            "extraction summary");
    }
}
