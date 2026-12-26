using System;
using System.Collections.Generic;
using DuskersAPI;

// Stand-ins for the fields read from the game. The plugin build checks the
// same source against the real game assemblies, without shipping these types.
abstract class UnityObject
{
    public bool Destroyed;
    public static bool operator ==(UnityObject a, UnityObject b) =>
        ReferenceEquals(a, b) || (a is null && b.Destroyed) || (b is null && a.Destroyed);
    public static bool operator !=(UnityObject a, UnityObject b) => !(a == b);
    public override bool Equals(object other) => ReferenceEquals(this, other);
    public override int GetHashCode() => base.GetHashCode();
}

class DungeonManager : UnityObject
{
    public static DungeonManager Instance;
    public Room[] rooms;
    public bool IsExiting;
}

class DroneManager : UnityObject
{
    public static DroneManager Instance;
    public List<Drone> dronesList;
    public Drone CurrentDrone;
}

static class GlobalSettings
{
    public static class Constants { public const float GAME_VERSION = 1.205f; }
    public static bool IsTutorial;
    public static bool MissionStarted;
    public static float MissionTime;
}

class Room : UnityObject
{
    public int GetInstanceID() => GetHashCode();
    public string LabelSimple;
    public bool boardingVessel, hasBeenDiscovered, isExplored, isPowered;
    public bool isFlagged, scannerBroken, motionBroken;
}

class Drone : UnityObject
{
    public int Id, DroneNumber, InternalID;
    public int GetInstanceID() => Id;
    public string DroneName;
    public float CurrentHitPoints, TotalHitpoints;
    public bool IsDead, IsDisabledButAlive;
    public Room CurrentRoom;
}

class Program
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void CheckDemand()
    {
        var monitor = new MissionMonitor();
        var ship = new Room { LabelSimple = "r1" };
        var room = new Room { LabelSimple = "r2" };
        DungeonManager.Instance = new DungeonManager { rooms = new[] { ship, room } };
        var drone = new Drone { Id = 1, CurrentRoom = ship };
        var fleet = DroneManager.Instance = new DroneManager
        {
            dronesList = new List<Drone> { drone },
            CurrentDrone = drone
        };
        monitor.Update(0);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 1; i <= 1000; i++) monitor.Update(i);
        Check(GC.GetAllocatedBytesForCurrentThread() == start, "Idle sampling allocated");

        bool rejected = false;
        var worker = new System.Threading.Thread(() =>
        {
            try { _ = Mission.Current; }
            catch (InvalidOperationException) { rejected = true; }
        });
        worker.Start();
        worker.Join();
        Check(rejected, "Worker could access Unity objects");
        drone.CurrentHitPoints = 50;
        var first = Mission.Current;
        drone.CurrentHitPoints = 40;
        monitor.Update(1000.1f);
        Check(first == Mission.Current && first.SelectedDrone.Health == 50, "Lazy cache missed");
        monitor.Update(1001);
        Check(Mission.Current.SelectedDrone.Health == 40, "Cache did not expire");

        var changes = new List<DroneRoomChange>();
        int firstListener = 0, nextListener = 0;
        Action<DroneRoomChange> replacement = _ => nextListener++;
        Action<DroneRoomChange> once = null;
        once = _ =>
        {
            firstListener++;
            Mission.DroneRoomChanged -= once;
            Mission.DroneRoomChanged += replacement;
        };
        Mission.DroneRoomChanged += once;
        Mission.DroneRoomChanged += changes.Add;
        monitor.Update(1002);
        drone.CurrentRoom = room;
        monitor.Update(1003);
        Check(changes.Count == 1 && changes[0].After.RoomLabel == "r2", "Room-only subscriber missed movement");
        Check(firstListener == 1 && nextListener == 0, "Room subscribers changed during dispatch");
        room.LabelSimple = "r3";
        monitor.Update(1003.25f);
        Check(changes.Count == 1 && Mission.Current.SelectedDrone.RoomLabel == "r3", "Room rename counted as movement");
        var other = new Room { LabelSimple = "r3" };
        DungeonManager.Instance.rooms = new[] { ship, room, other };
        drone.CurrentRoom = other;
        monitor.Update(1003.5f);
        Check(changes.Count == 2 && changes[1].Before.RoomLabel == changes[1].After.RoomLabel,
            "Missed movement between rooms with the same label");
        var rooms = Mission.Current;
        Check(rooms.GetRoomFor(changes[1].Before) == rooms.Rooms[1] &&
            rooms.GetRoomFor(changes[1].After) == rooms.Rooms[2], "Duplicate label resolved to the wrong room");
        Check(firstListener == 1 && nextListener == 1, "Stale room subscribers");
        Mission.DroneRoomChanged -= replacement;
        DungeonManager.Instance.rooms = new[] { ship, room };
        Mission.DroneRoomChanged -= changes.Add;
        drone.CurrentRoom = ship;
        monitor.Update(1004);
        Mission.DroneRoomChanged += changes.Add;
        monitor.Update(1005);
        Check(changes.Count == 2, "Replayed movement from before resubscription");
        ship.Destroyed = true;
        monitor.Update(1006);
        Check(changes.Count == 3 && changes[2].After.RoomLabel == null &&
            Mission.Current.Rooms.Count == 1, "Destroyed room retained");
        drone.Destroyed = true;
        monitor.Update(1007);
        Check(Mission.Current.Drones.Count == 0 && Mission.Current.SelectedDrone == null,
            "Destroyed drone retained");
        Mission.DroneRoomChanged -= changes.Add;
        monitor.Update(1008);
        start = GC.GetAllocatedBytesForCurrentThread();
        monitor.Update(1009);
        Check(GC.GetAllocatedBytesForCurrentThread() == start, "Sampling continued after unsubscribe");

        MissionSnapshot last = null;
        void OnUnload(MissionSnapshot s) => last = s;
        Mission.Unloaded += OnUnload;
        fleet.Destroyed = true;
        Check(Mission.Current == null, "Destroyed fleet visible before LateUpdate");
        monitor.Update(1010);
        Check(last != null && last.Rooms.Count == 1, "Late unload listener lost its snapshot");
        Mission.Unloaded -= OnUnload;
        DroneManager.Instance = null;
        DungeonManager.Instance = null;
    }

    static void CheckRestart()
    {
        var monitor = new MissionMonitor();
        var dungeon = DungeonManager.Instance = new DungeonManager { rooms = new[] { new Room() } };
        DroneManager.Instance = new DroneManager { dronesList = new List<Drone>() };
        int loads = 0, starts = 0, unloads = 0;
        void Loaded(MissionSnapshot s) => loads++;
        void Started(MissionSnapshot s) => starts++;
        void Unloaded(MissionSnapshot s) => unloads++;
        Mission.Loaded += Loaded;
        Mission.Started += Started;
        Mission.Unloaded += Unloaded;
        GlobalSettings.MissionStarted = true;
        monitor.Update(0);
        monitor.Update(1);
        DroneManager.Instance = new DroneManager { dronesList = new List<Drone>() };
        monitor.Update(1.01f);
        Check(loads == 1 && starts == 1 && unloads == 0, "Fleet swap restarted mission");
        GlobalSettings.MissionStarted = false;
        monitor.Update(1.02f);
        GlobalSettings.MissionStarted = true;
        monitor.Update(1.03f);
        dungeon.IsExiting = true;
        GlobalSettings.MissionStarted = false;
        monitor.Update(1.04f);
        dungeon.Destroyed = true;
        monitor.Update(1.05f);
        monitor.Unload();
        Check(loads == 2 && starts == 2 && unloads == 2 && Mission.Current == null,
            "Restart or teardown duplicated lifecycle events");
        DungeonManager.Instance = new DungeonManager { rooms = new[] { new Room() } };
        GlobalSettings.MissionStarted = true;
        monitor.Update(2);
        Mission.MarkClosing();
        GlobalSettings.MissionStarted = false;
        monitor.Update(2.01f);
        monitor.Update(2.02f);
        Check(loads == 3 && unloads == 3 && Mission.Id == null,
            "Reload observed a phantom attempt before scene replacement");
        DungeonManager.Instance = new DungeonManager { rooms = new[] { new Room() } };
        monitor.Update(2.03f);
        Check(loads == 4 && unloads == 3 && Mission.Id != null, "Reload skipped the replacement scene");
        monitor.Unload();
        Mission.Loaded -= Loaded;
        Mission.Started -= Started;
        Mission.Unloaded -= Unloaded;
        GlobalSettings.MissionStarted = false;
        DungeonManager.Instance = null;
        DroneManager.Instance = null;
    }

    static void Main(string[] args)
    {
        if (args is ["--gameplay"])
        {
            RunnerTests.Run();
            GameplayTests.Run();
            return;
        }
        if (args is ["--play-phase", var phase])
        {
            GameplayTests.Play(phase);
            return;
        }
        if (args.Length == 1 && args[0] == "--benchmark")
        {
            Benchmark.Run();
            return;
        }
        if (args.Length != 0) throw new ArgumentException("Expected --gameplay or --benchmark.");
        CheckDemand();
        SnapshotTests.Run();
        CheckRestart();
        CommandTests.Run();
        WaveTests.Run();
        ProfileModsTests.Run();
        LoadProfileTests.Run();
        RestoreTests.Run();
        ProfileTests.Run();
        var monitor = new MissionMonitor();
        var events = new List<string>();
        var changes = new List<DroneRoomChange>();
        int errors = 0;
        Mission.ReportError = error => errors++;
        Mission.Loaded += snapshot => throw new Exception("Simulated broken subscriber");
        Mission.Loaded += snapshot => events.Add("loaded");
        Mission.Started += snapshot => events.Add("started");
        Mission.DroneRoomChanged += changes.Add;
        Mission.Unloaded += snapshot => events.Add(Mission.Current == null ? "unloaded" : "stale");

        monitor.Update(0);
        var dungeon = DungeonManager.Instance = new DungeonManager();
        var fleet = DroneManager.Instance = new DroneManager();
        monitor.Update(1);
        Check(Mission.Current == null && events.Count == 0, "Incomplete dungeon published");

        var ship = new Room { LabelSimple = "r1", boardingVessel = true };
        var room = new Room { LabelSimple = "r1\0", isPowered = true, hasBeenDiscovered = true };
        dungeon.rooms = new[] { ship, null, room };
        var drone = new Drone { Id = 7, InternalID = 17, DroneNumber = 3, DroneName = "Ada", CurrentRoom = ship,
            CurrentHitPoints = 80, TotalHitpoints = 100 };
        fleet.dronesList = new List<Drone> { null, drone };
        fleet.CurrentDrone = drone;
        monitor.Update(2);
        var first = Mission.Current;
        Check(events.Count == 1 && errors == 1 && !first.HasStarted, "Load or error isolation failed");
        Check(first.Drones.Count == 1 && first.SelectedDrone == first.GetDrone(3), "Fleet lookup failed");
        Check(first.GetDroneById(17) == first.SelectedDrone && first.GetDroneById(0) == null, "Persistent ID lookup");
        Check(first.GetDrone(1) == null && first.GetRoom(null) == null, "Missing lookup failed");
        Check(first.Rooms.Count == 2 && first.GetRoom("R10").IsPowered, "Room lookup failed");
        monitor.Update(2.01f);
        Check(Mission.Current == first, "Unnecessary sample");

        GlobalSettings.MissionStarted = true;
        GlobalSettings.MissionTime = 1;
        drone.CurrentRoom = room;
        drone.DroneNumber = 4;
        drone.CurrentHitPoints = 0;
        drone.IsDisabledButAlive = true;
        room.isExplored = true;
        monitor.Update(2.02f);
        Check(first.SelectedDrone.Health == 80 && !first.GetRoom("r10").IsExplored, "Old data mutated");
        Check(Mission.Current.SelectedDrone.IsDisabled && Mission.Current.ElapsedSeconds == 1, "Stale status");
        Check(changes.Count == 1 && changes[0].Before.Number == 3 &&
            changes[0].After.Number == 4 && changes[0].Before.RoomLabel == "r1" &&
            changes[0].After.RoomLabel == "r10", "Room transition lost");
        drone.CurrentRoom = null;
        drone.IsDead = true;
        fleet.CurrentDrone = null;
        monitor.Update(3);
        Check(changes.Count == 2 && changes[1].After.RoomLabel == null &&
            Mission.Current.SelectedDrone == null, "Missing room or selection mishandled");
        fleet.dronesList[1] = new Drone { Id = 9, DroneNumber = 4, CurrentRoom = ship };
        dungeon.IsExiting = true;
        monitor.Update(3.01f);
        Check(Mission.Current.IsExiting && changes.Count == 2, "Replacement drone reported as movement");

        DungeonManager.Instance = new DungeonManager { rooms = new[] { ship } };
        monitor.Update(3.02f);
        DungeonManager.Instance = null;
        monitor.Update(3.03f);
        monitor.Update(3.04f);
        Check(string.Join(",", events) == "loaded,started,unloaded,loaded,started,unloaded" &&
            Mission.Current == null && errors == 2, "Unexpected lifecycle or duplicate events");
        Console.WriteLine("Mission checks passed.");
    }
}
