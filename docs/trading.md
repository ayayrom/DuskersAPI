# Offer a fuel trade

## Exchange two reserve fuel for one jump cell

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
Dock at a trading post, open the trade panel and press **Shift+F8**.
Choose **No** to keep your stock. **Yes** attempts the exchange.

```csharp
var offer = new TradeOffer(new TradeGoods(Supply.Reserve, 2),
                           new TradeGoods(Supply.Jump, 1));
Trading.Offers.Register(mod, "fuel-swap", offer);

Controls.Bind(mod, "swapfuel", KeyCode.F8, key =>
{
    var prompt = Dialogs.Ask(mod, "Fuel swap", "Give 2 reserve for 1 jump cell?", answer =>
    {
        if (answer.Button != ModalWindowResult.Yes) return;
        var result = Trading.Accept(mod.ContentIdFor("fuel-swap"));
        Screens.Notify(mod, result.Succeeded ? "Fuel exchanged" : result.Reason);
    });
    if (!prompt.Succeeded) Logger.LogWarning(prompt.Reason);
}, InputLayer.Trade, KeyModifiers.Shift);
```

The first argument is what the player **gives**. The second is what the
player **receives**. On success, your reserve drops by two and your jump
fuel increases by one. Registering an offer alone doesn't add a row to the
game's trade panel. The shortcut gives the player a way to accept it.

## Why was the trade refused?

1. Check `Trading.Current`. It's null unless you're docked with a trading
   post on the campaign map. `Trading.Stock` lists upgrades. Read the
   merchant's fuel and scrap from `Trading.Current.Inventory`.
2. Check both sides. The player needs two reserve units and room for the
   jump cell. The merchant needs a jump cell and room for the reserve.
3. Inspect `result.Reason`. A handler on `Trading.Requested` can cancel
   the exchange. Grant rewards only on `Trading.Completed`. Both events
   include native panel transactions with `FromPanel` set.

## Change goods or prices

- Use `Trading.Barter(offer)` for a one-time exchange. Pass a specific
  cargo item to `new TradeGoods(item)` to preserve wear and modifications.
- `Trading.Quote(goods, buying)`, `Buy` and `Sell` use native upgrade
  prices. Fuel defaults to 5 scrap per reserve and 15 per jump. Adjust
  `UnitPrice` in `Pricing` for API purchases. The game panel keeps its
  displayed prices. Negative prices and overflow invalidate the quote.
- `Stocked` fires when the merchant inventory loads, including on revisits.
  Use `SetStock` for supplies, `StockUpgrade` to add a removable upgrade and
  `Withdraw` to remove one. Guard against granting the same stock twice.

[Trading methods](reference/cargo.md#trading) · [Cargo](cargo.md) ·
[Guide index](README.md)
