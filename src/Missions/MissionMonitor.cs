using System;
using System.Collections.ObjectModel;
using System.Threading;

namespace DuskersAPI
{
    internal sealed class MissionMonitor
    {
        private const float SampleInterval = 0.2f;
        private readonly Thread mainThread = Thread.CurrentThread;
        private DungeonManager dungeon;
        private DungeonManager closing;
        private DroneManager fleet;
        private float nextSample;
        private bool started;
        private bool exiting;
        private MissionSnapshot cached;
        private MissionSnapshot lastRead;

        internal void MarkClosing() => closing = dungeon;

        private static bool Ready(DungeonManager dungeon, DroneManager fleet)
        {
            // Unity's null operator also detects destroyed components.
            return dungeon != null && fleet != null && dungeon.rooms != null &&
                   dungeon.rooms.Length != 0 && fleet.dronesList != null;
        }

        internal bool IsCurrent => Thread.CurrentThread == mainThread &&
            ReferenceEquals(dungeon, DungeonManager.Instance) &&
            ReferenceEquals(fleet, DroneManager.Instance) && Ready(dungeon, fleet);

        internal MissionSnapshot Read(ReadOnlyCollection<DroneInfo> previous, bool refresh = false)
        {
            if (Thread.CurrentThread != mainThread)
                throw new InvalidOperationException("Read Mission.Current on Unity's main thread.");

            // A mod can run before LateUpdate during a scene change.
            if (!IsCurrent) return null;

            if (cached == null || refresh)
            {
                cached = new MissionSnapshot(dungeon, fleet, previous ?? lastRead?.Drones, lastRead?.Rooms);
                lastRead = cached;
            }
            return cached;
        }

        internal ReadOnlyCollection<DroneInfo> ReadDrones(ReadOnlyCollection<DroneInfo> previous)
        {
            return cached?.Drones ?? MissionSnapshot.CaptureDrones(fleet, previous ?? lastRead?.Drones, out _);
        }

        internal void Update(float now)
        {
            var currentDungeon = DungeonManager.Instance;
            var currentFleet = DroneManager.Instance;
            // A scene reload can clear MissionStarted one frame before Unity
            // destroys the old manager. Never sample a new attempt in that gap.
            if (closing != null && ReferenceEquals(closing, currentDungeon))
            {
                Unload();
                return;
            }
            closing = null;
            if (!Ready(currentDungeon, currentFleet))
            {
                Unload();
                return;
            }

            bool hasStarted = GlobalSettings.MissionStarted;
            bool isExiting = currentDungeon.IsExiting;
            // ResetPerDungeonState clears MissionStarted, even if a restart
            // reuses the manager. A new fleet alone does not start a mission.
            if (!ReferenceEquals(dungeon, currentDungeon) || (started && !hasStarted && !isExiting))
                Unload();

            bool loading = ReferenceEquals(dungeon, null);
            bool starting = hasStarted && !started;
            if (!loading && !starting && exiting == isExiting &&
                ReferenceEquals(fleet, currentFleet) && now < nextSample)
                return;

            dungeon = currentDungeon;
            fleet = currentFleet;
            // A reset during exit belongs to teardown, not another launch.
            started |= hasStarted;
            exiting = isExiting;
            nextSample = now + SampleInterval;
            cached = null;
            if (exiting) Terminal.Detach();
            else Terminal.Update();
            Mission.Sample(this, loading, starting);
        }

        internal void Unload()
        {
            if (ReferenceEquals(dungeon, null)) return;

            Terminal.Detach();
            var last = cached;
            cached = null;
            lastRead = null;
            dungeon = null;
            fleet = null;
            started = false;
            exiting = false;
            Mission.Unload(last);
        }
    }
}
