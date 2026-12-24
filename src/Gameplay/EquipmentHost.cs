using System;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public static partial class Equipment
    {
        private static Loadout active;
        private static string loaded;
        private static bool failed;
        private static float nextFlush;
        public static Loadout Current
        {
            get
            {
                if (!GameThread.IsCurrent || !Api.IsReady) return null;
                Ensure(Campaign.Id);
                return active;
            }
        }

        private static void Ensure(string campaign)
        {
            if (loaded == campaign) return;
            active = null;
            loaded = campaign;
            failed = false;
            if (campaign == null) return;
            try
            {
                var host = new CampaignItems();
                active = new Loadout(host, host.Read());
            }
            catch (Exception error)
            {
                // Keep the original record intact. A partial load must not replace it.
                failed = true;
                Api.Report(Plugin.PluginId, "equipment.load", error);
            }
        }

        public static bool LoadFailed => failed;
        internal static void OnCampaign(string id) => Ensure(id);

        internal static void Update()
        {
            if (active == null || !World.IsLoaded && GalaxyMapManager.Instance == null) return;
            active.Tick(GlobalSettings.IsGamePaused ? 0 : Time.deltaTime);
            if (Time.realtimeSinceStartup < nextFlush) return;
            nextFlush = Time.realtimeSinceStartup + 15f;
            Flush();
        }

        internal static void Flush()
        {
            try { active?.Flush(); }
            catch (Exception error) { Api.Report(Plugin.PluginId, "equipment.save", error); }
        }

        internal static void Exit()
        {
            if (Simulation.Runs(SimulationSystem.Equipment)) active?.Tick(0, true);
            Flush();
        }

        private sealed class CampaignItems : IItemHost
        {
            private const string Key = "items";
            private readonly ModStorage store = ModStorage.Open(Plugin.PluginId, SaveScope.Campaign);
            private readonly System.Random random = new System.Random();
            internal string Read() => store.Read(Key);
            public bool Current => GameThread.IsCurrent && store.IsCurrent;
            public string MissionId => Mission.Id;
            public double Roll() => random.NextDouble();

            public bool CanMount(ItemKind kind, int host, int slot) => Check(kind, host, slot, false);
            public bool Powered(ItemKind kind, int host, int slot) => Check(kind, host, slot, true);

            private static bool Check(ItemKind kind, int host, int slot, bool power)
            {
                var player = GlobalSettings.GameStateIsLoaded ? GlobalSettings.GameState.ThePlayer : null;
                if (slot < 0 || player == null) return false;
                if (kind == ItemKind.DroneUpgrade)
                {
                    if (World.IsLoaded)
                    {
                        foreach (var drone in DroneManager.Instance.dronesList)
                            if (drone != null && drone.InternalID == host)
                                return slot < drone.NumberOfUpgradeSlots &&
                                    (!power || !drone.IsDead && !drone.IsInSpace && drone.CurrentHitPoints > 0);
                    }
                    if (player.Drones != null)
                        foreach (var drone in player.Drones)
                            if (drone != null && drone.InternalID == host)
                                return slot < drone.NumberOfUpgradeSlots &&
                                    (!power || !World.IsLoaded && !drone.IsDead && drone.CurrentHitPoints > 0);
                    return false;
                }
                var ship = player.MyShip;
                return ship != null && ship.InternalId == host &&
                    (kind == ItemKind.ShipUpgrade && slot < ship.ShipUpgradeSlots ||
                     kind == ItemKind.PermanentSystem && slot < Math.Max(1, ship.ShipUpgradeSlots));
            }

            public ActionResult Commit(string payload, int scrapChange)
            {
                if (!Current) return World.Stale();
                if (scrapChange == 0)
                {
                    store.Write(Key, payload);
                    return ActionResult.Success;
                }
                if (!Cargo.Available) return World.Blocked("No campaign cargo.");
                int before = Cargo.Get(Supply.Scrap);
                var result = Cargo.Add(Supply.Scrap, scrapChange);
                if (!result.Succeeded) return result;
                try { store.Write(Key, payload); }
                catch
                {
                    if (Current && Cargo.Native != null) Cargo.Native.Scrap = before;
                    throw;
                }
                return ActionResult.Success;
            }
        }
    }

    [HarmonyPatch(typeof(LocalPlayer), "AddDaysTraveled")]
    internal static class EquipmentTravelPatch
    {
        private static void Postfix(LocalPlayer __instance, int __0)
        {
            if (GameThread.IsCurrent && __0 > 0 && Simulation.Runs(SimulationSystem.Equipment) &&
                GlobalSettings.GameStateIsLoaded && __instance == GlobalSettings.GameState.ThePlayer)
                Equipment.Current?.Travel(__0);
        }
    }
}
