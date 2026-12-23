# Check whether a ship is worth taking

## Preview the swap

Put this in [ShipNotes → Run](starters.md#how-to-use-the-examples).
Enter `shipnotes` during a campaign mission. You'll see whether you can
commandeer the derelict, how the upgrade slot count would change and how
much scrap might no longer fit. This only reads the comparison.

```csharp
var check = Takeover.Inspect();
if (check == null) { command.Alert("No takeover target."); return; }
command.Reply(check.Eligible ? "Ready to commandeer" : check.Reason);
command.Reply("Slot change: " + check.SlotChange + " | Excess scrap: " + check.ExcessScrap);
```

If the ship is ineligible, check `Explored`, `EnemiesCleared`,
`RadiationContained`, `RadiationLimited` and `AirlocksClosed`.
Resolve the problem, then run the same command again.

## Protect excess scrap

To **block transfers that would exceed capacity**, add this to **Setup**.
The comparison stays open when you decline the swap. On success the log
shows the previous ship, the new ship and the actual scrap change.

```csharp
Takeover.Confirming.Subscribe(mod, request =>
{
    if (request.Check.ExcessScrap > 0)
        request.Cancel("Spend excess scrap before taking the ship.");
});
Takeover.Transferred.Subscribe(mod, swap =>
{
    Logger.LogInfo(swap.Before.Name + " to " + swap.After.Name);
    Logger.LogInfo("Scrap change " + swap.Change(Supply.Scrap));
});
```

`Takeover.Review()` opens the game's comparison window. Let the player
choose. If you provide your own controls, use `Cancel()` or `Confirm()`
only while `Reviewing` is true. Confirmation checks eligibility again.
Both `Confirming` and [ExitRequested](mission-control.md) can stop a swap.

## Account for equipment after the swap

The game moves the fleet, cargo and native upgrades. On map load, removable
mod upgrades occupy available slots or return to cargo. Permanent systems
stay with the old hull. Inspect `Takeover.Last.ModEquipment` for the
placement result once the transfer completes.

Compare `DroneIds`, `CargoKeys`, `InstalledKeys` and `Stock(resource)` on
the two manifests. Totals include recovered loot and fuel.
`MissionControl.Last.Outcome` records `Commandeered`.

[Takeover checks](reference/boarding.md#takeovercheck) · [Guide index](README.md)
