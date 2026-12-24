using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DuskersAPI
{
    // Match the inventory assembled by the campaign or replica before applying
    // transient clocks. A checkpoint cannot manufacture an upgrade or run its action.
    internal static class EquipmentCheckpoint
    {
        private static readonly StateFields drone = new StateFields(typeof(BaseDroneUpgrade),
            "_abilityActivationTimeLeft", "CooldownTimer", "_isActivated", "_poweredUp", "UsedThisMission",
            "TimeInMissionPostErrorMision", "NumMissions", "ErrorMissions", "ErrorTime", "BreakTime", "BreakProbability");
        private static readonly StateFields ship = new StateFields(typeof(BaseShipUpgrade),
            "UsedMissionCount", "DaysTraveled", "DaysTraveledUntilBreaks", "NumMissions", "UsedThisMission", "BreakProbability");
        private static readonly Dictionary<Type, StateFields> special = new Dictionary<Type, StateFields>
        {
            { typeof(TeleporterUpgrade), new StateFields(typeof(TeleporterUpgrade), "canJump", "timeTilNextJump") },
            { typeof(ShieldUpgrade), new StateFields(typeof(ShieldUpgrade), "rechargeDelayTimer") },
            { typeof(StealthUpgrade), new StateFields(typeof(StealthUpgrade), "rechargeDelayTimer", "delayRechargeState") },
            { typeof(SonicUpgrade), new StateFields(typeof(SonicUpgrade), "_delayRechargeState") },
            { typeof(GathererUpgrade), new StateFields(typeof(GathererUpgrade), "timerTilNextFuel", "currentFuelObtained", "currentFuelType") }
        };

        private static bool Turret(BaseUpgrade item) => item is BruteTurretUpgrade || item is SwarmTurretUpgrade;

        private static void WriteItem(BinaryWriter w, BaseUpgrade item)
        {
            w.Write(item != null);
            if (item == null) return;
            w.Label(item.GetType().Name);
            w.Write(item is BaseDroneUpgrade d ? d.Id : ((BaseShipUpgrade)item).Id);
            w.Write((int)item.BrokenState);
            w.Write((int)item.AppliedModifications);
            (item is BaseDroneUpgrade ? drone : ship).Write(w, item);
            if (item is IStorageUpgrade storage) w.Write(storage.Quantity);
            if (item is IPoweredObject power) w.Write(power.CurrentPower);
            if (item is IDamagableObject health && item is IOverrideHitpoints)
            {
                w.Write(health.TotalHitpoints);
                w.Write(health.CurrentHitPoints);
            }
            if (item is IWeapon weapon) { w.Write(weapon.isArmed()); w.Write(weapon.isSaftey()); }
            if (special.TryGetValue(item.GetType(), out var clocks)) clocks.Write(w, item);
            if (Turret(item)) w.Write(Time.time - (float)StateFields.Field(item.GetType(), "lastAttackTime").GetValue(item));
        }

        private static void ReadItem(BinaryReader r, BaseUpgrade item, List<Action> apply)
        {
            if (r.Flag() != (item != null)) throw new InvalidDataException("Equipment slot mismatch.");
            if (item == null) return;
            if (r.Label() != item.GetType().Name || r.ReadInt32() != (item is BaseDroneUpgrade d ? d.Id : ((BaseShipUpgrade)item).Id))
                throw new InvalidDataException("Upgrade identity mismatch.");
            var condition = r.Choice<BrokenStateEnum>();
            var mods = (ModificationStorageIdEnum)r.Number(0, 65535);
            apply.Add(() =>
            {
                if (item.BrokenState != condition) item.OverrideBrokenState(condition);
                if (item.AppliedModifications != mods) item.AppliedModifications = mods;
            });
            apply.Add((item is BaseDroneUpgrade ? drone : ship).Read(r, item));
            if (item is IStorageUpgrade storage)
            {
                int quantity = r.Number(-1, 1000000);
                apply.Add(() => { if (quantity != storage.Quantity) storage.OverrideQuantity(quantity); });
            }
            if (item is IPoweredObject power)
            {
                float charge = r.Real(-1);
                apply.Add(() => { if (charge != power.CurrentPower) power.OverridePower(charge); });
            }
            if (item is IDamagableObject health && item is IOverrideHitpoints change)
            {
                float maximum = r.Real(0, 10000000), hp = r.Real(-10000000, 10000000);
                apply.Add(() =>
                {
                    if (maximum != health.TotalHitpoints) change.OverrideTotalHitpoints(maximum);
                    if (hp != health.CurrentHitPoints) change.OverrideCurrentHitpoints(hp);
                });
            }
            if (item is IWeapon)
            {
                var field = StateFields.Field(item.GetType(), "state");
                bool armed = r.Flag(), safe = r.Flag();
                apply.Add(() => field.SetValue(item, safe ? UpgradeState.SafteyMode : armed ? UpgradeState.Armed : UpgradeState.Disarmed));
            }
            if (special.TryGetValue(item.GetType(), out var clocks)) apply.Add(clocks.Read(r, item));
            if (Turret(item))
            {
                var timestamp = StateFields.Field(item.GetType(), "lastAttackTime");
                float age = r.Real(-10000000, 10000000);
                apply.Add(() => timestamp.SetValue(item, Time.time - age));
            }
        }

        internal static void Write(BinaryWriter w)
        {
            var actors = ActorState.Drones();
            w.Size(actors.Count, 128);
            foreach (var actor in actors)
            {
                w.Reference(actor, false);
                w.Size(actor.Upgrades?.Count ?? 0, 256);
                if (actor.Upgrades != null) foreach (var item in actor.Upgrades) WriteItem(w, item);
            }
            var installed = ShipSystems.Installed;
            w.Size(installed.Length, 256);
            foreach (var item in installed) WriteItem(w, item);
            var items = Equipment.Current?.Items ?? new ModItem[0];
            w.Size(items.Length, 4096);
            foreach (var item in items)
            {
                w.Label(item.Key);
                w.Label(item.Id);
                w.Write(item.HostId);
                w.Write(item.Slot);
                w.Write(item.Charges);
                w.Write(item.Wear);
                w.Write(item.Uses);
                w.Write(item.Remaining);
                w.Write(item.Cooldown);
                w.Write(item.IsArmed);
                w.Write(item.IsPowered);
            }
        }

        internal static void Read(BinaryReader r, List<Action> apply)
        {
            int count = r.Number(0, 128);
            if (count != ActorState.Drones().Count) throw new InvalidDataException("Equipment roster mismatch.");
            var seen = new HashSet<Drone>();
            for (int i = 0; i < count; i++)
            {
                var actor = r.Reference<Drone>(false);
                if (!seen.Add(actor) || r.Number(0, 256) != (actor.Upgrades?.Count ?? 0))
                    throw new InvalidDataException("Drone equipment layout mismatch.");
                if (actor.Upgrades != null) foreach (var item in actor.Upgrades) ReadItem(r, item, apply);
            }
            var installed = ShipSystems.Installed;
            if (r.Number(0, 256) != installed.Length) throw new InvalidDataException("Ship equipment layout mismatch.");
            foreach (var item in installed) ReadItem(r, item, apply);

            var loadout = Equipment.Current;
            int length = r.Number(0, 4096);
            if (length != (loadout?.Items.Length ?? 0)) throw new InvalidDataException("Mod equipment layout mismatch.");
            var keys = new HashSet<string>();
            for (int i = 0; i < length; i++)
            {
                var item = loadout.Find(r.Label());
                if (item == null || !keys.Add(item.Key) || item.Id != r.Label() ||
                    item.HostId != r.ReadInt32() || item.Slot != r.ReadInt32())
                    throw new InvalidDataException("Mod equipment identity mismatch.");
                int charges = r.Number(), uses;
                float wear = r.Real(0, 1);
                uses = r.Number();
                float remaining = r.Real(0, float.MaxValue), cooldown = r.Real(0, float.MaxValue);
                bool armed = r.Flag(), powered = r.Flag();
                apply.Add(() =>
                {
                    var row = item.Row;
                    row.Charges = charges;
                    row.Wear = wear;
                    row.Uses = uses;
                    row.Active = remaining;
                    row.Cooldown = cooldown;
                    row.Armed = armed;
                    row.Powered = powered;
                    loadout.MarkDirty();
                });
            }
        }
    }
}
