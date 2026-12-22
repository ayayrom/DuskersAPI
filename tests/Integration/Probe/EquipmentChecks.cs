using System;
using System.IO;
using DuskersAPI;

public sealed partial class Probe
{
    private const string supplier = "test.duskers.supplier:";
    private int expired, activations;
    private const string droneNote = "Watch left door\nBay 2 | \u03a9";
    private static string IdentityPath => Path.Combine(Root, "campaign-identity.txt");

    private void EquipCampaign(LocalPlayer player)
    {
        var bag = Equipment.Current;
        Check(bag != null && bag.IsCurrent && Api.Supports("equipment"), "equipment startup");
        Ok(bag.Grant(supplier + "spool", 5), "materials");
        Ok(bag.Craft(supplier + "wind"), "craft");
        var beacon = bag.First(supplier + "beacon");
        var drone = player.Drones[0];
        int notes = 0;
        Fleet.NoteChanged.Subscribe(mod, change => { if (change.DroneId == drone.InternalID) notes++; });
        Ok(Fleet.SetNote(drone.InternalID, "test"), "map note");
        Ok(Fleet.SetNote(drone.InternalID, null), "erase note");
        Ok(Fleet.SetNote(drone.InternalID, droneNote), "multiline note");
        Check(notes == 3 && Fleet.Note(drone.InternalID) == droneNote && Fleet.History().Length == 0, "fresh fleet");
        Log("equipment on drone " + drone.InternalID + " ship " + player.MyShip.InternalId +
            " slots " + player.MyShip.ShipUpgradeSlots);
        Ok(bag.Install(beacon, drone.InternalID, 0), "drone mount");
        Ok(bag.SetData(beacon, "custom | payload\nΩ"), "custom metadata");
        Ok(bag.Modify(beacon, supplier + "battery"), "modification");
        Ok(bag.Arm(beacon), "arm");
        Ok(bag.Grant(supplier + "bay"), "system");
        var system = bag.First(supplier + "bay");
        Ok(bag.Install(system, player.MyShip.InternalId, 0), "permanent installation");
        Check(!bag.Remove(system).Succeeded, "permanent system removal");
        if (player.MyShip.ShipUpgradeSlots > 0)
        {
            Ok(bag.Grant(supplier + "dish"), "ship upgrade");
            Ok(bag.Install(bag.First(supplier + "dish"), player.MyShip.InternalId, 0), "ship installation");
        }
    }

    private void UseEquipment()
    {
        var bag = Equipment.Current;
        var beacon = bag.First(supplier + "beacon");
        Check(beacon.IsInstalled && beacon.IsPowered && beacon.IsArmed && beacon.Capacity == 5 &&
            World.FindDroneById(beacon.HostId) != null, "beacon transferred");
        Check(World.FindDroneById(beacon.HostId).Note == droneNote, "mission drone note");
        Equipment.Changed.Subscribe(mod, change =>
        {
            if (change.Item != beacon) return;
            if (change.Operation == ItemOperation.Expired) expired++;
            if (change.Operation == ItemOperation.Activated) activations++;
        });
        Ok(bag.Activate(beacon, World.BoardingRoom), "activate");
        Check(beacon.IsActive && beacon.Charges == 4 && !bag.Activate(beacon).Succeeded, "charge and cooldown");
    }

    private bool EquipmentFinished()
    {
        var item = Equipment.Current.First(supplier + "beacon");
        if (item.Cooldown > 0) return false;
        Check(!item.IsActive && activations == 1 && expired == 1 && item.Wear > 0, "timed equipment events");
        return true;
    }

    private void SaveCampaignIdentity(LocalPlayer player)
    {
        var beacon = Equipment.Current.First(supplier + "beacon");
        CheckFleet(beacon.HostId, beacon.LastMission);
        File.WriteAllLines(IdentityPath, new[] { Campaign.Id, beacon.Key, player.MyShip.Name,
            player.CurrentDockedDungeon.Name, player.Drones.Count.ToString(), beacon.LastMission });
    }

    private void CheckFleet(int id, string missionId)
    {
        var flights = Fleet.History(id);
        Check(Fleet.Note(id) == droneNote && flights.Length > 0, "stored fleet note and flights " + flights.Length);
        var last = flights[flights.Length - 1];
        Check(last.MissionId == missionId && last.Outcome == MissionOutcome.Extracted &&
            last.ScrapCollected == 1 && last.Includes(id), "mission history");
        Log("fleet note and " + flights.Length + " flights for " + id);
    }

    private void CheckSavedEquipment(LocalPlayer player)
    {
        var identity = File.ReadAllLines(IdentityPath);
        var bag = Equipment.Current;
        var item = bag.Find(identity[1]);
        CheckFleet(item.HostId, identity[5]);
        Check(Campaign.Id == identity[0] && player.MyShip.Name == identity[2] &&
            player.CurrentDockedDungeon.Name == identity[3] && player.Drones.Count.ToString() == identity[4],
            "restored fleet identity " + Campaign.Id);
        Check(bag.Count(supplier + "spool") == 3 && item.IsInstalled && item.Uses == 1 && item.LastMission == identity[5] &&
            item.Data == "custom | payload\nΩ" && item.Charges == 4 && item.Stacks(supplier + "battery") == 1 &&
            Cargo.Get(Supply.Rations) == 8 && Cargo.Capacity == 25, "restored custom campaign properties");
        if (scenario == "campaign-missing")
        {
            Check(item.IsMissing && !bag.Activate(item).Succeeded && item.MissingModifications.Length == 1,
                "missing item safe fallback");
            Check(ModdedRun.CompatibilityWarning != null && ModdedRun.CompatibilityWarning.Contains("test.duskers.supplier") &&
                ModdedRun.BackupDirectory != null && ModdedRun.Backups.Length == 1, "supplier backup");
            Ok(Cargo.Set(Supply.Rations, 90), "change campaign");
            Ok(bag.Remove(item), "store missing orphan");
            ModdedRun.ScheduleRestore(ModdedRun.Backups[0]);
            Log("continued campaign with missing supplier, queued full backup");
        }
        else
        {
            Check(ModdedRun.RestoredFrom != null && !item.IsMissing && item.MissingModifications.Length == 0 &&
                item.Capacity == 5 && item.IsArmed && item.UsageHistory.Length == 1 &&
                player.Drones.Exists(d => d.InternalID == item.HostId), "restored provider");
            Ok(bag.Activate(item), "reactivated restored upgrade");
            Log("recovered the campaign, materials and active provider");
        }
    }
}
