using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    [HarmonyPatch(typeof(Inventory), "InitialRefresh")]
    internal static class CargoCapacityPatch
    {
        private static void Postfix(Inventory __instance) => Cargo.Restore(__instance);
    }

    [HarmonyPatch(typeof(Inventory), "UpdateItemCopy")]
    internal static class CargoItemPatch
    {
        private static void Postfix(Inventory __instance)
        {
            if (GameThread.IsCurrent && Cargo.Changed.Count > 0) Cargo.Changed.Raise(new CargoChange(__instance));
        }
    }

    [HarmonyPatch]
    internal static class CargoSupplyPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string name in new[] { "Scrap", "PropulsionFuelCharge", "PropulsionFuelReserve", "JumpFuel" })
                yield return AccessTools.PropertySetter(typeof(Inventory), name);
        }

        private static void Prefix(Inventory __instance, MethodBase __originalMethod, out CargoChange __state, int __0)
        {
            __state = null;
            if (!GameThread.IsCurrent || Cargo.Changed.Count == 0 || UniverseSaveFile.Instance == null) return;
            Supply type;
            switch (__originalMethod.Name)
            {
                case "set_Scrap": type = Supply.Scrap; break;
                case "set_PropulsionFuelCharge": type = Supply.Propulsion; break;
                case "set_PropulsionFuelReserve": type = Supply.Reserve; break;
                default: type = Supply.Jump; break;
            }
            int old = Cargo.Read(__instance, type);
            if (old != __0) __state = new CargoChange(__instance, type, old, __0);
        }

        private static void Postfix(CargoChange __state)
        {
            if (__state != null) Cargo.Changed.Raise(__state);
        }
    }

    [HarmonyPatch(typeof(LootItem), "Collect")]
    internal static class CollectPatch
    {
        private static void Prefix(LootItem __instance, out bool __state) => __state = __instance.collected;
        private static void Postfix(LootItem __instance, bool __state)
        {
            if (!__state && __instance.collected) Cargo.Collected.Raise(__instance);
        }
    }

    [HarmonyPatch]
    internal static class FuelPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.PropertySetter(typeof(GathererUpgrade), "propulsionFuel");
            yield return AccessTools.PropertySetter(typeof(GathererUpgrade), "jumpFuel");
        }

        private static void Prefix(GathererUpgrade __instance, out long __state) =>
            __state = (long)__instance.propulsionFuel + __instance.jumpFuel;

        private static void Postfix(GathererUpgrade __instance, long __state)
        {
            if ((long)__instance.propulsionFuel + __instance.jumpFuel > __state) Cargo.FuelCollected.Raise(__instance);
        }
    }
}
