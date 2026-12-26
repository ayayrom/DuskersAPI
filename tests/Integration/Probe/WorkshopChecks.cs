using System;
using System.IO;
using DuskersAPI;

public sealed partial class Probe
{
    private static WorkshopOption Offer<T>(object target) where T : IModification =>
        Array.Find(Workshop.Options(target), candidate => candidate.ModificationType == typeof(T));

    private void CheckWorkshop(LocalPlayer player)
    {
        Check(Workshop.Available && Workshop.Options(null).Length == 0 &&
            Workshop.Options(player.CurrentDockedDungeon).Length == 0, "workshop map and ownership");
        var drone = (NonVisualDrone)player.Drones[0];
        var inventory = player.Inventory;
        var receipt = Path.Combine(Root, "workshop.txt");
        if (scenario.EndsWith("reload"))
        {
            string[] saved = File.ReadAllLines(receipt);
            Check(inventory.Scrap == int.Parse(saved[0]) && drone.InternalID == int.Parse(saved[1]) &&
                (drone.AppliedModifications & ModificationStorageIdEnum.DroneSpeed) != 0 &&
                Offer<DroneSpeedMod>(drone) == null, "drone or scrap lost on reload");
            Check(drone.Upgrades[0] is TeleporterUpgrade installed &&
                (installed.AppliedModifications & ModificationStorageIdEnum.TeleportMod) != 0 &&
                Array.Exists(Cargo.Items, item => item is ShipSurveyor survey && survey.HasRadiationDetectorMod) &&
                Array.Exists(Cargo.Items, item => item is TowUpgrade tow && tow.Id == int.Parse(saved[2])),
                "lost native modifications or crafted gear on reload");
            Log("workshop purchases persisted");
            return;
        }

        Check(Workshop.CraftCost(DroneUpgradeType.Gatherer) == 8 && Workshop.CraftCost(DroneUpgradeType.Generator) == 8 &&
            Workshop.CraftCost(DroneUpgradeType.Tow) == 10 && Workshop.CraftCost(DroneUpgradeType.Probe) == null &&
            !Workshop.Craft(DroneUpgradeType.Probe, out _).Succeeded, "native crafting recipes");
        Ok(Cargo.Set(Supply.Scrap, 0), "empty workshop budget");
        int count = Cargo.Items.Length;
        Check(!Workshop.Craft(DroneUpgradeType.Tow, out var missing).Succeeded && missing == null &&
            !Offer<DroneSpeedMod>(drone).Apply().Succeeded && Cargo.Items.Length == count, "workshop overdraft");
        Ok(Cargo.Resize(25), "workshop cargo space");
        Ok(Cargo.Set(Supply.Scrap, 26), "assembly budget");
        int balance = -1;
        BaseDroneUpgrade gather;
        using (Cargo.Changed.Subscribe(mod, change =>
        {
            if (change.Inventory == inventory && !change.Resource.HasValue) balance = inventory.Scrap;
        }))
            Ok(Workshop.Craft(DroneUpgradeType.Gatherer, out gather), "assemble gatherer");
        Check(balance == 18, "cargo listener saw unpaid equipment");
        Ok(Workshop.Craft(DroneUpgradeType.Generator, out var generator), "assemble generator");
        Ok(Workshop.Craft(DroneUpgradeType.Tow, out var crafted), "assemble tow");
        Check(gather is GathererUpgrade && generator is GeneratorUpgrade && crafted is TowUpgrade &&
            inventory.Scrap == 0 && Cargo.Items.Length == count + 3, "craft price or output");
        Ok(Cargo.Set(Supply.Scrap, 20), "modification budget");
        Ok(Cargo.Resize(Cargo.Count(InventoryTypeEnum.DroneUpgrade)), "fill cargo");
        Check(!Workshop.Craft(DroneUpgradeType.Tow, out _).Succeeded && inventory.Scrap == 20, "full cargo charged");
        Ok(Cargo.Resize(25), "restore capacity");

        float speed = drone.OriginalSpeed;
        var boost = Offer<DroneSpeedMod>(drone);
        Check(boost.ScrapCost == 5 && boost.Target == drone && boost.Name.Length > 0, "speed quote");
        using (GameActions.Before.Subscribe(mod, request =>
        {
            if (request.Target == boost || request.Name == "workshop.craft") request.Cancel("hold");
        }))
        {
            Check(boost.Apply().Status == ActionStatus.Cancelled &&
                Workshop.Craft(DroneUpgradeType.Gatherer, out _).Status == ActionStatus.Cancelled &&
                inventory.Scrap == 20 && drone.OriginalSpeed == speed, "veto spent scrap");
        }
        Ok(boost.Apply(), "increase map drone speed");
        Check(!boost.Apply().Succeeded && inventory.Scrap == 15 &&
            Math.Abs(drone.OriginalSpeed - speed * 1.35f) < 0.001f, "repeat speed purchase");
        drone.OverrideCurrentHitpoints(drone.TotalHitpoints - 25);
        var repair = Offer<RepairFullHpMod>(drone);
        using (GameActions.Before.Subscribe(mod, request =>
        {
            if (request.Target == repair) drone.OverrideCurrentHitpoints(drone.TotalHitpoints - 5);
        }))
            Check(repair.ScrapCost == 3 && repair.Apply().Status == ActionStatus.Stale &&
                inventory.Scrap == 15 && drone.CurrentHitPoints == drone.TotalHitpoints - 5, "stale repair price");
        Ok(Offer<RepairFullHpMod>(drone).Apply(), "fresh repair price");
        Check(inventory.Scrap == 14 && drone.CurrentHitPoints == drone.TotalHitpoints, "repair result");

        Ok(DroneAbilities.Grant(DroneUpgradeType.Teleporter, out var gear), "supply teleporter");
        Ok(Cargo.Equip(drone, 0, gear), "mount teleporter");
        Ok(Offer<TeleportMod>(gear).Apply(), "teleport devices");
        Ok(ShipSystems.Grant(ShipUpgradeType.ShipSurveyor), "supply ship surveyor");
        var surveyor = (ShipSurveyor)Array.FindLast(Cargo.Items, item => item is ShipSurveyor);
        Ok(Offer<RadiationDetectorMod>(surveyor).Apply(), "surveyor detector");
        Check(inventory.Scrap == 6 && surveyor.HasRadiationDetectorMod && Offer<TeleportMod>(gear) == null,
            "ship or equipment purchase");
        Ok(DroneAbilities.Grant(DroneUpgradeType.Probe, out var spare), "supply probes");
        var storage = (IStorageUpgrade)spare;
        storage.OverrideQuantity(0);
        Ok(Offer<AddProbesMod>(spare).Apply(), "refill probes");
        Check(storage.Quantity == 2 && inventory.Scrap == 4, "refill price or quantity");
        var lost = Offer<ProbeStealthMod>(spare);
        Ok(Cargo.Discard(spare), "discard before purchase");
        Check(lost.Apply().Status == ActionStatus.Stale && inventory.Scrap == 4, "charged for discarded target");

        var slots = ShipSystems.Slots;
        Check(slots.Length >= 2, "ship slots");
        foreach (var slot in slots) Ok(ShipSystems.SetSlot(slot, 0, 0, false), "clear slot wear");
        Ok(ShipSystems.SetSlot(slots[0], 0.2f, 2, false), "worn slot");
        Ok(ShipSystems.SetSlot(slots[1], 0.4f, 4, false), "more worn slot");
        Ok(Cargo.Set(Supply.Scrap, 14), "slot repair budget");
        Check(Offer<RepairShipSlotMod>(slots[0]) == null, "wrong slot quoted");
        var worst = Offer<RepairShipSlotMod>(slots[1]);
        Ok(ShipSystems.SetSlot(slots[0], 0.6f, 6, false), "change worst slot");
        Check(worst.Apply().Status == ActionStatus.Stale && inventory.Scrap == 14, "redirected slot repair");
        Ok(Offer<RepairShipSlotMod>(slots[0]).Apply(), "repair worst slot");
        Check(slots[0].BreakProbability < 15 && slots[1].BreakProbability == 40 && inventory.Scrap == 4,
            "slot repair price or target");
        Ok(Cargo.Set(Supply.Scrap, 10), "health budget");
        var health = Offer<IncreaseMaxHpMod>(drone);
        float maximum = drone.TotalHitpoints;
        Ok(health.Apply(), "raise maximum health");
        Check(health.Apply().Status == ActionStatus.Stale && inventory.Scrap == 5 &&
            drone.TotalHitpoints == maximum + 10, "replayed modification quote");

        Ok(Cargo.Set(Supply.Scrap, Cargo.Limit(Supply.Scrap)), "fill scrap hold");
        Check(Workshop.ScrapValue(gear) == null && !Workshop.Recycle(gear).Succeeded &&
            Workshop.ScrapValue(gather) == 3 && !Workshop.Recycle(gather).Succeeded &&
            inventory.Items.Contains(gather) && drone.Upgrades[0] == gear, "recycled mounted gear or lost overflow");
        Ok(Cargo.Set(Supply.Scrap, 1), "make room for recycling");
        GalaxyMapManager.Instance.isViewOnlyStarSystemView = true;
        try
        {
            Check(!Workshop.Available && !Workshop.Recycle(gather).Succeeded &&
                Workshop.Options(gear).Length == 0 && inventory.Scrap == 1, "workshop active on read-only map");
        }
        finally { GalaxyMapManager.Instance.isViewOnlyStarSystemView = false; }
        using (Cargo.Changed.Subscribe(mod, change =>
        {
            if (change.Inventory == inventory && !change.Resource.HasValue) balance = inventory.Scrap;
        }))
            Ok(Workshop.Recycle(gather), "convert gatherer to scrap");
        Check(!inventory.Items.Contains(gather) && !Workshop.Recycle(gather).Succeeded &&
            inventory.Scrap == 4 && balance == 4, "recycling payment or inventory notification");
        File.WriteAllLines(receipt, new[] { inventory.Scrap.ToString(), drone.InternalID.ToString(), crafted.Id.ToString() });
        Log("workshop crafting, repairs, modifications, refills, recycling and stale quotes passed");
    }
}
