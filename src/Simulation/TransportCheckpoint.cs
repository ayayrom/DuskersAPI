using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ReceiverData = TransporterShipUpgrade.ReceiverData;

namespace DuskersAPI
{
    internal static partial class ShipCheckpoint
    {
        private static readonly StateFields transmitter = new StateFields(typeof(TransporterShipUpgrade),
            "delayBeforeJump", "strengthErraticFactor", "isDeadAir", "timerForceReceiverOnline", "allowedReceiverUses",
            "canJump", "timeTilNextJump", "failSafe", "timerLastAttempt", "CanTransport");
        private static readonly StateFields signal = new StateFields(typeof(ReceiverData),
            "CurrentStrength", "delayUntilEventChange");
        private static readonly FieldInfo signals = StateFields.Field(typeof(TransporterShipUpgrade), "receiverDataList");

        private static void WriteTransporter(BinaryWriter w, TransporterShipUpgrade unit)
        {
            transmitter.Write(w, unit);
            bool pending = (bool)TransportState.Delayed.GetValue(unit);
            w.Write(pending);
            if (pending)
            {
                w.Reference(TransportState.Destination.GetValue(unit), false);
                WriteList(w, (List<Drone>)TransportState.Passengers.GetValue(unit), 128);
            }
            var rows = (List<ReceiverData>)signals.GetValue(unit);
            w.Size(rows.Count, 1024);
            foreach (var row in rows)
            {
                w.Reference(row.receiver, false);
                signal.Write(w, row);
            }
        }

        private static void ReadTransporter(BinaryReader r, TransporterShipUpgrade unit, List<Action> apply)
        {
            apply.Add(transmitter.Read(r, unit));
            bool pending = r.Flag();
            var room = pending ? r.Reference<Room>(false) : null;
            var party = pending ? ReadList<Drone>(r, 128) : null;
            if (pending && (room.boardingVessel || party.Length == 0))
                throw new InvalidDataException("Invalid delayed transport.");
            var roster = (List<Drone>)TransportState.Passengers.GetValue(unit);
            apply.Add(() =>
            {
                TransportState.Delayed.SetValue(unit, pending);
                TransportState.Destination.SetValue(unit, room);
                roster.Clear();
                if (pending) roster.AddRange(party);
            });

            // Native receiver order can differ between separate instances of the same scene.
            var expected = new Dictionary<TransporterReceiver, ReceiverData>();
            bool hasDestination = false;
            foreach (var row in (List<ReceiverData>)signals.GetValue(unit))
            {
                expected.Add(row.receiver, row);
                if (row.receiver.roomLocation == room) hasDestination = true;
            }
            if (pending && !hasDestination) throw new InvalidDataException("Missing destination receiver.");
            int count = r.Number(0, 1024);
            if (count != expected.Count) throw new InvalidDataException("Transporter signal layout mismatch.");
            for (int i = 0; i < count; i++)
            {
                var node = r.Reference<TransporterReceiver>(false);
                if (!expected.TryGetValue(node, out var row)) throw new InvalidDataException("Unknown or duplicate signal.");
                expected.Remove(node);
                apply.Add(signal.Read(r, row));
                apply.Add(() => node.roomLocation.UpdateTransporterReceiver(row.CurrentStrength));
            }
        }
    }
}
