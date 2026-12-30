using System;
using DuskersAPI;
using HarmonyLib;
using UnityEngine;

public sealed partial class Probe
{
    [HarmonyPatch(typeof(LogUI), "PumpUpdate")]
    private static class ReadLogs
    {
        private static bool Prefix(LogUI __instance, ref bool __result)
        {
            if (!World.IsLoaded) return true;
            Log("closing mission log " + __instance.Tag);
            __instance.CloseWindow();
            __result = true;
            return false;
        }
    }

    private void CampaignStep()
    {
        var map = GalaxyMapManager.Instance;
        var player = GlobalSettings.GameState == null ? null : GlobalSettings.GameState.ThePlayer;
        if (frames == 100 || frames % 1000 == 0)
            Log("scene " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name +
                " map " + (map == null ? "-" : map.CurrentMapState.ToString()) +
                " ship " + (player == null || player.CurrentDockedDungeon == null ? "-" : player.CurrentDockedDungeon.Name));
        switch (phase)
        {
            case 0:
                if (MainMenu.Instance == null || MenuPanelUI.Instance == null || frames < 80) return;
                if (scenario == "campaign-cooperation-reload")
                {
                    receiving = true;
                    scenario = "campaign-cooperation";
                }
                if (scenario == "campaign-cooperation")
                {
                    StartSharedCampaign();
                    break;
                }
                GameSaveFile.Save("WS_NEVRVWD_TUT", true);
                GameSaveFile.Save("VIEWED_TUT", true);
                if (scenario.StartsWith("campaign-records"))
                {
                    PrepareRecords();
                    break;
                }
                if (scenario.StartsWith("campaign-maps"))
                {
                    SetupMaps();
                    break;
                }
                if (scenario.StartsWith("campaign-progress"))
                {
                    SetupProgress();
                    break;
                }
                if (scenario.StartsWith("campaign-story")) PrepareStory();
                GalaxyMapManager.PreserveData = scenario == "campaign-missing" || scenario == "campaign-restored" ||
                    scenario == "campaign-story-reload" || scenario == "campaign-workshop-reload";
                MainMenu.LaunchGameFinal();
                break;
            case 1:
                if (map == null || player == null || player.CurrentDockedDungeon == null || map.SelectedDungeon == null) return;
                if (scenario == "campaign-screens")
                {
                    if (frames < 240) return;
                    OpenPanels();
                    phase = 79;
                    break;
                }
                if (scenario.StartsWith("campaign-records"))
                {
                    if (frames < 240) return;
                    if (scenario.EndsWith("reload"))
                    {
                        CheckScoreReload();
                        Finish("PASS");
                        return;
                    }
                    CheckPoints();
                }
                if (scenario.StartsWith("campaign-story"))
                {
                    if (frames < 240) return;
                    CheckStory();
                    phase = 69;
                    break;
                }
                if (scenario.StartsWith("campaign-maps"))
                {
                    if (frames < 240) return;
                    CheckMaps();
                    phase = 49;
                    break;
                }
                if (scenario.StartsWith("campaign-progress"))
                {
                    if (frames < 240) return;
                    if (CheckProgress(player)) Finish("PASS");
                    else frames = 0;
                    return;
                }
                if (scenario.StartsWith("campaign-workshop"))
                {
                    if (frames < 240) return;
                    CheckWorkshop(player);
                    Finish("PASS");
                    return;
                }
                if (scenario == "campaign-trade")
                {
                    if (frames < 240) return;
                    CheckMarket(player, map);
                    Finish("PASS");
                    return;
                }
                if (scenario == "campaign-travel")
                {
                    if (frames < 240) return;
                    StartTrip(player);
                    phase = 19;
                    break;
                }
                Log("campaign " + Campaign.Id + " drones " + player.Drones.Count +
                    " selected " + map.SelectedDungeon.Name + " docked " + player.CurrentDockedDungeon.Name +
                    " parent " + (player.CurrentDockedDungeon.Parent != null) + " system " + (player.CurrentStarSystem != null));
                Check(Campaign.Id != null && player.Drones.Count > 0, "campaign generation");
                if (scenario == "campaign-missing" || scenario == "campaign-restored")
                {
                    CheckSavedEquipment(player);
                    Finish("PASS");
                    return;
                }
                if (scenario == "campaign-boarding") CheckSurvey(map.SelectedDungeon);
                if (scenario == "campaign-cooperation") CheckSharedMap();
                Ok(Boarding.Open(), "boarding panel");
                break;
            case 2:
                if (frames < 180) return;
                CheckCargo(player);
                EquipCampaign(player);
                mod.Patch(typeof(ReadLogs));
                if (scenario == "campaign-takeover")
                {
                    PrepareBoard(map.SelectedDungeon);
                    PrepareTakeover(player);
                }
                if (scenario == "campaign-board" || scenario.StartsWith("campaign-systems-")) PrepareBoard(map.SelectedDungeon);
                if (scenario.StartsWith("campaign-systems-")) ConfigureSystems(map.SelectedDungeon);
                if (scenario == "campaign-orders")
                {
                    PrepareBoard(map.SelectedDungeon);
                    PrepareOrders(player);
                }
                if (scenario == "campaign-abilities" || scenario == "campaign-drops")
                {
                    PrepareBoard(map.SelectedDungeon);
                    PrepareAbilities(player);
                }
                if (scenario == "campaign-generated")
                {
                    ConfigureGeneration(map.SelectedDungeon);
                }
                Log("boarding " + map.SelectedDungeon.Name + " docked " + player.CurrentDockedDungeon.Name + " map " + map.CurrentMapState);
                if (scenario == "campaign-boarding")
                {
                    PrepareBoard(map.SelectedDungeon);
                    CheckRoster(player);
                    break;
                }
                if (scenario == "campaign-cooperation") CheckSharedBoard(map.SelectedDungeon);
                Ok(Boarding.Ready(), "board");
                break;
            case 3:
                if (Mission.Current == null || ConsoleWindow3.Instance == null || frames < 120) return;
                if (scenario == "campaign-cooperation")
                {
                    Check(briefings == 1, "suppress opening log");
                    Ok(MissionControl.CompleteBriefing(), "finish suppressed briefing");
                    Check(!MissionControl.CompleteBriefing().Succeeded && !GlobalSettings.ShowingGameOverlayWindow,
                        "duplicate briefing completion");
                }
                if (!Mission.Current.HasStarted) Ok(MissionControl.Start(true), "mission start");
                if (scenario == "campaign" && (frames < 320 || !CheckRevisit())) return;
                break;
            case 4:
                if (Mission.Current == null || !Mission.Current.HasStarted || frames < 250) return;
                Log("boarded " + Mission.Current.Rooms.Count + " rooms " + Mission.Current.Drones.Count + " drones");
                CheckMission();
                if (scenario == "campaign-cooperation")
                {
                    SpawnForCheckpoint();
                    phase = 118;
                    break;
                }
                if (scenario == "campaign-allocations")
                {
                    CheckAllocations();
                    Finish("PASS");
                    return;
                }
                if (scenario == "campaign-examples" || scenario == "campaign-packages")
                {
                    StartExamples();
                    phase = 109;
                    break;
                }
                if (scenario == "campaign-assets")
                {
                    StartAssets();
                    StartAudio();
                    phase = 99;
                    break;
                }
                if (scenario == "campaign-views")
                {
                    StartViews();
                    phase = 89;
                    break;
                }
                if (scenario == "campaign-records")
                {
                    CheckMissionPoints();
                    phase = 71;
                    break;
                }
                if (scenario == "campaign-takeover")
                {
                    CheckTakeover();
                    phase = 59;
                    break;
                }
                if (scenario == "campaign-boarding")
                {
                    CheckDeployment();
                    CheckHints();
                    phase = 70;
                    break;
                }
                if (scenario == "campaign-orders")
                {
                    worker = World.FindDroneById(carriers[0]);
                    fuelSource = Array.Find(World.Rooms, r => r.ItemsOfType<FuelAccess>().Length > 0)
                        .ItemsOfType<FuelAccess>()[0];
                    Ok(MissionControl.SetSpeed(2), "gather speed");
                    BeginNativeGather(true);
                    phase = 127;
                    break;
                }
                if (scenario == "campaign-drops")
                {
                    CheckDrops();
                    phase = 39;
                    break;
                }
                if (scenario == "campaign-abilities")
                {
                    CheckAbilities();
                    phase = 41;
                    break;
                }
                if (scenario.StartsWith("campaign-systems-"))
                {
                    CheckSystems();
                    phase = scenario.EndsWith("power") ? 31 : 29;
                    break;
                }
                if (scenario == "campaign-board") CheckBoard();
                if (scenario == "campaign-generated") CheckGeneration();
                UseEquipment();
                CheckPumps();
                TryDock();
                break;
            case 5:
                if (frames < 60 || BoardingShip.Instance.IsRedockingShip) return;
                if (!EquipmentFinished()) return;
                if (destination != null)
                {
                    Check(destination.IsDocked && leftDock > 0 && redocked > 0, "redock events " + leftDock + " / " + redocked);
                    Log("redocked at " + destination.Label);
                    boardGoal = true;
                }
                SpawnEnemies();
                FireWeapons();
                break;
            case 6:
                if (frames < 12 || !ShotsComplete()) return;
                EnemyBehaviors();
                break;
            case 7:
                if (frames < 12) return;
                AreaDamage();
                FinishEnemies();
                break;
            case 8:
                if (frames < 24) return;
                GatherDrop();
                TestHazards();
                break;
            case 9:
                if (!HazardsComplete()) return;
                Ok(MissionControl.SetSpeed(3), "extraction speed");
                var result = MissionControl.Extract();
                if (!result.Succeeded) Ok(MissionControl.Extract(), "exit after warning");
                break;
            case 10:
                if (frames % 180 == 0 && DungeonManager.Instance != null)
                    Log("exit " + DungeonManager.Instance.IsExiting + " paused " + GlobalSettings.IsGamePaused + " window " + GameplayManager.Instance.WindowState);
                if (map == null || map.SelectedDungeon == null || frames < 90) return;
                Check(Cargo.Get(Supply.Rations) == 8 && Cargo.Capacity == 25, "saved stock on the map");
                CheckReport();
                Check(hazardsReady && pending.IsCancelled, "timer cleared on unload");
                if (scenario == "campaign-board")
                    Check(boardGoal && boardEnds == 1 && Boards.Current == null, "scenario finished once then unloaded");
                Check(delivered == 2 && Equipment.Current.Count(mod.ContentIdFor("part")) == 2 &&
                    MissionControl.Last.ScrapCollected == 1, "custom salvage delivery " + delivered);
                SaveCampaignIdentity(player);
                Finish("PASS");
                return;
            case 20:
                if (Travel.InTransit != null || frames < 40) return;
                CheckLocalTrip(map, player);
                break;
            case 21:
                if (map.CurrentMapState != GalaxyMapState.StarSystems || frames < 120) return;
                var routes = Travel.Routes(true, true);
                Check(routes.Length > 0, "reachable systems");
                Array.Sort(routes, (left, right) => left.Distance.CompareTo(right.Distance));
                CheckJumpVeto(player, routes);
                Ok(Travel.Jump(routes[0].System), "jump to star");
                break;
            case 22:
                if (Travel.InTransit != null || frames < 60) return;
                CheckJump(player);
                break;
            case 23:
                if (Travel.InTransit != null || frames < 60) return;
                Check(tripsEnded == 3 && lastTrip.IsGateLink && lastTrip.DaysSpent == 0 && lastTrip.FuelSpent == 0 &&
                    player.CurrentStarSystem == firstSystem && Fleet.History().Length == 3, "free gate link");
                Log("gate return, three recorded flights");
                StartGateTrip();
                break;
            case 24:
                if (Travel.InTransit != null || frames < 60) return;
                Ok(Maps.SwitchTo(GalaxyMapState.Dungeons), "open stargate system");
                break;
            case 25:
                if (Travel.IsMoving || frames < 100) return;
                DockAtGate(player);
                break;
            case 26:
                if (Travel.InTransit != null || frames < 60) return;
                CheckGateTravel(player);
                Finish("PASS");
                return;
            case 30:
                if (!WaitForTransport()) return;
                ReturnByTransporter();
                break;
            case 31:
                if (!ShipSystems.TransportReady || frames < 50) return;
                CheckWeapons();
                break;
            case 32:
                if (frames < 100) return;
                if (scenario.EndsWith("collector")) Check(recovered > 0, "ejected salvage");
                Finish("PASS");
                return;
            case 40:
                if (frames < 20) return;
                CheckRetrieval();
                break;
            case 41:
                if (frames < 30) return;
                Finish("PASS");
                return;
            case 128:
                if (!CheckNativeGather(true)) return;
                BeginNativeGather(false);
                break;
            case 129:
                if (!CheckNativeGather(false)) return;
                BeginOrders();
                break;
            case 130:
                if (!CheckOrders()) return;
                break;
            case 131:
                if (!CheckPry()) return;
                break;
            case 132:
                if (!CheckGathering()) return;
                break;
            case 133:
                if (!CheckHardwareTow()) return;
                break;
            case 134:
                if (!CheckGatherStop()) return;
                break;
            case 135:
                if (!CheckGatherRestart()) return;
                break;
            case 136:
                if (!CheckGatherQueue()) return;
                Finish("PASS");
                return;
            case 119:
                if (frames < 8) return; // Native brains are initialized in Start.
                CheckCheckpointLimits();
                CheckFlags();
                CheckTransferredMission();
                CaptureSharedMission();
                break;
            case 120:
                if (frames < 20) return;
                CheckReplica();
                break;
            case 121:
                if (!CheckResumedShot()) return;
                Finish("PASS");
                return;
            case 110:
                if (frames < 8) return;
                CheckExampleDisplay();
                break;
            case 111:
                if (map == null || map.SelectedDungeon == null || ++exampleMapFrames < 3) return;
                CheckExampleUnload();
                Finish("PASS");
                return;
            case 100:
                if (frames < 12 || WaitAudio()) return;
                FinishAssets();
                break;
            case 101:
                // OnLevelWasLoaded releases the assets. Object.Destroy completes at the end of that frame.
                if (map == null || map.SelectedDungeon == null || ++assetMapFrames < 3) return;
                VerifyAssetUnload();
                VerifyAudioUnload();
                break;
            case 102:
                if (frames < 3) return;
                Check(stored == null, "persistent asset survived disposal");
                Log("scene and shared assets released");
                Finish("PASS");
                return;
            case 90:
                if (frames < 40) return;
                CheckViews();
                break;
            case 91:
                if (frames < 300 && (lost == 0 || !GameplayManager.Instance.videoSignalMissingObject.activeSelf)) return;
                CheckLoss();
                break;
            case 92:
                if (frames < 400 && (online == 0 || GameplayManager.Instance.videoSignalMissingObject.activeSelf)) return;
                CheckSignalReturn();
                break;
            case 93:
                if (map == null || map.SelectedDungeon == null || frames < 90) return;
                VerifyViewUnload();
                Finish("PASS");
                return;
            case 80:
                if (frames < 25) return;
                CheckInventoryPanel();
                break;
            case 81:
                if (frames < 20) return;
                CheckLanguage();
                break;
            case 82:
                if (frames < 40) return;
                CheckPanelClosed();
                Ok(Boarding.Open(), "open boarding");
                break;
            case 83:
                if (frames < 90) return;
                CheckBoardingPanel();
                Finish("PASS");
                return;
            case 72:
                if (map == null || map.SelectedDungeon == null || frames < 90) return;
                VerifyScores();
                Finish("PASS");
                return;
            case 71:
                if (hints == 0 && frames < 600) return;
                VerifyHints();
                Finish("PASS");
                return;
            case 70:
                if (frames < 10) return;
                CheckJournal();
                Finish("PASS");
                return;
            case 60:
                if (frames % 300 == 0 && DungeonManager.Instance != null)
                    Log("commandeer " + DungeonManager.Instance.IsExiting + " " + GameplayManager.Instance.WindowState);
                if (map == null || player == null || map.SelectedDungeon == null || frames < 90) return;
                CheckTransfer(player);
                Finish("PASS");
                return;
            case 50:
                if (frames < 50) return;
                Check(Maps.SelectedSystem == extra, "selected extra");
                Log("marker at " + marker.Position + " visible " + marker.Visible);
                Check(marker.Visible && marker.Label.text == "Signal" && marker.Icon.enabled, "galaxy marker");
                Ok(Maps.Preview(extra), "preview");
                break;
            case 51:
                if (frames < 60 || Travel.IsMoving && frames < 240) return;
                CheckPreview();
                break;
            case 52:
                if (frames < 60) return;
                CheckMapReturn();
                Finish("PASS");
                return;
            case 42:
                if (frames < 30 || shotsRedirected == 0 && frames < 120) return;
                CheckTurret();
                Finish("PASS");
                return;
        }
        Log("campaign phase " + ++phase);
        frames = 0;
    }
}
