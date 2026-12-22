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
        Check(gun.Room.InstanceId == terminal.Room.InstanceId && !terminal.Survey().Succeeded, "offline terminal");
        int changes = 0;
        Devices.Changed.Subscribe(mod, item => changes++);
        Ok(terminal.Room.SetPower(true), "device power");
        Ok(terminal.Configure(TerminalFeatures.Survey | TerminalFeatures.ShipScan | TerminalFeatures.Defense), "terminal features");
        Ok(terminal.Connect(), "remote interface");
        Check(terminal.Connected && terminal.Powered, "powered connection");
        Ok(terminal.Survey(), "survey");
        Ok(terminal.Scan(out var scans), "ship scan");
        Check(scans.Length == 6 && Array.Exists(scans, scan => scan.Scanned), "room readings");
        Ok(terminal.ControlDefense(gun, true), "arm defense");
        Check(gun.Armed, "armed");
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
