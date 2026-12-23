using System;
using System.Collections.Generic;
using DuskersAPI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class Probe
{
    private RoomHandle exampleRoom;
    private int watchRegistrations, exampleMapFrames;

    private void StartExamples()
    {
        foreach (var name in new[] { "fleetlocator", "radiationwatch", "brakekey" })
        {
            var context = Mods.Find("org.example." + name);
            Check(context != null && context.IsStarted && context.Errors == 0, "starter " + name);
        }
        var drone = World.FindDrone(1);
        var history = (List<ConsoleMessage>)AccessTools.Field(typeof(ConsoleWindow3), "_consoleWindowAllTextHistory")
            .GetValue(ConsoleWindow3.Instance);
        bool handled = false;
        using (Terminal.Executed.Subscribe(mod, e => { if (e.Name == "whereis") handled = e.Handled; }))
            Ok(Terminal.Execute("whereis 1 2"), "locate drones");
        Check(handled && Terminal.Uses("whereis") == 1, "starter command");
        foreach (var id in new[] { 1, 2 })
        {
            var target = World.FindDrone(id);
            var expected = target.Name + " " + target.Room.Label;
            Check(history.Exists(line => line.Message.Contains(expected)), "missing reply " + expected);
        }
        Log("whereis returned two native console replies");
        Ok(drone.Select(), "select pilot");
        Ok(drone.Navigate(drone.Room, drone.Position), "start route");
        bool stopped = false;
        using (GameActions.After.Subscribe(mod, request =>
        {
            if (request.Name == "drone.stop" && request.Result.Succeeded) stopped = true;
        }))
        {
            Check(!Controls.Press(KeyCode.F7) && !stopped, "unmodified shortcut");
            Check(Controls.Press(KeyCode.F7, KeyModifiers.Shift) && stopped && drone.IsManual, "stop shortcut");
        }
        Log("Shift+F7 cancelled the pilot route");
        Ok(Views.Switch(CameraMode.Schematic), "view schematic");
        exampleRoom = Array.Find(World.Rooms, r => !r.IsBoardingVessel && !r.IsContaminated && !r.IsDiscovered);
        if (exampleRoom == null) exampleRoom = Array.Find(World.Rooms, r => !r.IsBoardingVessel && !r.IsContaminated);
        Check(exampleRoom != null, "no example room");
        var watch = Mods.Find("org.example.radiationwatch");
        watchRegistrations = watch.RegistrationCount;
        Ok(exampleRoom.Radiate("example"), "example hazard");
        if (!exampleRoom.IsDiscovered)
        {
            Check(watch.RegistrationCount == watchRegistrations, "revealed undiscovered hazard");
            Ok(exampleRoom.Discover(), "discover hazard");
        }
        Log("watch room " + exampleRoom.Label + " flags " + exampleRoom.HazardsNow + " resources " +
            watchRegistrations + " -> " + watch.RegistrationCount);
    }

    private void CheckExampleDisplay()
    {
        var outline = GameObject.Find("org.example.radiationwatch schematic");
        var notice = GameObject.Find("org.example.radiationwatch panel");
        Log("watch outline " + (outline != null) + " notice " +
            (notice == null ? "absent" : notice.GetComponentInChildren<Text>(true)?.text) + " room " + exampleRoom.Label);
        Check(outline != null && notice != null && notice.GetComponentInChildren<Text>().text.Contains(exampleRoom.Label),
            "radiation warning and outline");
        Log("discovered room highlighted with warning");
        var result = MissionControl.Extract();
        if (!result.Succeeded) Ok(MissionControl.Extract(), "exit example mission");
    }

    private void CheckExampleUnload()
    {
        var watch = Mods.Find("org.example.radiationwatch");
        Log("watch after exit " + watch.RegistrationCount + " baseline " + watchRegistrations +
            " current " + exampleRoom.IsCurrent);
        Check(!exampleRoom.IsCurrent && watch.RegistrationCount == watchRegistrations, "example resources leaked");
        Check(GameObject.Find("org.example.radiationwatch schematic") == null, "outlines survived scene change");
        Log("example cleanup passed");
    }
}
