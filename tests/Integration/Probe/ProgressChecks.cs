using System;
using System.IO;
using DuskersAPI;

public sealed partial class Probe
{
    private int fresh, maps, resets, progressStep;
    private string runId;
    private int originalDrone;
    private int galaxySeed, firstStar;
    private const int ReplaySeed = 53121;

    private void SetupProgress()
    {
        Check(Api.Supports("progression") && Api.Supports("replays"), "progression patches");
        Campaign.MapReady.Subscribe(mod, player => maps++);
        Campaign.Started.Subscribe(mod, player =>
        {
            fresh++;
            player.Drones[0].DroneName = "APITEST";
            Ok(Cargo.Set(Supply.Scrap, 11), "startup scrap");
            Ok(DroneAbilities.Grant(DroneUpgradeType.Scanner, out var scanner), "starter gear");
            Ok(Cargo.Equip(player.Drones[0], 0, scanner), "starter slot");
            Log("starting roster " + fresh + " id " + Campaign.Id + " seed " + Campaign.UniverseSeed);
        });
        Campaign.ResetStarted.Subscribe(mod, request =>
        {
            Check(!Directory.Exists(ModdedRun.ProfileDirectory + "-Backups"), "unexpected reset backup");
            resets++;
        });
        if (scenario == "campaign-progress-reload")
        {
            Check(!Campaign.StartSeeded(482).Succeeded, "no replacement of an existing profile");
            GalaxyMapManager.PreserveData = true;
            MainMenu.LaunchGameFinal();
        }
        else
        {
            Check(!Campaign.StartSeeded(-1).Succeeded, "invalid seed");
            Ok(Campaign.StartSeeded(ReplaySeed), "seeded start");
        }
    }

    private bool CheckProgress(LocalPlayer player)
    {
        var first = player.Drones[0];
        Log("step " + progressStep + " fresh " + fresh + " map " + maps + " id " + Campaign.Id +
            " seed " + Campaign.UniverseSeed + "/" + Campaign.GalaxySeed + " tier " + Campaign.ThreatLevel +
            " first " + first.DroneName + " scrap " + player.Inventory.Scrap);
        Log("galaxy " + GalaxyProcessor.GalaxyFolderName + " first system " + GlobalSettings.GameState.StarSystems[0].InternalId);
        Check(Campaign.Mode == GameModeEnum.Normal && Campaign.Seeded && Campaign.UniverseSeed == ReplaySeed && Campaign.GalaxySeed != -1,
            "normal seeded campaign");
        Check(first.DroneName == "APITEST" && first.Upgrades[0] is ScannerUpgrade, "starting fleet");
        if (scenario == "campaign-progress-reload")
        {
            Check(File.ReadAllText(Path.Combine(Root, "replay.txt")) == Campaign.GalaxySeed + "/" +
                GlobalSettings.GameState.StarSystems[0].InternalId, "reloaded map seed");
            Check(maps == 1 && fresh == 0 && player.Inventory.Scrap == 7 && Campaign.Outcome == CampaignOutcome.Victory &&
                Campaign.EndReason == "Recovered beacon", "reload campaign");
            return true;
        }
        Check(maps == progressStep + 1 && resets == progressStep, "map and reset counts");
        switch (progressStep++)
        {
            case 0:
                runId = Campaign.Id;
                galaxySeed = Campaign.GalaxySeed;
                firstStar = GlobalSettings.GameState.StarSystems[0].InternalId;
                File.WriteAllText(Path.Combine(Root, "replay.txt"), galaxySeed + "/" + firstStar);
                originalDrone = first.InternalID;
                Check(fresh == 1 && player.Inventory.Scrap == 11, "startup stock");
                CheckDifficulty();
                using (Campaign.Resetting.Subscribe(mod, request => request.Cancel("wait")))
                    Check(Campaign.Reset(CampaignReset.Player).Status == ActionStatus.Cancelled, "cancel reset");
                Check(!Directory.Exists(ModdedRun.ProfileDirectory + "-Backups"), "no backup for cancellation");
                Ok(Cargo.Set(Supply.Scrap, 6), "before galaxy reset");
                Ok(Campaign.Reset(CampaignReset.Galaxy), "galaxy reset");
                return false;
            case 1:
                Check(runId == Campaign.Id && originalDrone == first.InternalID && fresh == 1 &&
                    player.Inventory.Scrap == 6 && Campaign.GalaxySeed == galaxySeed &&
                    GlobalSettings.GameState.StarSystems[0].InternalId == firstStar, "preserve player and layout on galaxy reset");
                Ok(Campaign.Reset(CampaignReset.Player), "reset fleet");
                return false;
            case 2:
                Check(runId == Campaign.Id && fresh == 2 && player.Inventory.Scrap == 11, "replace player");
                Ok(Campaign.Reset(CampaignReset.Universe, ReplaySeed), "seeded replay");
                return false;
            default:
                Check(Campaign.Id != runId && fresh == 3 && !Directory.Exists(ModdedRun.ProfileDirectory + "-Backups"), "new campaign identity");
                Check(Campaign.GalaxySeed == galaxySeed && GlobalSettings.GameState.StarSystems[0].InternalId == firstStar,
                    "replay generated a different galaxy");
                Ok(Cargo.Set(Supply.Scrap, 7), "saved amount");
                int ended = 0, days = 0;
                Campaign.DaysChanged.Subscribe(mod, d => days += d.After - d.Before);
                Campaign.Ended.Subscribe(mod, decision => ended++);
                int initial = Campaign.DaysAlive;
                Campaign.Evaluating.Subscribe(mod, decision =>
                {
                    if (decision.Days > initial) decision.Conclude(CampaignOutcome.Victory, "Recovered beacon");
                });
                player.AddDaysTraveled(2);
                Check(Campaign.Outcome == CampaignOutcome.Victory && Campaign.BestDays >= Campaign.DaysAlive &&
                    !Campaign.Evaluate().Succeeded && ended == 1 && days == 2, "victory and survival record");
                return true;
        }
    }

    private void CheckDifficulty()
    {
        var restore = Campaign.Difficulty;
        var custom = new DifficultyPreset
        {
            Scrap = ChallengeLevel.Hard, UpgradeWear = ChallengeLevel.Easy, Slime = SlimeDifficulty.Easy,
            Vents = false, Radiation = false, ObstaclesInStartRoom = true
        };
        DifficultyPreset.Presets.Register(mod, "test", custom);
        Ok(custom.Apply(), "apply preset");
        var current = Campaign.Difficulty;
        Check(current.Scrap == ChallengeLevel.Hard && current.UpgradeWear == ChallengeLevel.Easy &&
            current.Slime == SlimeDifficulty.Easy && !current.Vents && !current.Radiation && current.ObstaclesInStartRoom,
            "difficulty options");
        Ok(restore.Apply(), "restore difficulty");
        int threats = 0, known = 0;
        Campaign.ThreatChanged.Subscribe(mod, change => threats += change.After - change.Before);
        if (Campaign.ThreatLevel < 4)
        {
            Ok(Campaign.IncreaseThreat(), "raise difficulty");
            Check(threats == 1, "difficulty step");
        }
        Campaign.Discovered.Subscribe(mod, type => known++);
        foreach (var definition in DroneUpgradeFactory.UpgradeDefinitions)
        {
            if (Campaign.Knows(definition.Type)) continue;
            Ok(Campaign.Discover(definition.Type), "discover");
            Ok(Campaign.Discover(definition.Type), "repeat discovery");
            Check(known == 1 && Array.IndexOf(Campaign.KnownUpgrades, definition.Type) >= 0, "discovery event");
            break;
        }
    }
}
