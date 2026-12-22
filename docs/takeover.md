# Commandeering

Call `Takeover.Inspect()` during an active campaign mission. A null result
means no takeover target is available. `Eligible` and `Reason` cover the
native restrictions. Check `Explored`, `EnemiesCleared`, `RadiationContained`,
`RadiationLimited` and `AirlocksClosed` for individual requirements.
`ExcessScrap` estimates the amount over the new hold's limit.
`SlotChange` is the change in upgrade slot count.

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

`Review()` opens Duskers' comparison window. Wait for the player to choose,
or call `Cancel()` or `Confirm()` while `Reviewing` is true. `Opened` and
`Cancelled` also cover the native buttons. Both `Confirming` and
`MissionControl.ExitRequested` run before the native transfer. A veto
keeps the comparison open. Confirmation rechecks eligibility.

The game transfers the fleet, cargo and native upgrades. When the map
loads, removable mod upgrades go into available slots on the new hull
or return to cargo. A permanent system stays with the previous hull.
`Takeover.Last` holds the completed transfer. Inspect `ModEquipment`
for the result of saving custom item placements.

Compare the two manifests' `DroneIds`, `CargoKeys`, `InstalledKeys` and
`Stock(resource)` for the final accounting. Changes include recovered
loot and fuel. `MissionControl.Last.Outcome` records `Commandeered`.
