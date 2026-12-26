using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace DuskersAPI
{
    /// <summary>A point-in-time copy. Safe to retain after the mission unloads.</summary>
    public sealed class MissionSnapshot
    {
        public string Id { get; }
        public string CampaignId { get; }
        public bool HasStarted { get; }
        public bool IsExiting { get; }
        public float ElapsedSeconds { get; }
        public ReadOnlyCollection<DroneInfo> Drones { get; }
        public ReadOnlyCollection<RoomInfo> Rooms { get; }
        public DroneInfo SelectedDrone { get; }

        internal MissionSnapshot(DungeonManager dungeon, DroneManager fleet, ReadOnlyCollection<DroneInfo> drones,
            ReadOnlyCollection<RoomInfo> previousRooms)
        {
            Id = Mission.Id;
            CampaignId = Campaign.Id;
            HasStarted = GlobalSettings.MissionStarted;
            IsExiting = dungeon.IsExiting;
            ElapsedSeconds = GlobalSettings.MissionTime;

            Drones = CaptureDrones(fleet, drones, out var selected);
            SelectedDrone = selected;

            var rooms = new SnapshotList<RoomInfo>(previousRooms, dungeon.rooms.Length);
            foreach (var room in dungeon.rooms)
            {
                if (room == null) continue;
                var prior = rooms.Next;
                rooms.Add(prior != null && prior.Matches(room, Id) ? prior : new RoomInfo(room));
            }
            Rooms = rooms.Finish();
        }

        internal static ReadOnlyCollection<DroneInfo> CaptureDrones(DroneManager fleet,
            ReadOnlyCollection<DroneInfo> previous, out DroneInfo selected)
        {
            selected = null;
            var current = fleet.CurrentDrone;
            string id = Mission.Id;
            var drones = new SnapshotList<DroneInfo>(previous, fleet.dronesList.Count);
            for (int i = 0; i < fleet.dronesList.Count; i++)
            {
                var drone = fleet.dronesList[i];
                if (drone == null) continue;
                var prior = drones.Next;
                var info = prior != null && prior.Matches(drone, id) ? prior : new DroneInfo(drone);
                drones.Add(info);
                if (drone == current) selected = info;
            }
            return drones.Finish();
        }

        // Copy the matching prefix only on the first change. Null or destroyed
        // components are skipped before comparing positions in the published list.
        private struct SnapshotList<T> where T : class
        {
            private readonly ReadOnlyCollection<T> previous;
            private readonly int capacity;
            private List<T> changed;
            private int count;

            internal SnapshotList(ReadOnlyCollection<T> previous, int capacity)
            {
                this.previous = previous;
                this.capacity = capacity;
                changed = null;
                count = 0;
            }

            internal T Next => previous != null && count < previous.Count ? previous[count] : null;

            private void CopyPrefix()
            {
                changed = new List<T>(capacity);
                for (int i = 0; i < count; i++) changed.Add(previous[i]);
            }

            internal void Add(T item)
            {
                if (changed == null && !ReferenceEquals(item, Next)) CopyPrefix();
                changed?.Add(item);
                count++;
            }

            internal ReadOnlyCollection<T> Finish()
            {
                if (changed == null)
                {
                    if (previous != null && previous.Count == count) return previous;
                    CopyPrefix();
                }
                return changed.AsReadOnly();
            }
        }

        /// <summary>Find a fleet drone by its in-game number. Returns null if absent.</summary>
        public DroneInfo GetDrone(int number)
        {
            for (int i = 0; i < Drones.Count; i++)
                if (Drones[i].Number == number) return Drones[i];
            return null;
        }

        public DroneInfo GetDroneById(int persistentId)
        {
            if (persistentId <= 0) return null;
            for (int i = 0; i < Drones.Count; i++)
                if (Drones[i].PersistentId == persistentId) return Drones[i];
            return null;
        }

        /// <summary>Find the room recorded by a drone sample, including either side of a room change.
        /// Returns null in transit, across mission attempts or if the room is absent from this snapshot.</summary>
        public RoomInfo GetRoomFor(DroneInfo drone)
        {
            if (drone == null || drone.MissionId != Id || !drone.RoomInstanceId.HasValue) return null;
            for (int i = 0; i < Rooms.Count; i++)
                if (Rooms[i].InstanceId == drone.RoomInstanceId.Value) return Rooms[i];
            return null;
        }

        /// <summary>Look up a room label such as r2, ignoring case. Returns null if absent.</summary>
        public RoomInfo GetRoom(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            for (int i = 0; i < Rooms.Count; i++)
                if (string.Equals(Rooms[i].Label, label, StringComparison.OrdinalIgnoreCase)) return Rooms[i];
            return null;
        }
    }
}
