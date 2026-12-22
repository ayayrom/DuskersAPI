using System;
using DuskersAPI;
using HarmonyLib;

public sealed partial class Probe
{
    private void CheckMarket(LocalPlayer player, GalaxyMapManager map)
    {
        Check(Api.Supports("trading") && Trading.Current == null, "trade patches and docking");
        Check(!Trading.Buy(new TradeGoods(Supply.Reserve, 1)).Succeeded, "remote purchase");
        var post = new TradingPostInfo(player.CurrentStarSystem, 5103) { DungeonType = DungeonTypeEnum.AutoTrade };
        player.CurrentStarSystem.Dungeons.Add(post);
        player.CurrentDockedDungeon = post;
        AccessTools.PropertySetter(typeof(GalaxyMapManager), "SelectedDungeon").Invoke(map, new object[] { post });
        int inventories = 0, completed = 0, requests = 0;
        Trading.Stocked.Subscribe(mod, source => { if (source == post) inventories++; });
        Trading.Completed.Subscribe(mod, receipt => completed++);
        Trading.Requested.Subscribe(mod, request => requests++);
        AccessTools.Method(typeof(GalaxyMapManager), "FillTradingPostInventory").Invoke(map, new object[] { post });
        Check(Trading.Current == post && inventories == 1, "native stock");
        Log("merchant " + post.GroupKey + " stock " + Trading.Stock.Length);
        Ok(Trading.SetStock(Supply.Reserve, 7), "offer reserve");
        Ok(Trading.SetStock(Supply.Jump, 2), "offer jump");
        Ok(Trading.SetStock(Supply.Scrap, 35), "merchant budget");
        Ok(Cargo.Set(Supply.Scrap, 12), "budget");
        Ok(Cargo.Set(Supply.Jump, 0), "empty jump tank");
        Ok(Cargo.Set(Supply.Reserve, 3), "fuel");
        var fuel = new TradeGoods(Supply.Jump, 1);
        Check(Trading.Quote(fuel, true).Give.Amount == 15 && !Trading.Buy(fuel).Succeeded, "price and overdraft");
        using (Trading.Pricing.Subscribe(mod, price => price.UnitPrice = 3))
        {
            using (Trading.Requested.Subscribe(mod, request => request.Cancel("embargo")))
                Check(Trading.Buy(fuel).Status == ActionStatus.Cancelled, "restriction");
            Check(Cargo.Get(Supply.Scrap) == 12 && post.Inventory.JumpFuel == 2, "cancelled purchase");
            Ok(Trading.Buy(fuel), "custom price");
        }
        Check(Cargo.Get(Supply.Scrap) == 9 && post.Inventory.Scrap == 38 && post.Inventory.JumpFuel == 1, "purchase");
        var offer = new TradeOffer(new TradeGoods(Supply.Reserve, 2), fuel);
        Trading.Offers.Register(mod, "exchange", offer);
        Ok(Trading.Accept(mod.ContentIdFor("exchange")), "barter");
        Check(!Trading.Barter(offer).Succeeded && post.Inventory.PropulsionFuelReserve == 9 &&
            player.Inventory.JumpFuel == 2, "stock limit");
        Ok(Trading.Sell(new TradeGoods(Supply.Reserve, 1)), "sale");
        Check(player.Inventory.Scrap == 14 && post.Inventory.Scrap == 33, "fuel sale");
        Ok(Trading.StockUpgrade(DroneUpgradeType.Probe), "probe listing");
        var probe = Trading.Stock[Trading.Stock.Length - 1];
        Check(probe is ProbeUpgrade, "probe listed");
        using (Trading.Pricing.Subscribe(mod, price => price.UnitPrice = 2))
        {
            Ok(Trading.Buy(new TradeGoods(probe)), "buy upgrade");
            Check(player.Inventory.Items.Contains(probe) && !post.Inventory.Items.Contains(probe), "purchase ownership");
            Ok(Trading.Sell(new TradeGoods(probe)), "sell upgrade");
            Ok(Trading.Withdraw(probe), "remove listing");
        }
        Check(!player.Inventory.Items.Contains(probe) && !post.Inventory.Items.Contains(probe), "remove stock");
        Check(completed == 5 && requests == 8, "trade events " + requests + "/" + completed);
        Log("5 transactions, 3 declined, scrap " + player.Inventory.Scrap + "/" + post.Inventory.Scrap);
        Ok(Trading.StockUpgrade(DroneUpgradeType.Sensor), "list sensor");
        var panel = TradeUI.Instance;
        panel.Show();
        Check(Screens.TradingPanel == panel && panel.IsShowing, "trading panel");
        var list = panel.DroneUpgradeListTrader;
        AccessTools.Field(typeof(TradeUI), "selectedList").SetValue(panel, list);
        list.GotFocus();
        var row = list.GetHighlightedItem();
        Check(row != null && row.InventoryItem != null, "highlighted offer");
        var hooks = typeof(Trading).Assembly.GetType("DuskersAPI.TradePanelPatch");
        var begin = AccessTools.Method(hooks, "Begin");
        int before = post.Inventory.InventoryCount;
        using (Trading.Requested.Subscribe(mod, request =>
        {
            if (request.FromPanel && request.Offer.Receive.Item != null) request.Cancel("hold sale");
        }))
            Check(!(bool)begin.Invoke(null, new object[] { panel, null }), "native panel cancellation");
        Check(post.Inventory.InventoryCount == before && completed == 5 && requests == 9, "panel held stock");
        panel.Hide();
        Log("merchant panel restriction passed");
    }
}
