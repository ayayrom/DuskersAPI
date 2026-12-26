using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    // Format 2 appends to the existing sections. Resolve every endpoint before
    // applying anything. Native PowerUp/PowerDown replay commands, hints and sounds.
    internal static partial class ShipCheckpoint
    {
        private static readonly FieldInfo supplier = StateFields.Field(typeof(DungeonPowerInlet), "poweringDrone");
        private static readonly FieldInfo remoteInlet = StateFields.Field(typeof(RemotePowerShipUpgrade), "previousPowerInlet");
        private static readonly MethodInfo disconnected = AccessTools.Method(typeof(RemotePowerShipUpgrade), "InletPoweredDown");
        private static readonly FieldInfo generatorInlet = StateFields.Field(typeof(GeneratorUpgrade), "_powerInletRoomItem");
        private static readonly FieldInfo terminal = StateFields.Field(typeof(InterfaceUpgrade), "_terminalRoomItem");

        private static void WriteList<T>(BinaryWriter w, List<T> items, int limit) where T : UnityEngine.Object
        {
            w.Size(items.Count, limit);
            foreach (var item in items) w.Reference(item, false);
        }

        private static T[] ReadList<T>(BinaryReader r, int limit) where T : UnityEngine.Object
        {
            var items = new T[r.Number(0, limit)];
            var seen = new HashSet<T>();
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = r.Reference<T>(false);
                if (!seen.Add(items[i])) throw new InvalidDataException("Duplicate " + typeof(T).Name + " in ship state.");
            }
            return items;
        }

        internal static void WriteEnvironment(BinaryWriter w)
        {
            foreach (var handle in World.Rooms)
            {
                var room = handle.Native;
                var inlet = room.PowerInlet;
                w.Reference(inlet, inlet == null);
                if (inlet != null)
                {
                    w.Write(inlet.powered);
                    w.Reference(supplier.GetValue(inlet));
                    WriteList(w, inlet.rooms, 1024);
                }
                WriteList(w, room.currentPowerSourceList, 1024);
            }
            var remote = ShipSystems.Get(ShipUpgradeType.RemotePower);
            w.Reference(remote == null ? null : remoteInlet.GetValue(remote));
            DeviceCheckpoint.Write(w);
        }

        internal static void ReadEnvironment(BinaryReader r, List<Action> apply)
        {
            foreach (var handle in World.Rooms)
            {
                var room = handle.Native;
                var inlet = r.Reference<DungeonPowerInlet>();
                if (inlet != room.PowerInlet) throw new InvalidDataException("Power inlet layout mismatch.");
                if (inlet != null)
                {
                    bool powered = r.Flag();
                    var drone = r.Reference<Drone>();
                    var connections = ReadList<Room>(r, 1024);
                    if (inlet.rooms == null || !powered && drone != null)
                        throw new InvalidDataException("Invalid power inlet state.");
                    apply.Add(() =>
                    {
                        inlet.powered = powered;
                        supplier.SetValue(inlet, drone);
                        inlet.rooms.Clear();
                        inlet.rooms.AddRange(connections);
                    });
                }
                var sources = ReadList<DungeonPowerInlet>(r, 1024);
                if (room.currentPowerSourceList == null) throw new InvalidDataException("Missing power source list.");
                apply.Add(() =>
                {
                    room.currentPowerSourceList.Clear();
                    room.currentPowerSourceList.AddRange(sources);
                });
            }
            ReadRemote(r, apply);
            DeviceCheckpoint.Read(r, apply);
        }

        private static void ReadRemote(BinaryReader r, List<Action> apply)
        {
            var inlet = r.Reference<DungeonPowerInlet>();
            var remote = ShipSystems.Get(ShipUpgradeType.RemotePower) as RemotePowerShipUpgrade;
            if (remote == null)
            {
                if (inlet != null) throw new InvalidDataException("Missing remote power upgrade.");
                return;
            }
            var callback = (DungeonPowerInlet.PowerChange)Delegate.CreateDelegate(
                typeof(DungeonPowerInlet.PowerChange), remote, disconnected);
            apply.Add(() =>
            {
                var old = (DungeonPowerInlet)remoteInlet.GetValue(remote);
                if (old != null) old.poweredDown -= callback;
                remoteInlet.SetValue(remote, inlet);
                if (inlet != null)
                {
                    inlet.poweredDown -= callback;
                    inlet.poweredDown += callback;
                }
            });
        }

        internal static void WriteItem(BinaryWriter w, BaseUpgrade item)
        {
            if (item is GeneratorUpgrade) w.Reference(generatorInlet.GetValue(item));
            if (item is InterfaceUpgrade) w.Reference(terminal.GetValue(item));
            if (item is TransporterShipUpgrade unit) WriteTransporter(w, unit);
        }

        internal static void ReadItem(BinaryReader r, BaseUpgrade item, List<Action> apply)
        {
            if (item is GeneratorUpgrade)
            {
                var inlet = r.Reference<DungeonPowerInlet>();
                apply.Add(() => generatorInlet.SetValue(item, inlet));
            }
            if (item is InterfaceUpgrade)
            {
                var node = r.Reference<DungeonTerminal>();
                apply.Add(() => terminal.SetValue(item, node));
            }
            if (item is TransporterShipUpgrade unit) ReadTransporter(r, unit, apply);
        }
    }
}
