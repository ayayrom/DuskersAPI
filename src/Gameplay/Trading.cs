using System;

namespace DuskersAPI
{
    public static class Trading
    {
        private static bool quoting;
        public static ContentRegistry<TradeOffer> Offers { get; } = new ContentRegistry<TradeOffer>();
        public static GameEvent<TradingPostInfo> Stocked { get; } = new GameEvent<TradingPostInfo>("trade.stock");
        public static GameEvent<TradePrice> Pricing { get; } = new GameEvent<TradePrice>("trade.price");
        public static GameEvent<TradeRequest> Requested { get; } = new GameEvent<TradeRequest>("trade.request");
        public static GameEvent<TradeRequest> Completed { get; } = new GameEvent<TradeRequest>("trade.complete");
        public static TradingPostInfo Current => Cargo.Available && !World.IsLoaded && GalaxyMapManager.Instance != null &&
            !GalaxyMapManager.Instance.isViewOnlyStarSystemView && !Travel.IsMoving
            ? Cargo.Player.CurrentDockedDungeon as TradingPostInfo : null;
        public static IInventoryItem[] Stock => Current?.Inventory.Items.ToArray() ?? new IInventoryItem[0];

        public static ActionResult SetStock(Supply resource, int amount) =>
            GameActions.Run("trade.stock", resource, () =>
            {
                if (Current == null) return World.Blocked("Dock with a trading post.");
                if (amount < 0 || resource != Supply.Scrap && resource != Supply.Reserve && resource != Supply.Jump)
                    return ActionResult.Reject("Choose a nonnegative amount of scrap or fuel.");
                new TradeGoods(resource, 1).Set(Current.Inventory, amount);
                Refresh();
                return ActionResult.Success;
            });

        public static ActionResult StockUpgrade(DroneUpgradeType type) => AddUpgrade(() =>
            DroneAbilities.Available(type) ? DroneUpgradeFactory.CreateUpgradeInstance(type) : null);

        public static ActionResult StockUpgrade(ShipUpgradeType type) => AddUpgrade(() =>
            type > ShipUpgradeType.Unknown && type < ShipUpgradeType.PermCannon ? ShipUpgradeFactory.CreateUpgrade(type) : null);

        private static ActionResult AddUpgrade(Func<IInventoryItem> create) =>
            GameActions.Run("trade.restock", Current, () =>
            {
                if (Current == null) return World.Blocked("Dock with a trading post.");
                var item = create();
                if (item == null) return ActionResult.Reject("Choose a supported removable upgrade.");
                var goods = new TradeGoods(item);
                if (!goods.Fits(Current.Inventory, new TradeGoods(Supply.Scrap, 0))) return World.Blocked("Store full.");
                goods.Set(Current.Inventory, 1);
                Refresh();
                return ActionResult.Success;
            });

        public static ActionResult Withdraw(IInventoryItem item) => GameActions.Run("trade.withdraw", item, () =>
        {
            if (item == null || Current == null || !Current.Inventory.Items.Contains(item)) return World.Stale();
            Current.Inventory.RemoveInventoryItem(item);
            Refresh();
            return ActionResult.Success;
        });

        public static TradeOffer Quote(TradeGoods goods, bool buying)
        {
            if (quoting || Current == null || goods == null || goods.Resource == Supply.Scrap) return null;
            var price = new TradePrice(goods, buying);
            quoting = true;
            try { Pricing.Raise(price); }
            finally { quoting = false; }
            return price.Offer();
        }

        public static ActionResult Buy(TradeGoods goods) => Exchange(Quote(goods, true));
        public static ActionResult Sell(TradeGoods goods) => Exchange(Quote(goods, false));
        public static ActionResult Accept(string id) => Exchange(Offers.Get(id), id);
        public static ActionResult Barter(TradeOffer offer) => Exchange(offer);

        private static ActionResult Exchange(TradeOffer offer, string id = null)
        {
            var merchant = Current;
            return GameActions.Run("trade.exchange", offer, () =>
            {
                if (merchant == null || merchant != Current) return World.Blocked("Dock with a trading post.");
                if (offer == null) return ActionResult.Reject("Missing or invalid offer.");
                var request = new TradeRequest(merchant, offer, id);
                Requested.Raise(request);
                if (request.IsCancelled) return ActionResult.Reject(request.Reason, ActionStatus.Cancelled);
                if (merchant != Current || id != null && Offers.Get(id) != offer) return World.Stale();
                var result = offer.Execute(Cargo.Native, merchant.Inventory);
                if (result.Succeeded)
                {
                    Completed.Raise(request);
                    Refresh();
                }
                return result;
            });
        }

        private static void Refresh()
        {
            var ui = TradeUI.Instance;
            if (ui == null || !ui.IsShowing || Current == null || GalaxyMapManager.Instance.SelectedDungeon != Current) return;
            ui.Refresh();
            ui.RefreshScrap();
        }
    }
}
