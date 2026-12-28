using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private DoorHandle destination;
    private int leftDock, redocked;
    private int pumped;

    private void CheckCargo(LocalPlayer player)
    {
        Check(Cargo.Available && Cargo.Native == player.Inventory && Api.Supports("cargo"), "campaign cargo");
        int capacity = Cargo.Capacity;
        if (SessionProfile.Current == null)
        {
            bool refused = false;
            try { CampaignContent.RefreshCargo(); }
            catch (InvalidOperationException) { refused = true; }
            Check(refused, "session cargo refresh allowed in a solo campaign");
        }
        else
        {
            var original = player.Inventory;
            try
            {
                CampaignContent.RefreshCargo();
                player.Inventory = new Inventory(0, "PLAYER", false);
                CampaignContent.RefreshCargo();
                Check(Cargo.Capacity == 0, "prior session limit replaced zero");
                player.Inventory = new Inventory(capacity, "PLAYER", false);
                player.Inventory.InitialRefresh();
                Check(Cargo.Capacity == 0, "zero capacity lost on native reload");
            }
            finally
            {
                player.Inventory = original;
                CampaignContent.RefreshCargo();
            }
        }
        Check(Cargo.Capacity == capacity, "cargo refresh changed the live limit");
        int changes = 0, edits = 0;
        using (Cargo.Changed.Subscribe(mod, c =>
        {
            if (c.Inventory != player.Inventory) return;
            if (c.Resource.HasValue) changes++;
            else edits++;
        }))
        {
            foreach (Supply resource in Enum.GetValues(typeof(Supply)))
            {
                int amount = Cargo.Get(resource), next = amount > 0 ? amount - 1 : 1;
                Ok(Cargo.Set(resource, next), "set " + resource);
                Check(Cargo.Get(resource) == next, "resource " + resource);
                Ok(Cargo.Add(resource, amount - next), "restore " + resource);
                Check(!Cargo.Set(resource, -1).Succeeded && Cargo.Get(resource) == amount, "bound " + resource);
            }
            Check(changes == 10, "change count " + changes);
            Ok(Cargo.Resize(25), "cargo resize");
            Check(Cargo.Capacity == 25, "capacity");
            var drone = player.Drones.Find(d => d.Upgrades.Exists(u => u != null));
            int slot = drone.Upgrades.FindIndex(u => u != null);
            var module = drone.Upgrades[slot];
            int before = Cargo.Items.Length;
            Ok(Cargo.Unequip(drone, slot), "uninstall");
            Check(drone.Upgrades[slot] == null && Cargo.Items.Length == before + 1 && !Cargo.Resize(0).Succeeded,
                "transfer to full cargo");
            Ok(Cargo.Equip(drone, slot, module), "reinstall");
            Check(drone.Upgrades[slot] == module && Cargo.Items.Length == before && edits >= 3, "transfer from cargo");
            Check(!Cargo.Discard(module).Succeeded, "cannot discard installed equipment");
            Ok(Cargo.Set(Supply.Rations, 7), "rations");
            Log("cargo " + changes + " supply changes, " + edits + " item or capacity changes");
        }
    }

    private void CheckPumps()
    {
        int pumps = 0, extracted = 0;
        using (Cargo.FuelCollected.Subscribe(mod, gatherer => extracted++))
        {
            var drone = Array.Find(World.Drones, d => d.Native.Upgrades.Exists(u => u is GathererUpgrade));
            foreach (var room in World.Rooms)
            {
                foreach (var pump in room.ItemsOfType<FuelAccess>())
                {
                    var previous = drone.Native.CurrentRoom;
                    drone.Native.CurrentRoom = room.Native;
                    int charge = drone.PropulsionFuel, cells = drone.JumpFuel;
                    pump.countPropulsionFuel = 2;
                    pump.countJumpFuel = 1;
                    Check(!drone.Extract(pump, 3, 0).Succeeded, "overdraw pump");
                    Ok(drone.Extract(pump, 1, 1), "extract");
                    Check(pump.countPropulsionFuel == 1 && pump.countJumpFuel == 0 &&
                        drone.PropulsionFuel == charge + 1 && drone.JumpFuel == cells + 1, "fuel transferred");
                    drone.Native.CurrentRoom = previous;
                    pumps++;
                }
            }
        }
        Check(extracted == pumps * 2, "fuel events " + extracted);
        pumped = pumps;
        Log("tested " + pumps + " fuel access points");
    }

    private void TryDock()
    {
        foreach (var room in World.Rooms)
        {
            Ok(room.Discover(), "discover");
            Ok(room.SetVisible(true), "visibility");
        }
        World.Undocking.Subscribe(mod, d => leftDock++);
        World.Docked.Subscribe(mod, d => redocked++);
        destination = Array.Find(World.Doors, d => d.IsAirlock && !d.IsDocked);
        if (destination != null)
        {
            Log("docking at " + destination.Label + " visible " + destination.Native.corridor.IsVisible +
                " schematic " + destination.Native.corridor.onSchematic);
            Ok(destination.Dock(), "redock");
        }
        else Log("single airlock");
    }
}
