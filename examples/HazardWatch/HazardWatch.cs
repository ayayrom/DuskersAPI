using System.Collections.Generic;
using BepInEx;
using DuskersAPI;
using UnityEngine;

[BepInPlugin("example.hazardwatch", "HazardWatch", "1.0.0")]
[BepInDependency(DuskersAPI.Plugin.PluginId, "1.0.0")]
public sealed class HazardWatch : BaseUnityPlugin
{
    private const RoomHazard Danger = RoomHazard.Irradiated | RoomHazard.Flooding;
    private readonly Dictionary<int, SchematicLine> outlines = new Dictionary<int, SchematicLine>();
    private ModContext mod;
    private bool deployed;

    private void Awake()
    {
        mod = Mods.Register(this, description: "Flag radiation in discovered rooms.");
        Api.MissionStarted.Subscribe(mod, mission =>
        {
            deployed = true;
            foreach (var room in World.Rooms) UpdateRoom(room);
        });
        Hazards.Changed.Subscribe(mod, change => UpdateRoom(change.Room));
        World.RoomChanged.Subscribe(mod, change =>
        {
            // The game can assign the room number just after the discovery event.
            if (change.Field == RoomField.Discovered || change.Field == RoomField.OnSchematic)
                mod.Post(() => UpdateRoom(change.Room));
        });
        Api.MissionUnloaded.Subscribe(mod, mission =>
        {
            deployed = false;
            foreach (var line in outlines.Values) line.Dispose();
            outlines.Clear();
        });
    }

    private void UpdateRoom(RoomHandle room)
    {
        if (!deployed || !room.IsCurrent) return;
        int id = room.InstanceId;
        bool marked = outlines.TryGetValue(id, out var line);
        if (!room.IsDiscovered || string.IsNullOrEmpty(room.Label) || (room.HazardsNow & Danger) == 0)
        {
            if (marked) { line.Dispose(); outlines.Remove(id); }
            return;
        }
        if (marked) return;
        outlines.Add(id, Schematic.Outline(mod, room, Color.yellow, Danger));
        Screens.Notify(mod, "Radiation in " + room.Label);
    }

    private void OnDestroy() => mod?.Dispose();
}
