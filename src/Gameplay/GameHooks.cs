using HarmonyLib;

namespace DuskersAPI
{
    internal static class GameHooks
    {
        internal static void Install(Harmony harmony)
        {
            Api.Install(harmony, "drones", typeof(SelectionPatch), typeof(DroneRoomPatch),
                typeof(DroneDeathPatch), typeof(DroneDamagePatch), typeof(ArrivalPatch));
            Api.Install(harmony, "navigation", typeof(DestinationPatch), typeof(EdgeCostPatch),
                typeof(CollisionPatch), typeof(RouteReplacementPatch));
            Api.Install(harmony, "rooms", typeof(RoomPatch));
            Api.Install(harmony, "doors", typeof(DoorEventPatch), typeof(DoorMotionPatch));
            Api.Install(harmony, "signals", typeof(SignalPatch));
            Api.Install(harmony, "cargo", typeof(CargoCapacityPatch), typeof(CargoSupplyPatch),
                typeof(CargoItemPatch), typeof(CollectPatch), typeof(FuelPatch));
            Api.Install(harmony, "mission-control", typeof(ExitCommandPatch), typeof(DeparturePatch),
                typeof(SummaryPatch), typeof(ReturnPatch), typeof(DefeatPatch), typeof(MissionMenuPatch));
            Api.Install(harmony, "equipment", typeof(EquipmentTravelPatch));
        }

        internal static void Load() => MissionControl.Load();
        internal static void Campaign(string id) => Equipment.OnCampaign(id);
        internal static void Stop() => Equipment.Exit();

        internal static void Update()
        {
            Navigation.Update();
            DoorTimers.Update();
            Equipment.Update();
        }

        internal static void Unload()
        {
            MissionControl.Unload();
            Equipment.Exit();
            DroneDeathPatch.Clear();
            Navigation.Clear();
            DoorTimers.Clear();
            DoorEventPatch.Clear();
        }
    }
}
