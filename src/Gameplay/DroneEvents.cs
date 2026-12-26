using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed class DroneTransition
    {
        public DroneHandle Drone { get; }
        public RoomHandle From { get; }
        public RoomHandle To { get; }

        internal DroneTransition(Drone drone, Room from, Room to)
        {
            Drone = World.Wrap(drone);
            From = World.Wrap(from);
            To = World.Wrap(to);
        }
    }

    public static partial class World
    {
        public static GameEvent<Change<DroneHandle>> SelectionChanged { get; } =
            new GameEvent<Change<DroneHandle>>("drone.selection");
        public static GameEvent<DroneTransition> DroneMoved { get; } = new GameEvent<DroneTransition>("drone.room");
        public static GameEvent<DroneHandle> DroneArrived { get; } = new GameEvent<DroneHandle>("drone.arrived");
        public static GameEvent<DroneHandle> DroneDown { get; } = new GameEvent<DroneHandle>("drone.down");
        public static GameEvent<DroneHandle> DroneRepaired { get; } = new GameEvent<DroneHandle>("drone.repaired");
        public static GameEvent<DroneHandle> DroneRevived { get; } = new GameEvent<DroneHandle>("drone.revived");
        public static GameEvent<DroneHandle> DroneRecovered { get; } = new GameEvent<DroneHandle>("drone.recovered");
    }

    [HarmonyPatch(typeof(DroneManager), "set_CurrentDrone")]
    internal static class SelectionPatch
    {
        private static void Prefix(DroneManager __instance, out Drone __state) => __state = __instance.CurrentDrone;

        private static void Postfix(DroneManager __instance, Drone __state)
        {
            if (World.SelectionChanged.Count == 0 || !World.IsLoaded || __instance != DroneManager.Instance ||
                __state == __instance.CurrentDrone) return;
            World.SelectionChanged.Raise(new Change<DroneHandle>(World.Wrap(__state), World.Wrap(__instance.CurrentDrone)));
        }
    }

    [HarmonyPatch(typeof(Drone), "set_CurrentRoom")]
    internal static class DroneRoomPatch
    {
        private static void Prefix(Drone __instance, out Room __state) => __state = __instance.CurrentRoom;

        private static void Postfix(Drone __instance, Room __state)
        {
            if (World.DroneMoved.Count == 0 || !World.IsLoaded || __state == __instance.CurrentRoom) return;
            // Salvage is assigned its first room before it joins the manager's lists.
            var fleet = DroneManager.Instance;
            if (!fleet.dronesList.Contains(__instance) && fleet.LootableDronesList?.Contains(__instance) != true) return;
            World.DroneMoved.Raise(new DroneTransition(__instance, __state, __instance.CurrentRoom));
        }
    }

    [HarmonyPatch(typeof(Drone), nameof(Drone.ArrivedAtDestination))]
    internal static class ArrivalPatch
    {
        private static void Postfix(Drone __instance)
        {
            Navigation.Arrived(__instance);
            if (World.DroneArrived.Count > 0 && World.IsLoaded) World.DroneArrived.Raise(World.Wrap(__instance));
        }
    }

    [HarmonyPatch(typeof(Drone), nameof(Drone.Kill), new[] { typeof(bool), typeof(bool) })]
    internal static class DroneDeathPatch
    {
        internal sealed class Appearance
        {
            internal Color Name, Number;
            internal bool MicFault;
            internal readonly HashSet<BaseDroneUpgrade> Unpowered = new HashSet<BaseDroneUpgrade>();
        }

        private static readonly Dictionary<Drone, Appearance> down = new Dictionary<Drone, Appearance>();
        internal static Appearance BeforeDisable(Drone drone) => down.TryGetValue(drone, out var value) ? value : null;
        internal static void Clear() => down.Clear();

        private static TextMesh Number(Drone drone)
        {
            if (drone.OverlayLabelObject == null) return null;
            var label = drone.OverlayLabelObject.transform.Find("DroneNumber");
            return label == null ? null : label.GetComponent<TextMesh>();
        }

        private static void Prefix(Drone __instance, TextMesh ___overlayTextMesh, out bool __state)
        {
            __state = World.IsLoaded && !__instance.IsDead && DroneManager.Instance.dronesList.Contains(__instance);
            if (__state) Remember(__instance, ___overlayTextMesh);
        }

        private static void Remember(Drone drone, TextMesh label)
        {
            var number = Number(drone);
            var appearance = new Appearance
            {
                Name = label == null ? Color.white : label.color,
                Number = number == null ? Color.white : number.color,
                MicFault = drone.isMicGlitching
            };
            if (drone.Upgrades != null)
                foreach (var upgrade in drone.Upgrades)
                    if (upgrade != null && !upgrade.PoweredUp) appearance.Unpowered.Add(upgrade);
            down[drone] = appearance;
        }

        private static void Postfix(Drone __instance, bool __state)
        {
            if (__state && __instance.IsDead && World.DroneDown.Count > 0)
                World.DroneDown.Raise(World.Wrap(__instance));
        }

        internal static void Revive(Drone drone, float health)
        {
            drone.OverrideIsDead(false);
            drone.IsDisabledButAlive = false;
            drone.OverrideCurrentHitpoints(health);
            drone.CanBeTowed = false;
            drone.CanBeFullyRepaired = true;
            // Native ClearStun restores the original materials and spotlight.
            drone.ClearStun();
            Reconnect(drone, true);
        }

        private static TextMesh Label(Drone drone) =>
            AccessTools.Field(typeof(Drone), "overlayTextMesh").GetValue(drone) as TextMesh;

        private static void Reconnect(Drone drone, bool powerUp)
        {
            var upgradeEvent = (DroneUpgradeDelegate)Delegate.CreateDelegate(typeof(DroneUpgradeDelegate),
                drone, AccessTools.Method(typeof(Drone), "OnDroneUpgradeEvent"));
            if (down.TryGetValue(drone, out var appearance))
            {
                var label = Label(drone);
                var number = Number(drone);
                if (label != null) label.color = appearance.Name;
                if (number != null) number.color = appearance.Number;
                if (powerUp) AccessTools.PropertySetter(typeof(Drone), "isMicGlitching").Invoke(drone,
                    new object[] { appearance.MicFault });
                down.Remove(drone);
            }
            foreach (var upgrade in drone.Upgrades)
            {
                if (upgrade == null) continue;
                upgrade.DroneUpgradeEvent -= upgradeEvent;
                upgrade.DroneUpgradeEvent += upgradeEvent;
                // Kill powers down every slot. Preserve an intentional power-off
                // and let PowerUp apply the game's normal broken-item checks.
                if (powerUp && appearance?.Unpowered.Contains(upgrade) != true) upgrade.PowerUp();
            }
            if (DroneManager.Instance.CurrentDrone == drone)
                GameplayManager.Instance.OnDroneSelected(drone.DroneNumber);
        }

        // Reconcile the subscriptions and console context removed by Kill without
        // re-running damage, upgrade commands, audio or gameplay callbacks.
        internal static void RestoreLife(Drone drone, bool wasDead, bool previousMicFault)
        {
            if (drone.IsDead == wasDead) return;
            if (!drone.IsDead) { Reconnect(drone, false); return; }
            var label = Label(drone);
            Remember(drone, label);
            down[drone].MicFault = previousMicFault;
            drone.UnsubscribeFromUpgradesEvents();
            if (ConsoleWindow3.Instance != null) ConsoleWindow3.Instance.RemoveCommandableObject(drone);
            var number = Number(drone);
            if (label != null) label.color = drone.CanBeFullyRepaired ? drone.DisabledNameColor : drone.DeadNameColor;
            if (number != null) number.color = drone.CanBeFullyRepaired ? drone.DisabledNumberColor : drone.DeadNumberColor;
        }
    }
}
