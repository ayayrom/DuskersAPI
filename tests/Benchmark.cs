// Last edited: 2026-12-22T09:13:39Z by Aaron Ba
using System;
using System.Collections.Generic;
using System.Diagnostics;
using DuskersAPI;

static class Benchmark
{
    const int Frames = 600_000;

    public static void Run()
    {
        var rooms = new Room[32];
        for (int i = 0; i < rooms.Length; i++)
            rooms[i] = new Room { LabelSimple = "r" + (i + 1) };
        DungeonManager.Instance = new DungeonManager { rooms = rooms };
        var drones = new List<Drone>();
        for (int i = 1; i <= 4; i++)
            drones.Add(new Drone { Id = i, DroneNumber = i, CurrentRoom = rooms[0] });
        DroneManager.Instance = new DroneManager { dronesList = drones, CurrentDrone = drones[0] };
        GlobalSettings.MissionStarted = true;

        Measure("disabled", null, false);
        var monitor = new MissionMonitor();
        Measure("idle", monitor, false);
        Mission.DroneRoomChanged += change => { };
        Measure("active", monitor, true);
    }

    static void Measure(string mode, MissionMonitor monitor, bool read)
    {
        Simulate(monitor, read, 60_000);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        Simulate(monitor, read, Frames);
        var elapsed = Stopwatch.GetElapsedTime(start);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"{mode}: {elapsed.TotalNanoseconds / Frames:F2} ns/frame, {bytes} bytes, " +
            $"GC {GC.CollectionCount(0)-gen0}/{GC.CollectionCount(1)-gen1}/{GC.CollectionCount(2)-gen2}");
    }

    static void Simulate(MissionMonitor monitor, bool read, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            GlobalSettings.MissionTime += 1f / 60;
            if (i % 60 == 0)
                DroneManager.Instance.CurrentDrone.CurrentRoom = DungeonManager.Instance.rooms[i / 60 % 32];
            monitor?.Update(GlobalSettings.MissionTime);
            if (read && Mission.Current.SelectedDrone == null)
                throw new Exception("Lost selection");
        }
    }
}
