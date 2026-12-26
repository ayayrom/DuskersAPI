using System;
using DuskersAPI;

public sealed partial class Probe
{
    private void CheckDevices()
    {
        var terminals = Devices.Terminals;
        var guns = Devices.Defenses;
        Log("devices " + terminals.Length + " terminals " + guns.Length + " guns " + Devices.Receivers.Length + " receivers");
        Check(Api.Supports("devices") && terminals.Length == 1 && guns.Length == 1, "device inventory");
        var terminal = terminals[0];
        var gun = guns[0];
        var duct = Array.Find(World.Rooms, r => r.Vents.Length > 0).Vents[0];
        int outbreaks = 0;
        Enemies.Outbreak.Subscribe(mod, _ => outbreaks++);
        Ok(duct.SetActive(false, 12, true), "park vent");
        var room = terminal.Room;
        Ok(room.SetSensorOutage(true, true), "disable local scanners");
        bool scanned = terminal.WasScanned, seen = terminal.IsKnown;
        var initialFeatures = terminal.Features;
        var initial = MissionCheckpoint.Capture(CheckpointParts.Environment);
        Ok(duct.SetActive(true, 45), "arm vent");
        Ok(duct.Release(1), "one vent release");
        Check(duct.Active && duct.Released == 1 && outbreaks == 1, "vent schedule");
        Check(gun.Room.InstanceId == terminal.Room.InstanceId && !terminal.Survey().Succeeded, "offline terminal");
        int changes = 0;
        Devices.Changed.Subscribe(mod, item => changes++);
        Ok(terminal.Room.SetPower(true), "device power");
        Ok(terminal.Configure(TerminalFeatures.Survey | TerminalFeatures.ShipScan | TerminalFeatures.Defense), "terminal features");
        int configured = changes;
        Ok(terminal.Configure(terminal.Features), "repeat terminal features");
        Check(changes == configured, "redundant terminal notification");
        Ok(terminal.Connect(), "remote interface");
        Check(terminal.Connected && terminal.Powered, "powered connection");
        Ok(terminal.Survey(), "survey");
        Ok(terminal.Scan(out var broken, room), "read offline scanner");
        Check(room.ScannerBroken && room.MotionBroken && broken.Length == 1 && !broken[0].Scanned &&
            terminal.WasScanned == scanned, "local scanner outage ignored");
        Ok(room.SetSensorOutage(false, false), "restore local scanners");
        Ok(terminal.Scan(out var scans), "ship scan");
        Check(scans.Length == 6 && Array.Exists(scans, scan => scan.Room.Native == room.Native && scan.Scanned) &&
            terminal.IsKnown && terminal.WasScanned, "missing local room readings");
        Ok(terminal.ControlDefense(gun, true), "arm defense");
        Check(gun.Armed, "armed");
        var alerted = MissionCheckpoint.FromBytes(MissionCheckpoint.Capture(CheckpointParts.Environment).ToBytes());
        int raised = changes;
        Ok(initial.Restore(), "restore unscanned room");
        Log("restored vent " + duct.Active + " released " + duct.Released + " remaining " + duct.Remaining +
            " scan " + scanned + "/" + terminal.WasScanned + " known " + seen + "/" + terminal.IsKnown);
        Check(!duct.Active && duct.Released == 0 && duct.Remaining == 12 && terminal.WasScanned == scanned &&
            terminal.IsKnown == seen && !gun.Armed && !terminal.Connected && terminal.Features == initialFeatures &&
            room.ScannerBroken && room.MotionBroken,
            "stale vent, discovery or terminal state");
        Ok(alerted.Restore(), "restore scanned room");
        Check(duct.Active && duct.Released == 1 && duct.Remaining == 45 && terminal.WasScanned &&
            terminal.IsKnown && gun.Armed && terminal.Connected && changes == raised && outbreaks == 1 &&
            !room.ScannerBroken && !room.MotionBroken,
            "missing scanned devices or replayed device effects");
        Ok(duct.SetActive(false), "disable vent");
        Ok(terminal.ControlDefense(gun, false), "disarm defense");
        Ok(terminal.Connect(false), "disconnect");
        Check(!terminal.Connected && !terminal.ControlDefense(gun, true).Succeeded, "disconnected defense command");
        Ok(gun.Damage(9999), "disable gun");
        Check(gun.Destroyed && gun.CanRepair && !gun.SetArmed(true).Succeeded, "dead gun");
        Ok(gun.Repair(), "defense repair");
        Check(!gun.Destroyed && gun.Health > 0 && changes >= 5, "repaired defense, events " + changes);
        Log("survey, scan, connection and defense controls passed, " + changes + " device events");
    }
}
