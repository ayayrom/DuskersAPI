using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace DuskersAPI
{
    internal static class GathererCheckpoint
    {
        private static FieldInfo Field(string name) => StateFields.Field(typeof(GathererUpgrade), name);
        private static readonly FieldInfo timer = Field("timerTilNextFuel");
        private static readonly FieldInfo obtained = Field("currentFuelObtained");
        private static readonly FieldInfo kind = Field("currentFuelType");
        private static readonly FieldInfo pump = Field("currentFuelAccess");
        private static readonly FieldInfo propulsion = Field("summaryPFuel");
        private static readonly FieldInfo jump = Field("summaryJFuel");

        // The drone exposes a single pump flag and updates only its first
        // gatherer. Spare gatherers still carry their own collected fuel.
        private static bool Primary(GathererUpgrade item) => item.drone != null &&
            item.drone.GetUpgrade(DroneUpgradeType.Gatherer) == item;

        internal static void Write(BinaryWriter w, GathererUpgrade item, bool extended)
        {
            w.Write((float)timer.GetValue(item));
            w.Write((int)obtained.GetValue(item));
            w.Write((int)kind.GetValue(item));
            if (!extended) return;
            w.Write(item.propulsionFuel);
            w.Write(item.jumpFuel);
            w.Write((int)propulsion.GetValue(item));
            w.Write((int)jump.GetValue(item));
            bool active = item.drone != null && item.drone.isPumpingFuel && Primary(item);
            w.Reference(active ? pump.GetValue(item) : null, !active);
            w.Write(active && item.drone.isGatheringLoot);
        }

        internal static void Read(BinaryReader r, GathererUpgrade item, List<Action> apply, bool extended)
        {
            float delay = r.Real(0, 10000000);
            int count = r.Number(), type = r.Number(-1, 1);
            var drone = item.drone;
            bool primary = Primary(item);
            var source = pump.GetValue(item) as FuelAccess;
            // Format 1 only contains timers. A missing pump cannot be resumed.
            if (!extended && (source == null || !primary || !drone.isPumpingFuel || type == -1)) return;
            apply.Add(() =>
            {
                timer.SetValue(item, delay);
                obtained.SetValue(item, count);
                kind.SetValue(item, type);
            });
            if (!extended) return;
            int fuel = r.Number(0, int.MaxValue), cells = r.Number(0, int.MaxValue);
            int days = r.Number(), jumps = r.Number();
            var target = r.Reference<FuelAccess>();
            bool collect = r.Flag();
            if (target == null ? collect || type != -1 : type == -1 || !primary)
                throw new InvalidDataException("Invalid active fuel source.");
            apply.Add(() =>
            {
                item.propulsionFuel = fuel;
                item.jumpFuel = cells;
                propulsion.SetValue(item, days);
                jump.SetValue(item, jumps);
                pump.SetValue(item, target);
                if (!primary || !drone.isPumpingFuel && target == null) return;
                if (drone.isPumpingFuel && source != null && source != target)
                {
                    source.ActiveColor = source.InactiveColor;
                    source.SetActive();
                    if (drone.fuelGatherSound != null) drone.fuelGatherSound.Stop();
                }
                drone.isPumpingFuel = target != null;
                Gathering.Interrupt(drone);
                if (target == null) return;
                target.ActiveColor = Color.blue;
                target.SetActive();
                if (collect) Gathering.ResumeAfterPump(item);
            });
        }
    }
}
