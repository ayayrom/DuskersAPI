using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace DuskersAPI
{
    // Each motion upgrade holds one reference per covered room. Replaying
    // ActivateAbility would spend a charge and rescan a possibly different grid.
    internal static class MotionCheckpoint
    {
        private static readonly FieldInfo covered = StateFields.Field(typeof(AreaSensorUpgrade), "_roomsWeActivated");
        private static readonly FieldInfo blind = StateFields.Field(typeof(AreaSensorUpgrade), "_roomsWeCouldntActivate");
        private static readonly StateFields scan = new StateFields(typeof(AreaSensorUpgrade), "prevPosition", "_wasActiveWhenUndocked");
        private static readonly FieldInfo detected = StateFields.Field(typeof(AreaSensorVisual), "_enemiesDetected");
        private static readonly FieldInfo last = StateFields.Field(typeof(AreaSensorVisual), "lastKnownState");
        private static readonly FieldInfo repaint = StateFields.Field(typeof(AreaSensorVisual), "gameWasPaused");

        internal static void Write(BinaryWriter w, AreaSensorUpgrade sensor)
        {
            scan.Write(w, sensor);
            var rooms = (List<Room>)covered.GetValue(sensor);
            w.Size(rooms.Count, 2049);
            foreach (var room in rooms)
            {
                w.Reference(room, false);
                w.Write(room.AreaSensorVisual.IsSetAsInconcolusive);
                w.Write(room.AreaSensorVisual.EnemiesDetected);
            }
            var unavailable = (List<Room>)blind.GetValue(sensor);
            w.Size(unavailable.Count, 2049);
            foreach (var room in unavailable) w.Reference(room, false);
        }

        internal static void Read(BinaryReader r, AreaSensorUpgrade sensor, List<Action> apply)
        {
            apply.Add(scan.Read(r, sensor));
            var rooms = new Room[r.Number(0, 2049)];
            var uncertain = new bool[rooms.Length];
            var occupied = new bool[rooms.Length];
            for (int i = 0; i < rooms.Length; i++)
            {
                rooms[i] = r.Reference<Room>(false);
                if (rooms[i].AreaSensorVisual == null) throw new InvalidDataException("Missing motion sensor display.");
                uncertain[i] = r.Flag();
                occupied[i] = r.Flag();
            }
            var unavailable = new Room[r.Number(0, 2049)];
            for (int i = 0; i < unavailable.Length; i++) unavailable[i] = r.Reference<Room>(false);
            var active = (List<Room>)covered.GetValue(sensor);
            var missed = (List<Room>)blind.GetValue(sensor);
            bool wasActive = sensor.IsActivated;
            apply.Add(() =>
            {
                bool changed = active.Count != rooms.Length;
                for (int i = 0; i < rooms.Length && !changed; i++)
                    changed = active[i] != rooms[i] || !rooms[i].AreaSensorVisual.IsEnabled ||
                        rooms[i].AreaSensorVisual.IsSetAsInconcolusive != uncertain[i];
                if (changed)
                {
                    foreach (var room in active) if (room != null) room.AreaSensorVisual.Disable();
                    active.Clear();
                    active.AddRange(rooms);
                }
                missed.Clear();
                missed.AddRange(unavailable);
                for (int i = 0; i < rooms.Length; i++)
                {
                    var visual = rooms[i].AreaSensorVisual;
                    if (changed) visual.Enable(uncertain[i]);
                    if (occupied[i] == visual.EnemiesDetected) continue;
                    detected.SetValue(visual, occupied[i]);
                    last.SetValue(visual, uncertain[i] ? 2 : occupied[i] ? 1 : 0);
                    repaint.SetValue(visual, true);
                }
                if (wasActive && !sensor.IsActivated && sensor.drone != null && sensor.drone.motionSensorSound != null)
                    sensor.drone.motionSensorSound.Stop();
            });
        }
    }
}
