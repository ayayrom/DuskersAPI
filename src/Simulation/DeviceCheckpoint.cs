using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    // Restore fixed equipment by layout key. Invoking PowerUp, TakeDamage or
    // toggleArmed would replay messages, progress and plugin notifications.
    internal static class DeviceCheckpoint
    {
        private static readonly StateFields terminal = DeviceFields(typeof(DungeonTerminal), "accessed", "isPowerFlowing",
            "supportsSurveyCommand", "supportsShipScanCommand", "supportsDefenseCommand");
        private static readonly StateFields defense = DeviceFields(typeof(DungeonDefense),
            "armed", "timer", "firstRot", "rotDirection", "rotCount");
        private static readonly StateFields fuel = DeviceFields(typeof(FuelAccess), "hasBeenAccessedAtLeastOnce");
        private static readonly StateFields inlet = DeviceFields(typeof(DungeonPowerInlet));
        private static readonly FieldInfo model = StateFields.Field(typeof(RoomItem), "droneViewModelDefaultTransform");
        private static readonly FieldInfo original = StateFields.Field(typeof(RoomItem), "baseMtl");
        private static readonly FieldInfo animation = StateFields.Field(typeof(DungeonTerminal), "animatedTexture");
        private static readonly MethodInfo inactive = AccessTools.Method(typeof(RoomItem), "SetInactive");
        private static readonly MethodInfo dead = AccessTools.Method(typeof(RoomItem), "SetDead");

        private static StateFields DeviceFields(Type type, params string[] additional)
        {
            var names = new List<string> { "IsDead", "CurrentHitPoints", "IsStunned", "TimeStunned", "StunPosition" };
            names.AddRange(additional);
            return new StateFields(type, names.ToArray());
        }

        private static readonly StateFields receiver = new StateFields(typeof(TransporterReceiver),
            "_isResponding", "IsOffline", "delayTakeOffline", "delayBringOnline");
        private static readonly StateFields discovery = new StateFields(typeof(RoomItem), "scanned", "WasScanned");
        private static readonly FieldInfo icon = StateFields.Field(typeof(RoomItem), "droneUIObject");

        private static StateFields Schema(RoomItem item)
        {
            if (item is DungeonTerminal) return terminal;
            if (item is DungeonDefense) return defense;
            if (item is DungeonPowerInlet) return inlet;
            if (item is FuelAccess) return fuel;
            if (item is TransporterReceiver) return receiver;
            throw new InvalidDataException("Unsupported fixed device.");
        }

        internal static void Write(BinaryWriter w)
        {
            w.Write(TerminalManager.Instance != null && TerminalManager.Instance.TerminalAccessed);
            var devices = MissionEntities.DeviceLayout();
            w.Size(devices.Count, 4096);
            foreach (var item in devices)
            {
                w.Reference(item, false);
                discovery.Write(w, item);
                var display = (DroneUIObject)icon.GetValue(item);
                w.Write(display != null && display.Visible);
                w.Write(display != null && display.Deactivated);
                if (item is SwamSpawnVent vent)
                {
                    w.Write(vent.benign);
                    w.Write((float)VentHandle.DelayField.GetValue(vent));
                    w.Write((float)VentHandle.TimerField.GetValue(vent));
                    w.Size((int)VentHandle.ReleasedField.GetValue(vent), 20);
                    continue;
                }
                Schema(item).Write(w, item);
                if (item is FuelAccess pump)
                {
                    w.Size(pump.countPropulsionFuel, int.MaxValue);
                    w.Size(pump.countJumpFuel, int.MaxValue);
                }
            }
        }

        internal static void Read(BinaryReader r, List<Action> apply)
        {
            bool accessed = r.Flag();
            bool featuresChanged = false;
            var devices = MissionEntities.DeviceLayout();
            if (r.Number(0, 4096) != devices.Count) throw new InvalidDataException("Device layout mismatch.");
            foreach (var item in devices)
            {
                if (r.Reference<RoomItem>(false) != item) throw new InvalidDataException("Unexpected ship device.");
                ReadDiscovery(r, item, apply);
                if (item is SwamSpawnVent vent)
                {
                    bool benign = r.Flag();
                    float delay = r.Real(0, float.MaxValue), timer = r.Real(0, float.MaxValue);
                    int released = r.Number(0, 20);
                    apply.Add(() =>
                    {
                        vent.benign = benign;
                        VentHandle.DelayField.SetValue(vent, delay);
                        VentHandle.TimerField.SetValue(vent, timer);
                        VentHandle.ReleasedField.SetValue(vent, released);
                    });
                    continue;
                }
                var restore = Schema(item).Read(r, item);
                if (item is TransporterReceiver node)
                {
                    apply.Add(() =>
                    {
                        bool online = node.IsResponding, offline = node.IsOffline;
                        restore();
                        if (online == node.IsResponding && offline == node.IsOffline) return;
                        // Repaint without replaying BringOnline or TakeOffline.
                        bool responding = node.IsResponding;
                        node.IsResponding = responding;
                        node.RefreshIcon();
                    });
                    continue;
                }
                bool destroyed = item.IsDead, powered = item.Powered, active = Active(item);
                bool stunned = ((ICombatTarget)item).IsStunned;
                float health = ((IHasHitpoints)item).CurrentHitPoints;
                apply.Add(() =>
                {
                    var terminal = item as DungeonTerminal;
                    var before = terminal != null ? Devices.FeaturesOf(terminal) : TerminalFeatures.None;
                    restore();
                    if (terminal != null && before != Devices.FeaturesOf(terminal)) featuresChanged = true;
                    if (item.IsDead != destroyed || item.Powered != powered || Active(item) != active ||
                        ((ICombatTarget)item).IsStunned != stunned || ((IHasHitpoints)item).CurrentHitPoints != health)
                        Refresh(item);
                });
                if (item is FuelAccess pump)
                {
                    int propulsion = r.Number(), jump = r.Number();
                    apply.Add(() =>
                    {
                        pump.countPropulsionFuel = propulsion;
                        pump.countJumpFuel = jump;
                    });
                }
            }
            apply.Add(() =>
            {
                if (TerminalManager.Instance != null) TerminalManager.Instance.TerminalAccessed = accessed;
                if (featuresChanged) Devices.RefreshFeatures();
            });
        }

        private static void ReadDiscovery(BinaryReader r, RoomItem item, List<Action> apply)
        {
            // GetRoomItem checks the icon, independently of the room's scan flag.
            // Calling Scanned or MakeVisible here would repeat discovery effects.
            apply.Add(discovery.Read(r, item));
            bool visible = r.Flag(), disabled = r.Flag();
            var display = (DroneUIObject)icon.GetValue(item);
            if (display == null) return;
            apply.Add(() =>
            {
                if (display.Visible == visible && display.Deactivated == disabled) return;
                display.Visible = visible;
                display.Deactivated = disabled;
                display.UpdateCameraView();
            });
        }

        private static bool Active(RoomItem item) =>
            item is DungeonTerminal panel ? panel.isActivated() :
            item is DungeonDefense turret ? turret.armed : item is DungeonPowerInlet source && source.powered;

        private static void Refresh(RoomItem item)
        {
            bool active = !item.IsDead && Active(item);
            var material = (Material)original.GetValue(item);
            if (item is DungeonTerminal panel)
            {
                material = panel.Powered ? panel.PoweredMaterial : panel.UnPoweredMaterial;
                var view = (Transform)model.GetValue(panel);
                if (view != null && view.GetComponent<Renderer>() is Renderer renderer)
                    renderer.material = active ? panel.ActivatedMaterial : material;
                var texture = (MonoBehaviour)animation.GetValue(panel);
                if (texture != null) texture.enabled = active;
            }
            else if (item is DungeonDefense turret)
                material = active ? turret.armedMtl : turret.disarmedMtl;
            else if (item is DungeonPowerInlet source && active && source.ActivatedMaterial != null)
                material = source.ActivatedMaterial;

            if (item.IsDead) dead.Invoke(item, null);
            else
            {
                var health = (IHasHitpoints)item;
                bool damaged = health.CurrentHitPoints < health.TotalHitpoints;
                if (((ICombatTarget)item).IsStunned && item.StunMtl != null) material = item.StunMtl;
                else if (damaged && item.DamageMtl != null) material = item.DamageMtl;
                var icon = item.GetComponent<Renderer>();
                if (icon != null && material != null) icon.material = material;
                if (damaged) item.SetDamaged();
                else if (active) item.SetActive();
                else inactive.Invoke(item, null);
            }
            item.UpdateCameraView();
        }
    }
}
