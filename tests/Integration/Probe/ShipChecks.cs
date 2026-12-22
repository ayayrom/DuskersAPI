using System;
using DuskersAPI;

public sealed partial class Probe
{
    private DroneHandle passenger;
    private RoomHandle arrival;
    private int recovered;
    private LootHandle loose;

    private void ConfigureSystems(DungeonInfo ship)
    {
        Check(Api.Supports("ship-systems"), "ship system hooks");
        var slots = ShipSystems.Slots;
        Log("ship slots " + slots.Length + " mounted " + ShipSystems.Installed.Length + " type " + ship.DisplayName);
        foreach (var item in ShipSystems.Installed)
            if (!item.IsPermanentUpgrade) Ok(ShipSystems.Store(item), "clear loadout");
        var slot = Array.Find(slots, s => s.InstalledUpgrade == null);
        Check(slot != null, "removable slot");
        Ok(ShipSystems.SetSlot(slot, 0.25f, 2, true), "slot failure");
        Check(slot.BrokenState == BrokenStateEnum.Broken && slot.BreakProbability == 25f &&
            slot.NumMissions == 2, "broken slot and native wear percentage");
        Ok(ShipSystems.SetSlot(slot, 0, 0, false), "slot repair");
        Ok(ShipSystems.ScannerRange(52, 126), "scanner range");
        Ok(ShipSystems.Scan(false), "near scan");
        Ok(ShipSystems.Grant(ShipUpgradeType.LongRangeScanner, true), "install scanner");
        Ok(ShipSystems.Scan(true), "far scan");
        var scanner = ShipSystems.Get(ShipUpgradeType.LongRangeScanner);
        Ok(ShipSystems.Store(scanner), "store scanner");
        Check(!ShipSystems.Scan(true).Succeeded && Array.IndexOf(Cargo.Items, scanner) >= 0, "scanner removal");
        Ok(ShipSystems.Install(scanner), "reinstall scanner");
        Ok(ShipSystems.Store(scanner), "free slot");
        Ok(ShipSystems.Grant(ShipUpgradeType.Quarantine, true), "quarantine bypass");
        ship.IsQuarantined = true;
        Check(ShipSystems.CanBypass(ship), "quarantine bypass installed");
        Ok(ShipSystems.Store(ShipSystems.Get(ShipUpgradeType.Quarantine)), "store bypass");
        Check(!ShipSystems.CanBypass(ship), "missing bypass");
        ship.IsQuarantined = false;
        var permanent = scenario.EndsWith("overload") ? ShipUpgradeType.PermOverload :
            scenario.EndsWith("soder") ? ShipUpgradeType.PermSolder :
            scenario.EndsWith("collector") ? ShipUpgradeType.PermCollector : ShipUpgradeType.PermCannon;
        foreach (var type in new[] { ShipUpgradeType.Transporter, ShipUpgradeType.RemotePower, permanent })
            if (!ShipSystems.Working(type)) Ok(ShipSystems.Grant(type, true), "equip " + type);
        Check(!ShipSystems.Grant(ShipUpgradeType.PermDecontaminate, true).Succeeded &&
            ShipSystems.Installed.Length == 3, "multiple fixed systems");
        Log("installed " + ShipSystems.Installed.Length + " native systems");
    }

    private void CheckSystems()
    {
        Ok(ShipSystems.Survey(true), "survey with radiation");
        foreach (var room in World.Rooms)
            if (!room.IsBoardingVessel) Ok(room.Discover(), "map revealed");
        var inlet = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.Inlet != null && !r.Inlet.IsPowered);
        Check(inlet != null, "inlet");
        Ok(inlet.Scan(false), "locate remote inlet");
        Ok(ShipSystems.RemotePower(inlet, true), "remote on");
        Check(inlet.Inlet.IsPowered, "remote connection");
        Ok(ShipSystems.RemotePower(inlet, false), "remote off");
        Log("receivers " + Devices.Receivers.Length + " transporter ready " + ShipSystems.TransportReady);
        var receiver = Array.Find(Devices.Receivers, r => !r.Room.IsBoardingVessel);
        Check(receiver != null, "transporter receiver");
        Ok(receiver.SetReceiver(false), "receiver offline");
        Check(!receiver.Responding, "offline");
        Ok(receiver.SetReceiver(true), "receiver online");
        arrival = receiver.Room;
        passenger = World.Drones[0];
        Log("transport " + passenger.Room.Label + " -> " + arrival.Label + " destinations " + ShipSystems.Destinations.Length);
        Ok(ShipSystems.Transport(passenger, arrival), "transport out");
    }

    private void ReturnByTransporter()
    {
        Check(passenger.Room.InstanceId == arrival.InstanceId, "transport arrival");
        var receiver = Array.Find(Devices.Receivers, r => r.Room.InstanceId == arrival.InstanceId);
        Ok(receiver.SetReceiver(true), "return signal");
        Ok(ShipSystems.Transport(passenger, World.BoardingRoom), "transport home");
    }

    private void CheckWeapons()
    {
        Check(passenger.Room.IsBoardingVessel, "home arrival");
        if (scenario.EndsWith("soder"))
        {
            var door = Array.Find(World.Doors, d => !d.IsAirlock && !d.IsWelded);
            Ok(ShipSystems.Soder(door), "soder");
            Check(door.IsWelded, "soder weld");
            return;
        }
        var target = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.Occupants.Length == 0 &&
            Array.TrueForAll(r.Doors, d => !d.IsAirlock));
        Check(target != null, "safe test target");
        if (scenario.EndsWith("overload"))
        {
            var terminal = Devices.Terminals[0];
            var health = terminal.Health;
            target = terminal.Room;
            Ok(target.Scan(false), "identify electronics");
            Ok(target.SetPower(true), "overload power");
            Ok(ShipSystems.Restock(ShipUpgradeType.PermOverload, 1), "load overload");
            Ok(ShipSystems.Overload(target), "overload target");
            Check(terminal.Health < health && !ShipSystems.Overload(target).Succeeded, "overload damage and empty charge");
        }
        else if (scenario.EndsWith("collector"))
        {
            ShipSystems.Recovering.Subscribe(mod, roll => roll.Chance = 1);
            ShipSystems.Collected.Subscribe(mod, item => recovered++);
            Ok(Loot.Place(target, target.Center, out loose), "loose scrap");
            Ok(target.Impact("impact", 0, 0), "impact");
        }
        else
        {
            Ok(ShipSystems.Restock(ShipUpgradeType.PermCannon, 1), "load cannon");
            Check(!ShipSystems.Cannon(World.BoardingRoom).Succeeded, "protect home room");
            Ok(ShipSystems.Cannon(target), "cannon");
            Check(target.IsPunctured && !ShipSystems.Cannon(target).Succeeded, "destructive impact");
        }
        Log("weapons spent, collector " + ShipSystems.CollectorStatus + " recovered " + recovered);
    }
}
