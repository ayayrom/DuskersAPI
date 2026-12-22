using System;
using DuskersAPI;

public sealed partial class Probe
{
    private void CheckRooms()
    {
        Check(Api.Supports("rooms"), "No room hooks");
        var bay = World.BoardingRoom;
        var room = World.FindRoom("r2");
        Check(bay != null && bay.IsBoardingVessel && bay.Occupants.Length >= 2, "boarding roster");
        Check(room != null && room.IsCurrent && room.Corridors.Length > 0 && room.Adjacent.Length > 0 &&
            World.RoomAt(room.Center).InstanceId == room.InstanceId, "room geometry");
        int powers = 0, scans = 0;
        using (World.RoomChanged.Subscribe(mod, change =>
        {
            if (change.Room.InstanceId != room.InstanceId) return;
            if (change.Field == RoomField.Powered) powers++;
            if (change.Field == RoomField.Scanned) scans++;
        }))
        {
            bool wasPowered = room.IsPowered, wasScanned = room.IsScanned;
            Ok(room.Discover(), "discovery");
            Ok(room.SetExplored(true), "exploration");
            Ok(room.SetPower(!wasPowered), "room power");
            Ok(room.SetPower(!wasPowered), "same power");
            Ok(room.SetPower(wasPowered), "restore power");
            Ok(room.SetSensorOutage(true, false), "scanner outage");
            Check(!room.Scan().Succeeded, "broken scanner");
            Ok(room.SetSensorOutage(false, false), "restore scanner");
            Ok(room.Scan(false), "remote scan");
            Check(room.IsDiscovered && room.IsScanned && room.IsExplored && room.IsOnSchematic,
                "discovery flags");
            Check(powers == 2 && scans == (wasScanned ? 0 : 1), "power events " + powers + " scans " + scans);
        }

        int sources = 0;
        foreach (var source in World.Rooms)
        {
            var inlet = source.Inlet;
            if (inlet == null) continue;
            sources++;
            Check(inlet.IsCurrent && inlet.Room.InstanceId == source.InstanceId, "inlet ownership");
            bool original = inlet.IsPowered;
            Ok(inlet.SetPower(true), "inlet power");
            Check(inlet.IsPowered && inlet.Connections.Length > 0, "inlet connections");
            Ok(inlet.Route(inlet.Connections[0], true), "routing");
            Ok(inlet.SetPower(original), "inlet reset");
        }
        Log("Geometry, power and discovery passed with " + sources + " inlets");
    }
}
