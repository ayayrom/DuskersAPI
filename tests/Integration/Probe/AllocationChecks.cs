using System;
using System.Diagnostics;
using BepInEx.Bootstrap;
using DuskersAPI;
using HarmonyLib;
using UnityEngine;

public sealed partial class Probe
{
    private static long MeasureGrowth(string name, int count, Action<int> sample)
    {
        // Warm the delegate and JIT before reading counters. This runs inside a single
        // Update so the rest of Unity's frame loop is outside the measured interval.
        for (int i = 0; i < Math.Min(count, 128); i++) sample(i);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            GC.Collect();
            var generation = GC.CollectionCount(0);
            long begin = Stopwatch.GetTimestamp();
            long used = GC.GetTotalMemory(false);
            for (int i = 0; i < count; i++) sample(i);
            long growth = GC.GetTotalMemory(false) - used;
            long end = Stopwatch.GetTimestamp();
            int collected = GC.CollectionCount(0) - generation;
            Log("memory " + name + " calls " + count + " delta " + growth + " B, GC " + collected +
                ", " + ((end - begin) * 1000000.0 / Stopwatch.Frequency / count).ToString("F3") + " us/call");
            if (collected == 0 && growth >= 0) return growth;
        }
        throw new Exception("Unstable Mono memory sample " + name);
    }

    private static void CheckAllocations()
    {
        var plugin = (Plugin)Chainloader.PluginInfos[Plugin.PluginId].Instance;
        var monitor = AccessTools.Field(typeof(Plugin), "monitor").GetValue(plugin);
        var update = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), monitor,
            AccessTools.Method(monitor.GetType(), "Update"));
        var late = (Action)Delegate.CreateDelegate(typeof(Action), plugin, AccessTools.Method(typeof(Plugin), "LateUpdate"));
        var next = AccessTools.Field(monitor.GetType(), "nextSample");
        var snapshot = Mission.Current;
        Check(snapshot != null && snapshot.HasStarted && snapshot.Drones.Count > 0, "mission unavailable");
        var control = new byte[128][];
        long calibration = MeasureGrowth("positive control", control.Length, i => control[i] = new byte[4096]);
        GC.KeepAlive(control);
        Check(calibration >= 256 * 1024, "Heap counter did not register the control allocation.");
        Log("managed heap " + GC.GetTotalMemory(false) + " B, profiler " + Profiler.GetMonoUsedSize() +
            " B, drones " + snapshot.Drones.Count + " rooms " + snapshot.Rooms.Count);
        var held = new MissionSnapshot[8192];
        int listenerCalls = 0;
        Action<DroneRoomChange> listener = change => listenerCalls++;
        float time = Time.realtimeSinceStartup;
        try
        {
            const int iterations = 32768;
            var cached = MeasureGrowth("cached snapshot", iterations, i =>
            {
                if (!ReferenceEquals(snapshot, Mission.Current)) throw new Exception("Unexpected cache miss.");
            });
            var idle = MeasureGrowth("idle monitor", iterations, i => update(time += 0.25f));
            var live = MeasureGrowth("plugin LateUpdate", iterations, i => late());
            Mission.DroneRoomChanged += listener;
            var observed = MeasureGrowth("unchanged fleet listener", iterations, i => update(time += 0.25f));
            var fresh = MeasureGrowth("snapshot refresh", held.Length, i =>
            {
                update(time += 0.25f);
                held[i] = Mission.Current;
            });
            var last = held[held.Length - 1];
            Check(last != null && !ReferenceEquals(held[0], last) && listenerCalls == 0,
                "sample refresh or spurious room event");
            Check(ReferenceEquals(held[0].Rooms, last.Rooms) && ReferenceEquals(held[0].Drones, last.Drones),
                "unchanged room or fleet data copied");
            GC.KeepAlive(held);
            Check(cached <= 32768 && idle <= 32768 && live <= 32768 && observed <= 32768,
                "unexpected growth in a steady-state batch");
            // Mono can satisfy small objects from free pages without reporting new
            // growth. Check the refreshed objects directly and bound gross growth.
            Check(fresh <= 512L * held.Length, "unexpected snapshot retention");
            var rooms = World.Rooms;
            var doors = World.Doors;
            var copies = World.Rooms;
            var doorCopies = World.Doors;
            Check(copies != rooms && doorCopies != doors && ReferenceEquals(rooms[0], copies[0]) &&
                ReferenceEquals(doors[0], doorCopies[0]), "expected private arrays and shared handles");
            copies[0] = null;
            doorCopies[0] = null;
            Check(World.Rooms[0] == rooms[0] && World.Doors[0] == doors[0], "public arrays leaked into cache");
            var native = DungeonManager.Instance.rooms;
            var first = rooms[0].Native;
            var second = rooms[1].Native;
            int a = Array.IndexOf(native, first), b = Array.IndexOf(native, second);
            try
            {
                native[a] = null;
                Check(!rooms[0].IsCurrent && World.Rooms.Length == rooms.Length - 1, "removed room still current");
                native[b] = first;
                native[a] = second;
                Check(rooms[0].Native == first && World.Rooms[0].Native == second, "room index did not refresh");
            }
            finally { native[a] = first; native[b] = second; }
            MeasureGrowth("room and door handles", 1024, i =>
            {
                foreach (var room in World.Rooms) if (!room.IsCurrent) throw new Exception("stale room");
                foreach (var door in World.Doors) if (!door.IsCurrent) throw new Exception("stale door");
            });
            const CheckpointParts parts = CheckpointParts.Random | CheckpointParts.Events | CheckpointParts.Timers |
                CheckpointParts.Projectiles | CheckpointParts.Routes | CheckpointParts.Mods;
            using (var buffer = new System.IO.MemoryStream())
            using (var writer = new System.IO.BinaryWriter(buffer))
            {
                MeasureGrowth("checkpoint array", 64, i => MissionCheckpoint.Capture(parts).ToBytes());
                MeasureGrowth("checkpoint stream", 64, i =>
                {
                    buffer.SetLength(0);
                    MissionCheckpoint.CaptureTo(writer, parts);
                });
            }
            int occupants = 0, partial = 0;
            MeasureGrowth("occupant sweep", 512, i =>
            {
                occupants = 0;
                foreach (var room in rooms) occupants += room.Occupants.Length;
            });
            MeasureGrowth("door partial sweep", 1024, i =>
            {
                partial = 0;
                foreach (var door in doors) if (door.IsPartial) partial++;
            });
            int assigned = 0;
            foreach (var drone in World.Drones) if (drone.Room != null) assigned++;
            foreach (var drone in World.SalvageDrones) if (drone.Room != null) assigned++;
            Check(assigned == occupants, "occupant scan missed or duplicated a drone");
            Log(occupants + " occupants, " + partial + " partial doors across " + rooms.Length + " rooms");
        }
        finally
        {
            Mission.DroneRoomChanged -= listener;
            next.SetValue(monitor, 0f);
        }
        Log("allocation checks passed");
    }
}
