using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace DuskersAPI
{
    // The ability flag, the carrier and the object being towed all own part
    // of the link. Restore them together without playing native latch sounds.
    internal static class TowCheckpoint
    {
        private static readonly FieldInfo carried = StateFields.Field(typeof(Drone), "ItemBeingTowed");
        private static readonly FieldInfo target = StateFields.Field(typeof(TowUpgrade), "_itemBeingTowed");
        private static readonly FieldInfo active = StateFields.Field(typeof(BaseDroneUpgrade), "_isActivated");
        private static readonly FieldInfo blink = StateFields.Field(typeof(TowUpgrade), "_visualToggleTimer");

        internal static void Write(BinaryWriter w, List<Drone> actors)
        {
            int count = 0;
            foreach (var actor in actors) if (actor.ItemBeingTowed != null) count++;
            w.Size(count, actors.Count);
            foreach (var carrier in actors)
            {
                var item = carrier.ItemBeingTowed;
                if (item == null) continue;
                int slot = carrier.Upgrades.FindIndex(u => u is TowUpgrade && ReferenceEquals(target.GetValue(u), item));
                if (slot < 0) throw new InvalidOperationException("Tow attachment has no matching upgrade.");
                w.Reference(carrier, false);
                w.Write(slot);
                w.Reference(item, false);
                w.Write((float)blink.GetValue(carrier.Upgrades[slot]));
                if (item is ShipUpgradeInGameObject unit)
                {
                    w.Write(unit.ThisUpgrade.Id);
                    w.Write((int)unit.ThisUpgrade.UpgradeType);
                    w.Reference(unit.roomLocation);
                    w.Vector(unit.transform.position);
                    w.Vector(unit.transform.eulerAngles);
                }
            }
        }

        internal static void Read(BinaryReader r, HashSet<Drone> actors, List<Action> apply)
        {
            int count = r.Number(0, actors.Count);
            var used = new HashSet<ITowItem>();
            var unchanged = new HashSet<Drone>();
            // Release old endpoints first. A target may switch carriers in this frame.
            apply.Add(() =>
            {
                foreach (var drone in actors)
                {
                    if (unchanged.Contains(drone)) continue;
                    if (drone.ItemBeingTowed is UnityEngine.Object old && old != null)
                    {
                        drone.ItemBeingTowed.IsBeingTowed = false;
                        drone.ItemBeingTowed.CanBeTowed = !(old is Drone released) || released.IsDead && released.CanBeFullyRepaired;
                        if (drone.towMoveSound != null) drone.towMoveSound.Stop();
                    }
                    carried.SetValue(drone, null);
                    if (drone.Upgrades == null) continue;
                    foreach (var item in drone.Upgrades)
                        if (item is TowUpgrade tow)
                        {
                            target.SetValue(tow, null);
                            active.SetValue(tow, false);
                        }
                }
            });
            for (int i = 0; i < count; i++)
            {
                var carrier = r.Reference<Drone>(false);
                int slot = r.Number(0, 255);
                var item = r.Reference<ITowItem>(false);
                float remaining = r.Real(0, 1);
                if (!actors.Contains(carrier) || carrier.Upgrades == null || slot >= carrier.Upgrades.Count ||
                    !(carrier.Upgrades[slot] is TowUpgrade tow) || !used.Add(carrier) || !used.Add(item))
                    throw new InvalidDataException("Invalid or duplicate tow attachment.");
                if (item is ShipUpgradeInGameObject unit)
                {
                    if (unit.ThisUpgrade == null || r.ReadInt32() != unit.ThisUpgrade.Id ||
                        r.ReadInt32() != (int)unit.ThisUpgrade.UpgradeType)
                        throw new InvalidDataException("Towed upgrade mismatch.");
                    var room = r.Reference<Room>();
                    var position = r.Vector();
                    var rotation = r.Vector();
                    apply.Add(() =>
                    {
                        unit.roomLocation = room;
                        unit.transform.position = position;
                        unit.transform.eulerAngles = rotation;
                    });
                }
                else if (!(item is Drone other) || !actors.Contains(other))
                    throw new InvalidDataException("Missing towed drone.");
                if (ReferenceEquals(carrier.ItemBeingTowed, item) && ReferenceEquals(target.GetValue(tow), item))
                    unchanged.Add(carrier);
                apply.Add(() =>
                {
                    carried.SetValue(carrier, item);
                    target.SetValue(tow, item);
                    active.SetValue(tow, true);
                    blink.SetValue(tow, remaining);
                    item.IsBeingTowed = true;
                    item.CanBeTowed = false;
                });
            }
        }
    }
}
