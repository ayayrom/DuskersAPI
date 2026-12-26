using System;
using DuskersAPI;

public sealed partial class Probe
{
    private void CheckTransferredMission()
    {
        var inlet = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.Inlet != null && !r.Inlet.IsPowered);
        const CheckpointParts parts = CheckpointParts.Environment | CheckpointParts.Drones | CheckpointParts.Equipment;
        var escort = Array.FindLast(World.Drones, d => d.Native.Upgrades.Exists(u => u != null && u.PoweredUp));
        Check(escort != null, "powered escort equipment");
        var offline = escort.Native.Upgrades.Find(u => u != null && u.PoweredUp);
        float health = escort.Health;
        var original = MissionCheckpoint.Capture(parts);
        if (!receiving)
        {
            Ok(den.SetFlagged(true), "mark room on authority");
            var legacy = MissionCheckpoint.CaptureForPeer(parts, MissionCheckpoint.FormatVersion);
            Check(legacy.DataVersion == 1, "legacy peer needs the original format");
            Exchange("mission-legacy", legacy.ToBytes());
            Ok(inlet.Inlet.SetPower(true), "start grid on authority");
            offline.PowerDown();
            Ok(escort.Disable(), "disable escort on authority");
            Exchange("mission", MissionCheckpoint.Capture(parts).ToBytes());
        }
        else
        {
            var legacy = MissionCheckpoint.FromBytes(Exchange("mission-legacy", null));
            Check(legacy.DataVersion == 1 && legacy.Parts == parts && !den.IsFlagged, "legacy ship state");
            Ok(legacy.Restore(), "restore negotiated legacy frame");
            Check(den.IsFlagged, "legacy room flag");
            Ok(original.Restore(), "reset after legacy frame");
            var data = MissionCheckpoint.FromBytes(Exchange("mission", null));
            Check(data.DataVersion == 2 && data.Parts == parts && !den.IsFlagged, "incoming ship state");
            Ok(data.Restore(), "restore on separate peer");
            Check(den.IsFlagged && den.Native.labelTextObject.color == den.Native.FlaggedRoomColor &&
                inlet.Inlet.IsPowered && inlet.IsPowered && inlet.Sources.Length > 0, "transferred ship state");
            Check(escort.Native.IsDead && escort.Native.IsDisabledButAlive && escort.Native.CanBeTowed &&
                escort.Health == 0, "transferred disabled drone");
            Ok(escort.Revive(health), "revive transferred drone");
            Check(!offline.PoweredUp, "lost remote upgrade power preference");
            Log("checkpoint restored in fresh session");
        }
        Ok(original.Restore(), "restore local grid");
        Check(!den.IsFlagged && !inlet.Inlet.IsPowered && !escort.Native.IsDead && !escort.Native.IsDisabledButAlive &&
            escort.Health == health && !escort.Native.CanBeTowed && offline.PoweredUp, "return to local grid and roster");
    }

    private void CheckFlags()
    {
        Ok(World.ClearRoomFlags(), "clear flags");
        var clean = MissionCheckpoint.Capture(CheckpointParts.Environment);
        var color = den.Native.labelTextObject.color;
        int changes = 0;
        using (World.RoomChanged.Subscribe(mod, change =>
        {
            if (change.Field == RoomField.Flagged && change.Room.InstanceId == den.InstanceId &&
                change.After == change.Room.IsFlagged) changes++;
        }))
        {
            Ok(den.SetFlagged(true), "flag room");
            Ok(den.SetFlagged(true), "repeat flag");
            var flagged = MissionCheckpoint.Capture(CheckpointParts.Environment);
            den.Native.ClearRoomFlag();
            Check(!den.IsFlagged && changes == 2, "flag events");
            Ok(flagged.Restore(), "restore flag");
            Check(den.IsFlagged && den.Native.labelTextObject.color == den.Native.FlaggedRoomColor,
                "flag color missing after restore");
            Ok(clean.Restore(), "restore unflagged room");
            Check(!den.IsFlagged && den.Native.labelTextObject.color == color && changes == 2, "stale flag color or replayed event");
            den.Native.ToggleRoomFlag();
            Ok(World.ClearRoomFlags(), "clear native flag");
            Ok(den.SetFlagged(false), "repeat clear");
            Check(!den.IsFlagged && changes == 4, "native toggle or clear-all events");
        }
    }

    private void CheckCheckpointLimits()
    {
        var clock = MissionCheckpoint.Capture(CheckpointParts.Clock);
        Ok(MissionControl.SetTimer(10000000), "maximum mission time");
        Ok(MissionControl.SetSpeed(100), "maximum speed");
        Check(MissionControl.SetTimer(10000001).Status == ActionStatus.Invalid &&
            MissionControl.SetSpeed(101).Status == ActionStatus.Invalid &&
            MissionControl.Seconds == 10000000 && MissionControl.Speed == 100, "clock limits");
        MissionCheckpoint.Capture(CheckpointParts.Clock).Prepare();
        Ok(clock.Restore(), "reset clock");

        var courier = World.Drones[2];
        var idle = MissionCheckpoint.Capture(CheckpointParts.Routes);
        var stops = new RouteStop[1024];
        for (int i = 0; i < stops.Length; i++) stops[i] = new RouteStop(den);
        Ok(courier.Follow(stops), "maximum length route");
        Array.Resize(ref stops, 1025);
        stops[1024] = new RouteStop(courier.Room);
        Check(courier.Follow(stops).Status == ActionStatus.Invalid &&
            Navigation.QueueFor(courier).Stops.Length == 1024, "oversized route replaced active trip");
        MissionCheckpoint.Capture(CheckpointParts.Routes).Prepare();
        Ok(courier.CancelMovement(), "stop long route");
        Ok(idle.Restore(), "restore pre-route state");
    }
}
