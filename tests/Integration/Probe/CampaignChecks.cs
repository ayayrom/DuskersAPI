using System;
using System.Reflection;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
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
                GameSaveFile.Save("WS_NEVRVWD_TUT", true);
                GameSaveFile.Save("VIEWED_TUT", true);
                GalaxyMapManager.PreserveData = scenario != "campaign";
                MainMenu.LaunchGameFinal();
                break;
            case 1:
                if (map == null || player == null || player.CurrentDockedDungeon == null || map.SelectedDungeon == null) return;
                Log("campaign " + Campaign.Id + " drones " + player.Drones.Count +
                    " selected " + map.SelectedDungeon.Name + " docked " + player.CurrentDockedDungeon.Name +
                    " parent " + (player.CurrentDockedDungeon.Parent != null) + " system " + (player.CurrentStarSystem != null));
                Check(Campaign.Id != null && player.Drones.Count > 0, "campaign generation");
                typeof(GalaxyMapManager).GetMethod("BoardOrTravelButtonPressed", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(map, null);
                break;
            case 2:
                if (frames < 180) return;
                CheckCargo(player);
                Log("boarding " + map.SelectedDungeon.Name + " docked " + player.CurrentDockedDungeon.Name + " map " + map.CurrentMapState);
                // Unity can leave unvisited systems' visual lists null in batch mode.
                // Native Ready iterates every node while unsubscribing the UI.
                foreach (var system in GlobalSettings.GameState.StarSystems)
                    if (system.galaxyNode != null && system.galaxyNode.DungeonNodes == null)
                        system.galaxyNode.DungeonNodes = new System.Collections.Generic.List<DungeonNode>();
                typeof(GalaxyMapManager).GetMethod("ReadyButtonPressed", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(map, null);
                break;
            case 3:
                if (Mission.Current == null || ConsoleWindow3.Instance == null || frames < 120) return;
                if (!Mission.Current.HasStarted) DungeonManager.Instance.StartMission(true);
                break;
            case 4:
                if (Mission.Current == null || !Mission.Current.HasStarted || frames < 250) return;
                Log("boarded " + Mission.Current.Rooms.Count + " rooms " + Mission.Current.Drones.Count + " drones");
                CheckPumps();
                TryDock();
                break;
            case 5:
                if (frames < 60 || BoardingShip.Instance.IsRedockingShip) return;
                if (destination != null)
                {
                    Check(destination.IsDocked && leftDock > 0 && redocked > 0, "redock events " + leftDock + " / " + redocked);
                    Log("redocked at " + destination.Label);
                }
                Finish("PASS");
                return;
        }
        Log("campaign phase " + ++phase);
        frames = 0;
    }
}
