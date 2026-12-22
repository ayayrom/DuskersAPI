using System;

namespace DuskersAPI
{
    /// <summary>One uninstalled upgrade, or an amount of scrap, reserve fuel or jump fuel.</summary>
    public sealed class TradeGoods
    {
        public IInventoryItem Item { get; }
        public Supply? Resource { get; }
        public int Amount { get; }

        public TradeGoods(IInventoryItem item)
        {
            Item = item is ExpandedInventoryItem expanded ? expanded.RealItem : item;
            if (!(Item is BaseDroneUpgrade) && (!(Item is BaseShipUpgrade ship) || ship.IsPermanentUpgrade))
                throw new ArgumentException("Choose a removable drone or ship upgrade.");
            Amount = 1;
        }

        public TradeGoods(Supply resource, int amount)
        {
            if (resource != Supply.Scrap && resource != Supply.Reserve && resource != Supply.Jump)
                throw new ArgumentException("Trade scrap, reserve propulsion fuel or jump fuel.");
            if (amount < 0 || amount == 0 && resource != Supply.Scrap)
                throw new ArgumentOutOfRangeException(nameof(amount));
            Resource = resource;
            Amount = amount;
        }

        internal int Count(Inventory inventory)
        {
            if (Item != null) return inventory.Items.Contains(Item) ? 1 : 0;
            switch (Resource)
            {
                case Supply.Reserve: return inventory.PropulsionFuelReserve;
                case Supply.Jump: return Math.Max(0, inventory.JumpFuel);
                default: return inventory.Scrap;
            }
        }

        internal void Set(Inventory inventory, int quantity)
        {
            if (Item != null)
            {
                if (quantity == Count(inventory)) return;
                if (quantity == 0) inventory.RemoveInventoryItem(Item);
                else
                {
                    inventory.AddInventoryItem(Item);
                    int index = inventory.Items.IndexOf(Item);
                    if (index < 0) throw new InvalidOperationException("Inventory rejected the upgrade.");
                    if (Item is BaseDroneUpgrade drone) drone.SaveData(inventory.GroupKey, index);
                    else ((BaseShipUpgrade)Item).SaveData(inventory.GroupKey, index);
                }
                return;
            }
            switch (Resource)
            {
                case Supply.Reserve: inventory.PropulsionFuelReserve = quantity; break;
                case Supply.Jump: inventory.JumpFuel = quantity; break;
                default: inventory.Scrap = quantity; break;
            }
        }

        internal bool Fits(Inventory inventory, TradeGoods outgoing)
        {
            if (Item != null)
            {
                if (inventory.Items.Contains(Item)) return false;
                int count = 0;
                foreach (var item in inventory.Items)
                    if (item != outgoing.Item && item?.InventoryType == Item.InventoryType) count++;
                return count < inventory.MaxInventorySpace;
            }
            int limit = inventory == Cargo.Native ? Cargo.Limit(Resource.Value) : int.MaxValue;
            return Count(inventory) <= limit - Amount;
        }
    }

    /// <summary>Terms from the player's point of view.</summary>
    public sealed class TradeOffer
    {
        public TradeGoods Give { get; }
        public TradeGoods Receive { get; }

        public TradeOffer(TradeGoods give, TradeGoods receive)
        {
            Give = give ?? throw new ArgumentNullException(nameof(give));
            Receive = receive ?? throw new ArgumentNullException(nameof(receive));
            if (give.Item != null ? give.Item == receive.Item : give.Resource == receive.Resource)
                throw new ArgumentException("Exchange different goods.");
        }

        internal ActionResult Execute(Inventory player, Inventory merchant)
        {
            int payment = Give.Count(player), stock = Receive.Count(merchant);
            if (payment < Give.Amount || stock < Receive.Amount) return World.Blocked("Insufficient funds or stock.");
            if (!Receive.Fits(player, Give) || !Give.Fits(merchant, Receive))
                return World.Blocked("Insufficient space or duplicate item.");

            int credit = Give.Count(merchant), owned = Receive.Count(player);
            try
            {
                Give.Set(player, payment - Give.Amount);
                Receive.Set(merchant, stock - Receive.Amount);
                Give.Set(merchant, credit + Give.Amount);
                Receive.Set(player, owned + Receive.Amount);
            }
            catch
            {
                Receive.Set(player, owned);
                Give.Set(merchant, credit);
                Receive.Set(merchant, stock);
                Give.Set(player, payment);
                throw;
            }
            return ActionResult.Success;
        }
    }

    public sealed class TradePrice
    {
        public TradeGoods Goods { get; }
        public bool Buying { get; }
        public int UnitPrice { get; set; }
        internal TradePrice(TradeGoods goods, bool buying)
        {
            Goods = goods;
            Buying = buying;
            UnitPrice = goods.Item != null ? (int)goods.Item.SellValue : goods.Resource == Supply.Jump ? 15 : 5;
        }

        internal TradeOffer Offer()
        {
            if (Goods.Resource == Supply.Scrap || UnitPrice < 0 || UnitPrice > int.MaxValue / Goods.Amount) return null;
            var scrap = new TradeGoods(Supply.Scrap, UnitPrice * Goods.Amount);
            return Buying ? new TradeOffer(scrap, Goods) : new TradeOffer(Goods, scrap);
        }
    }

    public sealed class TradeRequest : Cancellable
    {
        public TradingPostInfo Merchant { get; }
        public TradeOffer Offer { get; }
        public string OfferId { get; }
        public bool FromPanel { get; }
        internal TradeRequest(TradingPostInfo merchant, TradeOffer offer, string id = null, bool panel = false)
        { Merchant = merchant; Offer = offer; OfferId = id; FromPanel = panel; }
    }
}
