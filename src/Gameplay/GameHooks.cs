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
        }

        internal static void Update() => Navigation.Update();

        internal static void Unload()
        {
            DroneDeathPatch.Clear();
            Navigation.Clear();
        }
    }
}
