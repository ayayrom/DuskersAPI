using System;
using DuskersAPI;

public sealed partial class Probe
{
    private int previousShip, nextShip, openings, dismissed, approvals, changesOfShip, exitChecks;
    private string carried, moduleKey;
    private ShipTransfer transfer;

    private void PrepareTakeover(LocalPlayer player)
    {
        Check(Api.Supports("takeover"), "commandeer hooks");
        previousShip = player.MyShip.InternalId;
        nextShip = player.CurrentDockedDungeon.InternalId;
        Ok(DroneAbilities.Grant(DroneUpgradeType.Scanner, out var item), "carry scanner");
        carried = item.GroupKey;
        if (ShipSystems.Installed.Length == 0)
            Ok(ShipSystems.Grant(ShipUpgradeType.RemotePower, true), "add transfer candidate");
        moduleKey = ShipSystems.Installed[0].GroupKey;
        Takeover.Opened.Subscribe(mod, check => openings++);
        Takeover.Cancelled.Subscribe(mod, ship => dismissed++);
        Takeover.Transferred.Subscribe(mod, result => { changesOfShip++; transfer = result; });
        Takeover.Confirming.Subscribe(mod, request => approvals++);
    }

    private void CheckTakeover()
    {
        Check(!Takeover.Confirm().Succeeded && !Takeover.Review().Succeeded, "unexplored or unreviewed ship");
        foreach (var room in World.Rooms)
        {
            Ok(room.SetExplored(true), "explore");
            foreach (var device in room.Items)
                if (device is FuelAccess pump)
                {
                    pump.countJumpFuel = 2;
                    pump.countPropulsionFuel = 1;
                }
        }
        var check = Takeover.Inspect();
        Ok(Cargo.Set(Supply.Scrap, 10), "stock old ship");
        check.Ship.ScrapMax = 5;
        check = Takeover.Inspect();
        Log("eligibility " + check.Reason + " explored " + check.Explored + " cleared " + check.EnemiesCleared +
            " sealed " + check.AirlocksClosed + " quarantined " + check.Ship.IsQuarantined +
            " slots " + check.SlotChange + " scrap at risk " + check.ExcessScrap);
        Check(check.Eligible && check.ExcessScrap == 5, "ready to commandeer");
        Ok(Takeover.Review(), "review");
        Ok(Takeover.Cancel(), "keep old hull");
        Check(!Takeover.Reviewing && dismissed == 1 && previousShip == ShipSystems.Ship.InternalId, "cancelled");
        Ok(Takeover.Review(), "second review");
        using (Takeover.Confirming.Subscribe(mod, request => request.Cancel("stand down")))
            Check(Takeover.Confirm().Status == ActionStatus.Cancelled, "decline confirmation");
        using (MissionControl.ExitRequested.Subscribe(mod, request => request.Cancel("wait")))
            Check(Takeover.Confirm().Status == ActionStatus.Cancelled, "early exit veto");
        Check(Cargo.Get(Supply.Scrap) == 10 && ShipSystems.Installed[0].GroupKey == moduleKey &&
            Takeover.Reviewing && !GlobalSettings.CommandeeringShip,
            "no transfer before approval");
        MissionControl.ExitRequested.Subscribe(mod, request => exitChecks++);
        Ok(Takeover.Confirm(), "take over");
        Log("takeover reviewed " + openings + " confirmed " + approvals + " exits " + exitChecks);
        Check(openings == 2 && approvals == 3 && exitChecks == 1, "confirmation events");
    }

    private void CheckTransfer(LocalPlayer player)
    {
        Log("ownership " + previousShip + " -> " + player.MyShip.InternalId + " expected " + nextShip +
            " changes " + changesOfShip + " outcome " + MissionControl.Last?.Outcome);
        Check(changesOfShip == 1 && transfer == Takeover.Last && transfer.Before.ShipId == previousShip &&
            transfer.After.ShipId == nextShip && nextShip == player.MyShip.InternalId, "ship ownership");
        Check(MissionControl.Last.Outcome == MissionOutcome.Commandeered &&
            transfer.Before.DroneIds.Length == transfer.After.DroneIds.Length, "fleet transfer");
        Check(Array.IndexOf(transfer.After.CargoKeys, carried) >= 0 &&
            (Array.IndexOf(transfer.After.CargoKeys, moduleKey) >= 0 || Array.IndexOf(transfer.After.InstalledKeys, moduleKey) >= 0),
            "native cargo and upgrade");
        Ok(transfer.ModEquipment, "custom equipment transfer");
        var dish = Equipment.Current.First(supplier + "dish");
        Check(dish != null && (!dish.IsInstalled || dish.HostId == nextShip) &&
            Equipment.Current.First(supplier + "bay").HostId == previousShip, "movable and fixed equipment");
        Log("transfer jump " + transfer.Change(Supply.Jump) + " scrap " + transfer.Change(Supply.Scrap) +
            " new cargo " + transfer.After.CargoKeys.Length);
        Check(transfer.Change(Supply.Jump) == 2, "ship fuel gain");
        Check(transfer.Change(Supply.Scrap) < 0, "lost excess scrap");
    }
}
