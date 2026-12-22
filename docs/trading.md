# Trading

`Trading.Current` is the trading post the player is docked with on the
campaign map. `Trading.Stock` lists upgrades. Read scrap and fuel from
`Trading.Current.Inventory`. Subscribe to `Trading.Stocked` to see the
native inventory after it loads. It can load again on a return visit.

```csharp
// Offer one jump fuel for two units of propulsion reserve.
var offer = new TradeOffer(new TradeGoods(Supply.Reserve, 2),
                           new TradeGoods(Supply.Jump, 1));
Trading.Offers.Register(mod, "fuel-swap", offer);

// Run from the mod's trade button or command while docked.
var result = Trading.Accept(mod.ContentIdFor("fuel-swap"));
if (!result.Succeeded) Logger.LogInfo(result.Reason);
```

- `TradeOffer.Give` and `Receive` are from the player's perspective.
  Use `Barter(offer)` for a one-off exchange. Both sides need stock and
  storage space. Pass a specific cargo item to `new TradeGoods(item)`
  to transfer it with its wear and modifications.
- `SetStock(resource, amount)` sets the merchant's scrap, reserve or jump
  fuel. `StockUpgrade(type)` adds an upgrade. `Withdraw(item)` removes it.
- `Quote(goods, buying)`, `Buy(goods)` and `Sell(goods)` use native upgrade
  values and default fuel prices of 5 scrap per reserve or 15 per jump.
  Subscribe to `Pricing` to change `UnitPrice` for these calls. A negative
  price or overflow invalidates the quote. The native panel keeps its
  displayed prices.
- Subscribe to `Requested` and use `request.Cancel(reason)` to block an
  exchange. `Completed` reports successful transfers. Both events also
  cover Enter on the native panel, marked by `FromPanel`. A request can
  fail if either party lacks stock. Grant rewards on completion.
