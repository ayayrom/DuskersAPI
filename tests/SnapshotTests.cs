using System;
using System.Collections.Generic;
using DuskersAPI;

static class SnapshotTests
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Run()
    {
        var entry = new Room { LabelSimple = "r1", boardingVessel = true };
        var bay = new Room { LabelSimple = "r1\0" };
        var last = new Room { LabelSimple = "r2" };
        var dungeon = DungeonManager.Instance = new DungeonManager { rooms = new[] { entry, null, bay, last } };
        var a = new Drone { Id = 1, DroneNumber = 1, CurrentRoom = bay };
        var b = new Drone { Id = 2, DroneNumber = 2, CurrentRoom = entry };
        var fleet = DroneManager.Instance = new DroneManager
        {
            dronesList = new List<Drone> { null, a, b }, CurrentDrone = a
        };
        var monitor = new MissionMonitor();
        float time = 0;
        MissionSnapshot Sample()
        {
            GlobalSettings.MissionTime = ++time;
            monitor.Update(time);
            return Mission.Current;
        }
        var first = Sample();
        fleet.CurrentDrone = b;
        var second = Sample();
        Check(first != second && first.Rooms == second.Rooms && first.Drones == second.Drones &&
            first.SelectedDrone.Number == 1 && second.SelectedDrone.Number == 2 && second.ElapsedSeconds == 2,
            "Stale selection or additional copies without event listeners");
        Check(first.Rooms[1].Label == "r10" && first.SelectedDrone.RoomLabel == "r10", "Label normalization");

        var before = second;
        void ChangeRoom(Action change, Func<RoomInfo, bool> changed)
        {
            change();
            var after = Sample();
            Check(after.Rooms != before.Rooms && after.Rooms[0] == before.Rooms[0] &&
                after.Rooms[2] == before.Rooms[2] && after.Rooms[1] != before.Rooms[1] &&
                changed(after.Rooms[1]) && !changed(before.Rooms[1]), "Stale or mutated room field");
            before = after;
        }
        ChangeRoom(() => bay.boardingVessel = true, r => r.IsBoardingVessel);
        ChangeRoom(() => bay.isPowered = true, r => r.IsPowered);
        ChangeRoom(() => bay.isFlagged = true, r => r.IsFlagged);
        ChangeRoom(() => bay.scannerBroken = true, r => r.ScannerBroken);
        ChangeRoom(() => bay.motionBroken = true, r => r.MotionBroken);
        ChangeRoom(() => bay.isExplored = true, r => r.IsExplored);
        ChangeRoom(() => bay.hasBeenDiscovered = true, r => r.IsDiscovered);
        ChangeRoom(() => bay.LabelSimple = "r2\0", r => r.Label == "r20");
        Check(before.Drones[0].RoomLabel == "r20" && before.Drones[1] == first.Drones[1], "Stale drone location");
        Check(before.GetRoomFor(first.SelectedDrone) == before.Rooms[1] && before.GetRoomFor(null) == null,
            "Lost an earlier sample's room after a rename");
        bay.LabelSimple = "r20";
        Check(Sample().Rooms == before.Rooms, "Equivalent labels forced a copy");
        var replacement = new Room { LabelSimple = "r2" };
        dungeon.rooms[3] = replacement;
        Check(Sample().Rooms[2].InstanceId == replacement.GetInstanceID(), "Replacement room retained old identity");

        a.DroneName = "Ada";
        a.CurrentHitPoints = 10;
        a.TotalHitpoints = 25;
        var damaged = Sample();
        Check(damaged.Drones[0].Name == "Ada" && damaged.Drones[0].Health == 10 &&
            damaged.Drones[0].MaxHealth == 25 && damaged.Drones[1] == before.Drones[1], "Stale drone data");
        fleet.dronesList.Reverse();
        dungeon.rooms = new[] { replacement, bay, entry };
        var reordered = Sample();
        Check(reordered.Rooms[0].Label == "r2" && reordered.Rooms[2].Label == "r1" &&
            reordered.Drones[0] == reordered.SelectedDrone && reordered.Drones[0].Number == 2, "Stale order");
        entry.Destroyed = true;
        a.Destroyed = true;
        var smaller = Sample();
        Check(smaller.Rooms.Count == 2 && smaller.Rooms[0] == reordered.Rooms[0] &&
            smaller.Drones.Count == 1 && smaller.SelectedDrone.RoomLabel == null, "Stale list tail");
        Check(smaller.GetRoomFor(smaller.SelectedDrone) == null && smaller.GetRoomFor(reordered.SelectedDrone) == null,
            "In-transit drone or missing room resolved");
        dungeon.rooms = new[] { replacement, bay, last };
        fleet.dronesList.Add(new Drone { Id = 3, DroneNumber = 3 });
        var bigger = Sample();
        Check(bigger.Rooms.Count == 3 && bigger.Drones.Count == 2 && bigger.GetDrone(3) != null, "Missing list tail");

        monitor.Unload();
        var restarted = Sample();
        Check(restarted.Id != bigger.Id && restarted.Rooms[0].MissionId == restarted.Id &&
            restarted.SelectedDrone.MissionId == restarted.Id, "Reused data across mission attempts");
        Check(restarted.GetRoomFor(first.SelectedDrone) == null, "Resolved a previous attempt's room");
        // On a stable board the only new managed object per refresh is the snapshot.
        // A limit above its current size leaves room for runtime alignment differences.
        for (int i = 0; i < 500; i++) Sample();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) Sample();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes <= 96 * 10000, "Unexpected snapshot allocation " + bytes);
        monitor.Unload();
        GlobalSettings.MissionTime = 0;
        DroneManager.Instance = null;
        DungeonManager.Instance = null;
        Console.WriteLine("Snapshot reuse, invalidation and allocation checks passed.");
    }
}
