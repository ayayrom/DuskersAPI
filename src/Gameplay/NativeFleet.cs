using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    [HarmonyPatch(typeof(BoardingConfigUi), "set_IsVisible")]
    internal static class FleetVisibilityPatch
    {
        private static bool Prefix(bool __0) => NativeActions.EditingFleet.Count == 0 ||
            NativeActions.Allow(new FleetEditRequest(FleetOperation.Visibility) { Visible = __0 });
    }

    [HarmonyPatch(typeof(BoardingConfigUi), "SwapDroneSlots")]
    internal static class FleetSwapPatch
    {
        private static bool Prefix(int __0, int __1) => NativeActions.EditingFleet.Count == 0 ||
            NativeActions.Allow(new FleetEditRequest(FleetOperation.Swap) { Slot = __0 + 1, OtherSlot = __1 + 1 });
    }

    [HarmonyPatch]
    internal static class FleetRenamePatch
    {
        private static MethodBase TargetMethod() => AccessTools.GetDeclaredMethods(typeof(BoardingConfigUi))
            .Find(m => m.Name.StartsWith("<Update>", StringComparison.Ordinal) &&
                m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == typeof(ModalWindowResult));

        private static bool Prefix(ModalWindowResult __0, string __1, int ____currentDroneSlot)
        {
            if (NativeActions.EditingFleet.Count == 0) return true;
            if (NativeActions.Allow(new FleetEditRequest(FleetOperation.Rename)
            {
                Confirmed = __0 == ModalWindowResult.OK,
                Name = __1,
                Slot = ____currentDroneSlot + 1
            })) return true;
            DialogUI.Instance.CloseDialog();
            return false;
        }
    }

    [HarmonyPatch]
    internal static class FleetEquipmentPatch
    {
        private const string Install = "RemoveCurrentItemFromInventoryAndInstall";
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var type in new[] { typeof(BoardingConfigUi), typeof(BoardingConfigShipUpgradeUi) })
            {
                yield return AccessTools.Method(type, Install);
                yield return AccessTools.Method(type, "RemoveCurrentUpgradeAndMoveToInventory");
            }
        }

        private static bool Prefix(object __instance, MethodBase __originalMethod)
        {
            if (NativeActions.EditingFleet.Count == 0) return true;
            var ui = Traverse.Create(__instance);
            bool install = __originalMethod.Name == Install;
            object item = install ? ui.Method("CurInvSlot").GetValue<BoardingConfigInventorySlot>()?.InventoryItem : null;
            if (__instance is BoardingConfigUi)
            {
                var selected = ui.Field("_selectedDrone").GetValue<BoardingConfigSelectedDrone>();
                return NativeActions.Allow(new FleetEditRequest(install ? FleetOperation.Equip : FleetOperation.Unequip)
                {
                    Item = install ? item : selected?.SelectedUpgrade,
                    Slot = selected?.ThisDrone?.DroneNumber ?? 0
                });
            }
            if (!install) item = ui.Field("_shipPanel").GetValue<BoardingConfigShipPanel>()?.SelectedUpgrade;
            return NativeActions.Allow(new FleetEditRequest(install ?
                FleetOperation.InstallShipUpgrade : FleetOperation.RemoveShipUpgrade) { Item = item });
        }
    }

    [HarmonyPatch(typeof(UIModListSimple), "Execute", typeof(bool))]
    internal static class FleetQueuePatch
    {
        private static readonly FieldInfo entries = AccessTools.Field(typeof(UIModCategory), "itemList");

        private static bool Prefix(UIModListSimple __instance, Dictionary<string, UIModCategory> ___categoryDict,
            ref bool __result)
        {
            if (NativeActions.EditingFleet.Count == 0) return true;
            var request = new FleetEditRequest(FleetOperation.ExecuteQueue);
            if (__instance == ModificationUI.Instance?.QueueContainer?.modList && ___categoryDict != null)
            {
                var rows = new List<UIModItem>();
                foreach (var group in ___categoryDict.Values)
                    if (entries.GetValue(group) is List<UIModItem> items) rows.AddRange(items);
                request.Queue = rows.ToArray();
            }
            if (NativeActions.Allow(request)) return true;
            __result = request.Accepted;
            return false;
        }
    }
}
