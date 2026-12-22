using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    [HarmonyPatch(typeof(GalaxyMapManager), "FillTradingPostInventory")]
    internal static class StockPatch
    {
        private static void Postfix(TradingPostInfo __0) => Trading.Stocked.Raise(__0);
    }

    [HarmonyPatch(typeof(TradeUI), "Update")]
    internal static class TradePanelPatch
    {
        private static readonly FieldInfo selected = AccessTools.Field(typeof(TradeUI), "selectedList");
        private static readonly FieldInfo trader = AccessTools.Field(typeof(TradeUI), "visibleListTrader");
        private static readonly FieldInfo player = AccessTools.Field(typeof(TradeUI), "visibleListPlayer");

        internal sealed class Receipt
        {
            internal TradeRequest Request;
            internal TradeGoods Goods;
            internal int Before;
        }

        private static bool Prefix(TradeUI __instance, out Receipt __state)
        {
            __state = null;
            if (Trading.Requested.Count == 0 && Trading.Completed.Count == 0 ||
                !Input.GetKeyDown(KeyCode.Return) && !Input.GetKeyDown(KeyCode.KeypadEnter) ||
                Input.GetKeyDown(KeyCode.Escape) || DialogUI.Instance == null || DialogUI.Instance.IsShowing)
                return true;
            return Begin(__instance, out __state);
        }

        internal static bool Begin(TradeUI ui, out Receipt state)
        {
            state = null;
            var merchant = Trading.Current;
            if (merchant == null || GalaxyMapManager.Instance.SelectedDungeon != merchant) return true;
            var list = selected.GetValue(ui) as IUIList;
            if (list == null) return true;
            bool buying = list == trader.GetValue(ui);
            if (!buying && list != player.GetValue(ui)) return true;
            var row = list.GetHighlightedItem();
            if (row == null || !row.IsActive) return true;
            TradeGoods goods;
            var item = row.InventoryItem is ExpandedInventoryItem expanded ? expanded.RealItem : row.InventoryItem;
            if (item is BaseDroneUpgrade || item is BaseShipUpgrade ship && !ship.IsPermanentUpgrade)
                goods = new TradeGoods(item);
            else if (row is UIPFuelModItem) goods = new TradeGoods(Supply.Reserve, 1);
            else if (row is UIJFuelModItem) goods = new TradeGoods(Supply.Jump, 1);
            else return true;
            // The panel quotes its own prices. Preserve what the player saw.
            var offer = new TradePrice(goods, buying).Offer();
            if (offer == null) return true;
            var request = new TradeRequest(merchant, offer, panel: true);
            Trading.Requested.Raise(request);
            if (request.IsCancelled || Trading.Current != merchant || !ui.IsShowing)
            {
                if (CommonAudioHelper.Instance != null) CommonAudioHelper.Instance.PlayErrorSound();
                return false;
            }
            state = new Receipt { Request = request, Goods = goods, Before = goods.Count(Cargo.Native) };
            return true;
        }

        private static void Postfix(Receipt __state)
        {
            if (__state == null || Trading.Current != __state.Request.Merchant) return;
            int delta = __state.Request.Offer.Receive == __state.Goods ? 1 : -1;
            if (__state.Goods.Count(Cargo.Native) - __state.Before == delta)
                Trading.Completed.Raise(__state.Request);
        }
    }
}
