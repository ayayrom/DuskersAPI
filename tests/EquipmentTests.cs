using System;
using System.Collections.Generic;
using System.IO;
using DuskersAPI;

static class EquipmentTests
{
    private sealed class Host : IItemHost
    {
        public bool Current { get; set; } = true;
        public bool Power = true;
        public bool Fail;
        public string MissionId { get; set; } = "unit";
        public string Payload;
        public int Balance = 100;
        public bool CanMount(ItemKind kind, int id, int slot) =>
            (id == 1 || id == 2 && kind == ItemKind.ShipUpgrade) && slot >= 0 && slot <= 2;
        public bool Powered(ItemKind kind, int id, int slot) => Power && CanMount(kind, id, slot);
        public double Roll() => 0.2;
        public ActionResult Commit(string payload, int scrap)
        {
            if (Balance + scrap < 0 || Fail) return ActionResult.Reject("No transaction");
            Payload = payload;
            Balance += scrap;
            return ActionResult.Success;
        }
    }

    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }

    internal static void Run(ModContext a, ModContext b)
    {
        using (Equipment.Items.Register(a, "dish", new ItemSpec("Dish", ItemKind.ShipUpgrade)))
        using (Equipment.Items.Register(a, "bay", new ItemSpec("Bay", ItemKind.PermanentSystem)))
        {
            var carrier = new Host();
            var hold = new Loadout(carrier, null);
            Check(hold.Grant("test.a:dish", 2).Succeeded && hold.Grant("test.a:bay").Succeeded, "Transfer stock");
            var gear = hold.Items;
            Check(hold.Install(gear[0], 1, 0).Succeeded && hold.Install(gear[1], 1, 1).Succeeded &&
                hold.Install(gear[2], 1, 0).Succeeded, "Prepare transfer");
            carrier.MissionId = "00112233445566778899aabbccddeeff";
            gear[0].Row.LastMission = carrier.MissionId;
            gear[0].Row.Data = "private";
            gear[0].Row.Cooldown = 7;
            gear[0].Row.History.Add(carrier.MissionId + " activated");
            var other = new Host { MissionId = "ffeeddccbbaa99887766554433221100" };
            var replica = new Loadout(other, null);
            using (var data = new MemoryStream())
            {
                using var writer = new BinaryWriter(data);
                Loadout.WriteShared(writer, hold);
                Loadout.WriteClocks(writer, hold);
                Check(!System.Text.Encoding.UTF8.GetString(data.ToArray()).Contains("private"), "Private data transmitted");
                data.Position = 0;
                using var reader = new BinaryReader(data);
                var restore = Loadout.PrepareShared(reader, replica);
                Check(replica.Items.Length == 0, "Early mutation of shared inventory");
                restore();
                var remote = replica.Find(gear[0].Key);
                Check(remote.Data == null && remote.LastMission == other.MissionId &&
                    remote.UsageHistory[0] == other.MissionId + " activated", "Wrong local attempt");
                Loadout.PrepareClocks(reader, replica)();
                Check(remote.Cooldown == 7, "Missing shared cooldown");
                remote.Row.Data = "local only";
                data.Position = 0;
                Loadout.PrepareShared(reader, replica)();
                Check(replica.Find(remote.Key) == remote && remote.Data == "local only" && remote.Cooldown == 7,
                    "Shared inventory replaced local data or handle");
            }
            carrier.Fail = true;
            Check(!hold.TransferShip(1, 2, 1).Succeeded && gear[0].HostId == 1 && gear[1].HostId == 1, "Transfer rollback");
            carrier.Fail = false;
            Check(hold.TransferShip(1, 2, 1).Succeeded && gear[0].HostId == 2 && !gear[1].IsInstalled &&
                gear[2].HostId == 1, "Transfer, overflow and fixed system");
        }
        var host = new Host();
        int hazardCount = 0;
        using (var timer = new HazardTimer(a, "test", t => hazardCount++, 1, 0.25f, 1, 2, 123))
        {
            timer.Tick(0.5f);
            Check(hazardCount == 0, "Early hazard");
            timer.Tick(0.5f);
            timer.Tick(1);
            Check(hazardCount == 1 && timer.Remaining == 1, "Hazard cooldown");
            timer.Tick(1);
            Check(hazardCount == 2 && timer.Occurrences == 2, "Hazard repeat");
            timer.Dispose();
            timer.Tick(10);
            Check(hazardCount == 2, "Stopped hazard");
        }
        using (var never = new HazardTimer(a, "never", t => hazardCount++, 0, 0, 0, 0, 123))
        {
            never.Tick(1);
            Check(hazardCount == 2 && never.IsCancelled && never.Checks == 1, "Probability zero");
        }
        var table = new LootTable(new LootEntry(null), new LootEntry(new Ingredient("test.a:metal", 2), 2));
        Check(table.Roll(12) == table.Roll(12), "Loot stream changed for identical seeds");
        var bag = new Loadout(host, null);
        const string metal = "test.a:metal", tool = "test.b:tool", cell = "test.a:cell";
        using var supplies = Equipment.Items.Register(a, "metal", new ItemSpec("Metal", price: 2, weight: 1.5f));
        var spec = new ItemSpec("Scanner", ItemKind.DroneUpgrade, salvage: 4,
            upgrade: new UpgradeSpec(2, true, 3, 4, 0.1f, 0.25f, repairPrice: 5, chargePrice: 2));
        using var registration = Equipment.Items.Register(b, "tool", spec);
        using var battery = Equipment.Modifications.Register(a, "cell", new ModificationSpec("Cell",
            item => item.Id == tool, maxStacks: 2, price: 1, extraCharges: 2, cooldownFactor: 0.5f));
        using var recipe = Equipment.Recipes.Register(b, "make", new Recipe(
            new[] { new Ingredient(metal, 2), new Ingredient(metal) }, new[] { new Ingredient(tool) }, 2));
        var events = new List<ItemOperation>();
        using var log = Equipment.Changed.Subscribe(a, e => events.Add(e.Operation));

        Check(bag.Buy(metal, 7).Succeeded && host.Balance == 86 && bag.TotalWeight == 10.5f, "Purchase");
        string original = host.Payload;
        Check(!bag.Craft("test.b:make", 3).Succeeded && bag.Count(metal) == 7 && host.Payload == original,
            "Duplicate ingredients overspent");
        host.Fail = true;
        Check(!bag.Craft("test.b:make").Succeeded && bag.Items.Length == 1 && bag.Count(metal) == 7 &&
            host.Balance == 86 && host.Payload == original, "Save failure leaked a change");
        host.Fail = false;
        Check(bag.Craft("test.b:make", 2).Succeeded && bag.Count(tool) == 2 && bag.Count(metal) == 1 &&
            host.Balance == 82 && events.Contains(ItemOperation.Crafted), "Recipe cost/yield");
        var first = bag.Items[1];
        var second = bag.Items[2];
        Check(bag.Install(first, 1, 0).Succeeded && bag.Install(second, 1, 1).Succeeded &&
            !bag.Install(first, 1, 1).Succeeded && bag.Install(first, 1, 1, true).Succeeded &&
            bag.At(ItemKind.DroneUpgrade, 1, 0) == second && first.Slot == 1, "Swap");
        Check(!bag.Activate(first).Succeeded && bag.Arm(first).Succeeded, "Arming");
        using (Equipment.Activating.Subscribe(b, e => e.Cancel("blocked")))
            Check(bag.Activate(first).Status == ActionStatus.Cancelled && first.Uses == 0, "Cancelled use");
        Check(bag.Modify(first, cell).Succeeded && bag.Modify(first, cell).Succeeded &&
            !bag.Modify(first, cell).Succeeded && first.Capacity == 6 && host.Balance == 80, "Stacking");
        Check(bag.Activate(first).Succeeded && first.IsActive && first.Charges == 5 && first.Cooldown == 1 &&
            !bag.Activate(first).Succeeded, "Effective stats");
        bag.Tick(1);
        Check(first.IsActive && first.Cooldown == 0 && bag.Cancel(first).Succeeded, "Cancel");
        Check(bag.Activate(first).Succeeded && first.Charges == 4, "Second use");
        bag.Tick(3);
        Check(!first.IsActive && events.Contains(ItemOperation.Expired), "Duration");
        host.Power = false;
        bag.Tick(0);
        Check(!first.IsPowered && !bag.Activate(first).Succeeded && events.Contains(ItemOperation.Unpowered), "Power");
        host.Power = true;
        bag.Tick(0);
        Check(bag.Travel(4).Succeeded && first.IsBroken && first.TravelDays == 4 && !bag.Activate(first).Succeeded, "Wear");
        Check(bag.Repair(first).Succeeded && first.Wear == 0 && bag.Recharge(first, 2).Succeeded &&
            first.Charges == 6 && host.Balance == 71, "Maintenance");
        Check(bag.Remove(second).Succeeded && bag.Dismantle(second).Succeeded && host.Balance == 75 &&
            bag.Find(second.Key) == null, "Dismantle");
        Check(bag.SetData(first, "s\nΩ").Succeeded && bag.Arm(first).Succeeded, "Payload");
        registration.Dispose();
        var restored = new Loadout(host, host.Payload);
        var orphan = restored.Find(first.Key);
        Check(orphan.IsMissing && orphan.IsInstalled && !restored.Activate(orphan).Succeeded &&
            !restored.Dismantle(orphan).Succeeded, "Missing provider");
        using var again = Equipment.Items.Register(b, "tool", spec);
        Check(!orphan.IsMissing && orphan.UsageHistory.Length == 2 && orphan.Capacity == 6 && orphan.Data == "s\nΩ" &&
            restored.Activate(orphan).Succeeded, "Provider recovery");
        restored.Tick(3);
        using var plating = Equipment.Modifications.Register(b, "plating", new ModificationSpec("Plating",
            item => true, ingredients: new[] { new Ingredient(metal) }));
        Check(restored.Modify(orphan, "test.b:plating").Succeeded && restored.Count(metal) == 0, "Modification inputs");
        using var faulty = Equipment.Items.Register(b, "bad", new ItemSpec("Unstable", ItemKind.ShipUpgrade,
            upgrade: new UpgradeSpec(failureChance: 0.3f)));
        Check(restored.Grant("test.b:bad").Succeeded, "Grant");
        var bad = restored.First("test.b:bad");
        Check(!restored.Modify(bad, cell).Succeeded && restored.Install(bad, 1, 0).Succeeded &&
            !restored.Activate(bad).Succeeded && bad.IsBroken, "Breakage");
        try { new Loadout(host, host.Payload + "\n" + host.Payload); throw new Exception("Duplicate item key"); }
        catch (InvalidDataException) { }
        host.Current = false;
        Check(!restored.Repair(bad).Succeeded, "Expired inventory");
        Console.WriteLine("Equipment, crafting, failure, provider removal and recovery checks passed.");
    }
}
