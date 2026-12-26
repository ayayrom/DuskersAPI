using System;
using System.IO;
using DuskersAPI;
using HarmonyLib;

public sealed partial class Probe
{
    private DroneHandle passenger, secondPassenger;
    private DroneHandle rescueWreck;
    private float transportPause;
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
            scenario.EndsWith("decontaminate") ? ShipUpgradeType.PermDecontaminate :
            scenario.EndsWith("soder") ? ShipUpgradeType.PermSolder :
            scenario.EndsWith("collector") ? ShipUpgradeType.PermCollector : ShipUpgradeType.PermCannon;
        var utility = scenario.EndsWith("power") ? ShipUpgradeType.PowerManager : ShipUpgradeType.Transporter;
        foreach (var type in new[] { utility, ShipUpgradeType.RemotePower, permanent })
            if (!ShipSystems.Working(type)) Ok(ShipSystems.Grant(type, true), "equip " + type);
        Check(!ShipSystems.Grant(permanent == ShipUpgradeType.PermDecontaminate ?
            ShipUpgradeType.PermCannon : ShipUpgradeType.PermDecontaminate, true).Succeeded &&
            ShipSystems.Installed.Length == 3, "multiple fixed systems");
        Log("installed " + ShipSystems.Installed.Length + " native systems");
    }

    private void CheckSystems()
    {
        Ok(ShipSystems.Survey(true), "survey with radiation");
        foreach (var room in World.Rooms)
            if (!room.IsBoardingVessel) Ok(room.Discover(), "map revealed");
        var inlet = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.Inlet != null &&
            !r.Inlet.IsPowered && (!scenario.EndsWith("power") || r.Inlet.Capacity > 1));
        Check(inlet != null, "inlet");
        Ok(inlet.Scan(false), "locate remote inlet");
        var powerOff = MissionCheckpoint.Capture(CheckpointParts.Environment);
        var previous = AccessTools.Field(typeof(RemotePowerShipUpgrade), "previousPowerInlet");
        var remote = ShipSystems.Get(ShipUpgradeType.RemotePower);
        bool lit = inlet.IsPowered;
        int sources = inlet.Sources.Length;
        Ok(ShipSystems.RemotePower(inlet, true), "remote on");
        Check(inlet.Inlet.IsPowered, "remote connection");
        var powerOn = MissionCheckpoint.FromBytes(MissionCheckpoint.Capture(CheckpointParts.Environment).ToBytes());
        Check(powerOn.DataVersion == 2, "extended power format");
        Ok(powerOff.Restore(), "restore before remote power");
        Check(!inlet.Inlet.IsPowered && inlet.IsPowered == lit && inlet.Sources.Length == sources &&
            previous.GetValue(remote) == null, "stale inlet, room sources or remote controller");
        Ok(powerOn.Restore(), "restore after remote power");
        Check(inlet.Inlet.IsPowered && inlet.IsPowered && inlet.Sources.Length > 0 &&
            ReferenceEquals(previous.GetValue(remote), inlet.Inlet.Native), "lost remote connection");
        Ok(inlet.Inlet.SetPower(false), "external disconnection");
        Check(previous.GetValue(remote) == null, "remote disconnection handler missing after restore");
        Ok(ShipSystems.RemotePower(inlet, true), "reconnect restored inlet");
        if (scenario.EndsWith("power"))
        {
            CheckPowerManager(inlet);
            return;
        }
        Ok(ShipSystems.RemotePower(inlet, false), "remote off");
        Log("receivers " + Devices.Receivers.Length + " transporter ready " + ShipSystems.TransportReady);
        var receiver = Array.Find(Devices.Receivers, r => !r.Room.IsBoardingVessel);
        Check(receiver != null, "transporter receiver");
        Ok(receiver.SetReceiver(true), "initial signal");
        int changes = 0;
        using (Devices.Changed.Subscribe(mod, _ => changes++))
            Ok(receiver.SetReceiver(true), "repeat signal request");
        Check(changes == 0, "repeat signal produced an event");
        var online = MissionCheckpoint.Capture(CheckpointParts.Environment | CheckpointParts.Equipment);
        Ok(receiver.SetReceiver(false), "receiver offline");
        Check(!receiver.Responding, "offline");
        var offline = MissionCheckpoint.Capture(CheckpointParts.Environment);
        var corrupt = online.ToBytes();
        Array.Resize(ref corrupt, corrupt.Length - 1);
        int equipment = 64 + BitConverter.ToInt32(corrupt, 60);
        Buffer.BlockCopy(BitConverter.GetBytes(corrupt.Length - equipment - 4), 0, corrupt, equipment, 4);
        bool rejected = false;
        try { MissionCheckpoint.FromBytes(corrupt).Prepare(); }
        catch (EndOfStreamException) { rejected = true; }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected && !receiver.Responding, "truncated equipment applied the environment");
        Ok(online.Restore(), "restore online receiver");
        Check(receiver.Responding, "receiver stayed offline after restore");
        Ok(offline.Restore(), "restore offline receiver");
        Check(!receiver.Responding, "receiver stayed online after restore");
        Ok(online.Restore(), "receiver online");
        arrival = receiver.Room;
        passenger = World.Drones[0];
        Log("transport " + passenger.Room.Label + " -> " + arrival.Label + " destinations " + ShipSystems.Destinations.Length);
        if (scenario.EndsWith("collector"))
        {
            BeginRescueTransport(receiver);
            return;
        }
        var ready = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        if (scenario.EndsWith("decontaminate"))
        {
            secondPassenger = World.Drones[1];
            Check(!ShipSystems.TransportGroup(arrival, passenger, passenger).Succeeded &&
                passenger.Room.IsBoardingVessel && ShipSystems.TransportReady, "duplicate passenger moved or spent cooldown");
            var label = arrival.Native.Label;
            foreach (string reserved in new[] { "ALL", "Home", "R1" })
            {
                arrival.Native.Label = reserved;
                Check(!ShipSystems.TransportGroup(arrival, passenger).Succeeded && passenger.Room.IsBoardingVessel &&
                    ShipSystems.TransportReady, "reserved transporter label " + reserved);
            }
            arrival.Native.Label = label;
            secondPassenger.Native.isPumpingFuel = true;
            Check(!ShipSystems.TransportGroup(arrival, passenger, secondPassenger).Succeeded &&
                passenger.Room.IsBoardingVessel && ShipSystems.TransportReady, "part of a busy group transported");
            secondPassenger.Native.isPumpingFuel = false;
            Ok(ShipSystems.TransportGroup(arrival, passenger, secondPassenger), "group transport out");
            Check(passenger.Room.Native == arrival.Native && secondPassenger.Room.Native == arrival.Native, "group landing");
            var next = Array.Find(Devices.Receivers, r => !r.Room.IsBoardingVessel && r.Room.Native != arrival.Native);
            Check(next != null, "second remote receiver");
            Ok(ready.Restore(), "charge for onward transport");
            Ok(receiver.SetReceiver(true), "departure signal");
            Ok(next.SetReceiver(true), "arrival signal");
            arrival = next.Room;
            Ok(ShipSystems.TransportGroup(arrival, passenger, secondPassenger), "receiver to receiver");
            Check(passenger.Room.IsBoardingVessel && secondPassenger.Room.IsBoardingVessel && !ShipSystems.TransportReady,
                "missing delayed jump via boarding vessel");
            var pending = MissionCheckpoint.FromBytes(MissionCheckpoint.Capture(CheckpointParts.Equipment).ToBytes());
            Ok(ready.Restore(), "cancel pending jump by restoring ready state");
            Check(ShipSystems.TransportReady && passenger.PendingTransport == null, "transport still pending");
            Ok(pending.Restore(), "resume delayed group jump");
            var unselected = passenger.IsSelected ? secondPassenger : passenger;
            Check(!ShipSystems.TransportReady && passenger.PendingTransport?.Native == arrival.Native &&
                secondPassenger.PendingTransport?.Native == arrival.Native && World.Drones[2].PendingTransport == null &&
                !unselected.Remove().Succeeded, "lost delay or removed a scheduled passenger");
            Ok(MissionControl.Pause(), "pause delayed transport");
            transportPause = UnityEngine.Time.realtimeSinceStartup;
            return;
        }
        Ok(ShipSystems.Transport(passenger, arrival), "transport out");
        Check(!ShipSystems.TransportReady, "transport did not start cooldown");
        var cooldown = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        Ok(ready.Restore(), "restore charged transporter");
        Check(ShipSystems.TransportReady, "transport still cooling after restore");
        Ok(cooldown.Restore(), "restore cooldown");
        Check(!ShipSystems.TransportReady, "lost transporter cooldown");
    }

    private bool WaitForTransport()
    {
        if (transportPause != 0f)
        {
            if (UnityEngine.Time.realtimeSinceStartup - transportPause < 1.5f) return false;
            Check(MissionControl.IsPaused && passenger.Room.IsBoardingVessel && secondPassenger.Room.IsBoardingVessel,
                "transporter jumped during pause");
            Ok(MissionControl.Resume(), "resume delayed transport");
            transportPause = 0;
        }
        return ShipSystems.TransportReady && frames >= 50;
    }

    private void BeginRescueTransport(DeviceHandle receiver)
    {
        passenger = World.Drones[2];
        Ok(World.SpawnSalvage(arrival, true, out rescueWreck), "strand salvage by receiver");
        Check(rescueWreck.Number > 4 && rescueWreck.Native.CanBeTowed && rescueWreck.MovementState == null &&
            !rescueWreck.AvoidObstacles(true).Succeeded && !rescueWreck.CancelMovement().Succeeded,
            "salvage initialization");
        Ok(passenger.Disable(), "disable passenger");
        var ready = MissionCheckpoint.Capture(CheckpointParts.Equipment);
        Ok(ShipSystems.Transport(passenger, arrival), "transport disabled passenger");
        Check(passenger.Room.Native == arrival.Native && passenger.Native.IsDead && !ShipSystems.TransportReady,
            "disabled drone did not reach receiver");
        Ok(ready.Restore(), "ready for rescue");
        Ok(receiver.SetReceiver(true), "rescue signal");
        Check(!ShipSystems.TransportGroup(World.BoardingRoom, passenger, rescueWreck).Succeeded &&
            passenger.Room.Native == arrival.Native && rescueWreck.Room.Native == arrival.Native && ShipSystems.TransportReady,
            "transported a newly spawned drone without a brain");
    }

    private void CheckPowerManager(RoomHandle source)
    {
        var inlet = source.Inlet;
        var other = Array.Find(source.Adjacent, r => r.Inlet != null && !r.IsBoardingVessel);
        var separate = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.Native != source.Native &&
            !Array.Exists(source.Adjacent, a => a.Native == r.Native));
        Check(other != null && separate != null, "test grid");
        int count = inlet.Connections.Length;
        var label = other.Native.Label;
        other.Native.Label = "-" + label;
        Check(!ShipSystems.ReroutePower(source, other).Succeeded && count == inlet.Connections.Length,
            "room label was mistaken for a power command");
        other.Native.Label = label;
        Check(!ShipSystems.ReroutePower(source, separate).Succeeded &&
            !ShipSystems.ReroutePower(source, other, other).Succeeded &&
            !ShipSystems.ReroutePower(source, World.BoardingRoom).Succeeded &&
            inlet.Connections.Length == count, "invalid reroute cleared the grid");
        Ok(ShipSystems.ReroutePower(source, other), "replace grid");
        Check(inlet.PoweredCount == 2 && other.IsPowered, "connected power status");
        Ok(ShipSystems.SetPowerConnection(source, other, false), "drop connection");
        Check(!other.IsPowered && inlet.PoweredCount == 1, "room stayed powered");
        Ok(ShipSystems.SetPowerConnection(source, other, true), "add connection");
        Ok(ShipSystems.SetPowerConnection(source, other, true), "repeat connection");
        Ok(other.Inlet.SetPower(true), "second inlet");
        Check(other.Sources.Length == 2, "shared power sources");
        var shared = MissionCheckpoint.Capture(CheckpointParts.Environment);
        Ok(ShipSystems.SetPowerConnection(source, other, false), "remove shared source");
        Ok(other.Inlet.SetPower(false), "remove last source");
        Check(!other.IsPowered && other.Sources.Length == 0, "room still powered after both sources removed");
        Ok(shared.Restore(), "restore shared power");
        Check(other.IsPowered && other.Inlet.IsPowered && other.Sources.Length == 2 && inlet.PoweredCount == 2,
            "shared power graph lost after restore");
        Ok(ShipSystems.RemotePower(source, false), "turn off first inlet");
        Check(other.IsPowered && other.Sources.Length == 1, "lost power from second inlet");
        Ok(other.Inlet.SetPower(false), "turn off second inlet");
        Log("shared power, capacity " + inlet.Capacity);
    }

    private void ReturnByTransporter()
    {
        Check(passenger.Room.InstanceId == arrival.InstanceId && passenger.PendingTransport == null, "transport arrival");
        var receiver = Array.Find(Devices.Receivers, r => r.Room.InstanceId == arrival.InstanceId);
        Ok(receiver.SetReceiver(true), "return signal");
        if (rescueWreck != null)
        {
            rescueWreck.Native.CanBeTowed = false;
            Check(!ShipSystems.TransportGroup(World.BoardingRoom, passenger, rescueWreck).Succeeded &&
                passenger.Room.Native == arrival.Native && rescueWreck.Room.Native == arrival.Native && ShipSystems.TransportReady,
                "transported only part of a blocked rescue");
            rescueWreck.Native.CanBeTowed = true;
            Ok(ShipSystems.TransportGroup(World.BoardingRoom, passenger, rescueWreck), "retrieve wrecks");
            Check(passenger.Room.IsBoardingVessel && rescueWreck.Room.IsBoardingVessel && rescueWreck.IsSalvage &&
                passenger.Native.IsDead && !ShipSystems.TransportReady, "lost disabled passenger or salvage");
            Log("transported disabled fleet and salvage drones together");
            Ok(passenger.Revive(passenger.MaxHealth), "revive returned drone");
            return;
        }
        if (secondPassenger != null)
        {
            Check(secondPassenger.Room.Native == arrival.Native, "delayed group lost a passenger");
            Ok(ShipSystems.TransportGroup(World.BoardingRoom, passenger, secondPassenger), "transport home together");
            Log("delayed transport restored for two passengers");
        }
        else Ok(ShipSystems.Transport(passenger, World.BoardingRoom), "transport home");
    }

    private void CheckWeapons()
    {
        Check(passenger.Room.IsBoardingVessel && (secondPassenger == null || secondPassenger.Room.IsBoardingVessel), "home arrival");
        if (scenario.EndsWith("soder"))
        {
            var door = Array.Find(World.Doors, d => !d.IsAirlock && !d.IsWelded);
            var other = Array.Find(World.Doors, d => d.Native != door.Native && !d.IsAirlock && !d.IsWelded);
            string name = other.Native.Label;
            other.Native.Label = door.Native.Label;
            var ambiguous = ShipSystems.Soder(other);
            other.Native.Label = name;
            Check(!ambiguous.Succeeded && !door.IsWelded && !other.IsWelded, "ambiguous soder welded a door");
            Ok(ShipSystems.Soder(door), "soder");
            Check(door.IsWelded, "soder weld");
            return;
        }
        var target = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.Occupants.Length == 0 &&
            Array.TrueForAll(r.Doors, d => !d.IsAirlock));
        Check(target != null, "safe test target");
        if (scenario.EndsWith("decontaminate"))
        {
            var type = ShipUpgradeType.PermDecontaminate;
            var store = (IStorageUpgrade)ShipSystems.Get(type);
            Ok(ShipSystems.Restock(type, 2), "load decontaminator");
            Check(!ShipSystems.Decontaminate(target).Succeeded && store.Quantity == 2, "clean room consumed a charge");
            Ok(target.Radiate("probe"), "radiation for treatment");
            var before = MissionCheckpoint.Capture(CheckpointParts.Environment | CheckpointParts.Equipment);
            Ok(ShipSystems.Decontaminate(target), "ship treatment");
            Check(store.Quantity == 1 && (target.HazardsNow & RoomHazard.Decontaminating) != 0 &&
                !ShipSystems.Decontaminate(target).Succeeded && store.Quantity == 1, "repeat treatment consumed a charge");
            Ok(before.Restore(), "restore before treatment");
            Check(store.Quantity == 2 && (target.HazardsNow & RoomHazard.Decontaminating) == 0, "lost treatment charge");
            Ok(target.Decontaminate(), "direct room treatment");
            Check(store.Quantity == 2, "direct override spent charges");
        }
        else if (scenario.EndsWith("overload"))
        {
            var terminal = Devices.Terminals[0];
            var health = terminal.Health;
            target = terminal.Room;
            Ok(target.Scan(false), "identify electronics");
            Ok(target.SetPower(true), "overload power");
            Ok(ShipSystems.Restock(ShipUpgradeType.PermOverload, 1), "load overload");
            var before = MissionCheckpoint.Capture(CheckpointParts.Environment | CheckpointParts.Equipment);
            Ok(terminal.Stun(5), "stun terminal");
            var stunned = MissionCheckpoint.Capture(CheckpointParts.Environment);
            Check(terminal.IsStunned && !terminal.Connect().Succeeded, "stun should block terminal");
            Ok(before.Restore(), "clear terminal stun");
            Check(!terminal.IsStunned && terminal.StunRemaining == 0, "stun persisted after restore");
            Ok(terminal.Connect(), "activate restored terminal");
            Ok(stunned.Restore(), "restore stunned terminal");
            Check(terminal.IsStunned && terminal.StunRemaining == 5 && !terminal.Connected, "terminal stun or access lost");
            Ok(before.Restore(), "prepare overload");
            Ok(ShipSystems.Overload(target), "overload target");
            Check(terminal.Health < health && !ShipSystems.Overload(target).Succeeded, "overload damage and empty charge");
            var after = MissionCheckpoint.Capture(CheckpointParts.Environment | CheckpointParts.Equipment);
            float? damaged = terminal.Health;
            bool destroyed = terminal.Destroyed;
            Ok(before.Restore(), "restore healthy terminal");
            Check(!terminal.Destroyed && terminal.Health == health, "overload damage persisted");
            Ok(terminal.Connect(), "reconnect revived terminal");
            Ok(after.Restore(), "restore overloaded terminal");
            Check(terminal.Health == damaged && terminal.Destroyed == destroyed && !ShipSystems.Overload(target).Succeeded,
                "lost overload damage or charge use");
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
