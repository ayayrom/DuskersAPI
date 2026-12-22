using System;
using DuskersAPI;

public sealed partial class Probe
{
    private int generated, populated;
    private int initialSeed;
    private static DungeonConfigurationManager.DungeonHelper.DungeonRoomConfigRoom densitySample;
    private static float props, debris;
    private static bool densityApplied;

    [HarmonyLib.HarmonyPatch(typeof(DungeonManager), "RandomlyPlaceLoot")]
    private static class ObserveDensity
    {
        private static void Prefix()
        {
            densityApplied = densitySample != null && densitySample.propFactor == 0 &&
                densitySample.debrisFactor == debris * 0.5f;
        }
    }
    private void ConfigureGeneration(DungeonInfo ship)
    {
        Check(Api.Supports("generation"), "generator hooks");
        var defs = ShipGeneration.Definitions(ship.DungeonType);
        Check(defs.Length != 0, "class catalogue");
        Check(!ShipGeneration.UseClass(ship, "invalid", "x").Succeeded, "class validation");
        Ok(ShipGeneration.UseClass(ship, ship.Definition.Key.name, ship.Class), "native ship class");
        Log("classes " + defs.Length + " current " + ship.DisplayName + " type " + ship.DungeonType);
        Ok(ShipGeneration.Infest(ship, 12, 0, 1, 0, 1), "seeded infestations");
        Check(ship.InfestationTypeCountValue == 2 && ship.InfestationType.Contains(ShipInfestationType.Brute) &&
            ship.InfestationType.Contains(ShipInfestationType.PatrolBot), "infestation probability");
        Ok(ShipGeneration.Infest(ship, 12, 0, 0, 0, 0), "remove infestations");
        Check(ship.InfestationTypeCountValue == 0, "infestation reset");
        Ok(ShipGeneration.Generate(ship), "select generated ship");
        var report = Derelicts.Inspect(ship);
        Check(report.MinimumScrap >= 0 && report.MaximumScrap >= report.MinimumScrap &&
            report.MaximumDrones >= report.MinimumDrones && report.MaximumScrapPerRoom >= report.MinimumScrapPerRoom,
            "configured salvage ranges");
        mod.Patch(typeof(ObserveDensity));
        ShipGeneration.Configuring.Subscribe(mod, rules =>
        {
            if (rules.Ship != ship) return;
            Log("native generation " + rules.Width + " x " + rules.Height);
            initialSeed = DungeonManager.SeedScrap;
            generated++;
            rules.Size(30, 22);
            densitySample = ship.Definition.Key.propertyHeader.dungeonRoomConfig.roomTileList[0];
            props = densitySample.propFactor;
            debris = densitySample.debrisFactor;
            rules.Obstacles(0, 0.5f);
            rules.LayoutSeed = 761241;
            rules.SalvageSeed = 389;
            rules.Devices(extraAirlocks: 2, powerGrids: 2, fuelAccesses: 1,
                terminalRatio: 0.35f, defenseChance: 0, roomsPerVent: 6);
            rules.Salvage(drones: 1, disabledChance: 1, visible: 4, hidden: 2);
        });
        ShipGeneration.Populating.Subscribe(mod, rules => { if (World.IsLoaded && rules.Ship == ship) populated++; });
    }

    private void CheckGeneration()
    {
        var tiles = DungeonGenerator.GetInstance().tiles;
        var settings = GlobalSettings.GameState.ThePlayer.CurrentDungeonProperty;
        var locks = Array.FindAll(World.Doors, d => d.IsAirlock);
        Log("generation " + generated + " / " + populated + ", grid " + tiles.GetLength(0) + " x " + tiles.GetLength(1) +
            " salvage drones " + World.SalvageDrones.Length + " locks " + locks.Length + " requested " + settings.airlockMax);
        Check(generated == 1 && populated == 1 && tiles.GetLength(0) == 30 && tiles.GetLength(1) == 22, "generation callbacks and dimensions");
        Check(settings.hasAirlock && settings.airlockMax == 2 && settings.droneQtyMin == 1 &&
            settings.rationVisibleMax == 4 && settings.rationHiddenMin == 2, "native properties");
        Check(locks.Length >= 2 && World.SalvageDrones.Length == 1, "airlock and drone placement");
        var loot = Loot.All;
        Log("generated loot " + loot.Length + " hidden " + Array.FindAll(loot, item => item.Hidden).Length);
        Check(loot.Length == 6 && Array.FindAll(loot, item => item.Hidden).Length == 2, "scrap placement");
        Check(DungeonManager.SeedScrap == initialSeed, "seed leaked across generations");
        Check(densityApplied && densitySample.propFactor == props && densitySample.debrisFactor == debris,
            "density changes scoped to generation");
    }
}
