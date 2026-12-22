using System;
using System.IO;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private StarSystemInfo extra, home;
    private DungeonInfo originalDock;
    private ScreenMarker marker;
    private GalaxyLayout oldLayout;
    private int views, pins, draws, costBefore;

    private void SetupMaps()
    {
        Check(Api.Supports("maps"), "map hooks");
        Maps.Building.Subscribe(mod, layout =>
        {
            oldLayout = layout;
            var stars = layout.Systems;
            for (int x = -250; x < 300; x += 60)
            {
                var position = new Vector2(x, 100);
                if (!layout.Bounds.Contains(position) || Array.Exists(stars, s => Vector2.Distance(s.Coordinates, position) < 25)) continue;
                Ok(layout.AddSystem(mod.ContentIdFor("test"), "Signal", position, out extra,
                    derelicts: 2, stations: 1, outposts: 1, traders: 1, min: 0.6f, max: 0.9f), "add system");
                Check(!layout.AddSystem(mod.ContentIdFor("repeat"), "Duplicate", position, out _).Succeeded, "overlap check");
                Log("created system " + extra.GroupKey + " among " + layout.Systems.Length);
                break;
            }
        });
        Maps.ViewChanged.Subscribe(mod, change => views++);
        Maps.Drawing.Subscribe(mod, canvas =>
        {
            draws++;
            if (canvas.View == GalaxyMapState.StarSystems && canvas.Pin(extra, "Signal", Color.white)) pins++;
        });
        if (scenario == "campaign-maps") Ok(Campaign.StartSeeded(53121), "seed map");
        else
        {
            GalaxyMapManager.PreserveData = true;
            MainMenu.LaunchGameFinal();
        }
    }

    private void CheckMaps()
    {
        home = Maps.CurrentSystem;
        originalDock = GlobalSettings.GameState.ThePlayer.CurrentDockedDungeon;
        costBefore = Cargo.Get(Supply.Jump);
        Check(Maps.View == GalaxyMapState.Dungeons && extra != null && extra != home &&
            Array.IndexOf(Maps.Systems, extra) >= 0 && extra.galaxyNode != null, "custom star node");
        Check(oldLayout.AddSystem(mod.ContentIdFor("late"), "Closed", Vector2.zero, out _).Status == ActionStatus.Stale,
            "closed layout");
        var current = Maps.Galaxy;
        Log("systems " + Maps.Systems.Length + " path " + Maps.VisitHistory.Length + " galaxies " + Maps.Galaxies.Length +
            " constellation " + Maps.Constellation(current).Length + " links " + Maps.Links(current).Length);
        Check(current != null && Maps.Galaxies.Length > 1 && Maps.Links(current).Length != 0, "galaxy links");
        foreach (var star in Maps.Systems)
            if (star.HasStargate && star.StargateConnection != null) Check(Maps.GateDestination(star) != null, "destination");
        if (scenario.EndsWith("reload")) Check(Maps.Note == "Signal here", "saved map note");
        Ok(Maps.SetNote("Signal here"), "note");
        Ok(Maps.SwitchTo(GalaxyMapState.StarSystems), "galaxy");
        Ok(Maps.Select(extra), "select Signal");
        marker = Maps.Mark(mod, extra, "Signal", Texture2D.whiteTexture);
        marker.Label.color = Color.cyan;
    }

    private void CheckPreview()
    {
        Log("view " + Maps.View + " moving " + Travel.IsMoving + " selected " + Maps.SelectedShip?.Parent?.Name +
            " docked " + Cargo.Native.GroupKey + " home " + Maps.CurrentSystem?.Name);
        Check(GlobalSettings.GameState.ThePlayer.CurrentDockedDungeon == originalDock, "preview changed docking");
        Check(extra.Dungeons.Count == 5 && Maps.SystemSeed(extra).HasValue, "populated system");
        var key = extra.GroupKey;
        foreach (var ship in extra.Dungeons)
        {
            key += "/" + ship.DungeonType + ":" + ship.InternalId;
            Ok(Maps.Select(ship), "select " + ship.DungeonType);
        }
        var target = extra.Dungeons[0];
        if (scenario.EndsWith("reload"))
        {
            var details = Derelicts.Inspect(target);
            Check(details.Name == "Half Light" && details.Age == 428 && details.Hull == HullIntegrity.Poor &&
                details.Quarantined, "persistent survey");
        }
        else Ok(Derelicts.Configure(target, "Half Light", 428, HullIntegrity.Poor, true), "save survey");
        Log("preview " + key + " overlay pins " + pins + "/" + draws);
        Check(!marker.Visible, "hidden at other zoom");
        marker.Dispose();
        Check(!marker.IsCurrent, "released marker");
        Check(Trading.Current == null && (draws == 0 || pins > 0), "remote trading or missing pins");
        var path = Path.Combine(Root, "destinations.txt");
        if (scenario.EndsWith("reload")) Check(File.ReadAllText(path) == key, "stable ship IDs");
        else File.WriteAllText(path, key);
        Check(extra.Dungeons.Exists(d => d is TradingPostInfo) && extra.Dungeons.Exists(d => d.DungeonType == DungeonTypeEnum.Station) &&
            extra.Dungeons.Exists(d => d.DungeonType == DungeonTypeEnum.Outpost), "merchant station outpost");
        Ok(Maps.SwitchTo(GalaxyMapState.StarSystems), "leave preview");
        Ok(Maps.SwitchTo(GalaxyMapState.Universe), "universe");
    }

    private void CheckMapReturn()
    {
        Check(Maps.View == GalaxyMapState.Universe, "universe map");
        Ok(Maps.SwitchTo(GalaxyMapState.StarSystems), "back to galaxy");
        Ok(Maps.SwitchTo(GalaxyMapState.Dungeons), "system map");
        Log("view changes " + views + " fuel " + costBefore);
        Check(views >= 5 && Maps.CurrentSystem == home && Maps.SelectedShip.Parent == home &&
            Cargo.Get(Supply.Jump) == costBefore, "map round trip");
    }
}
