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

        internal MissionSnapshot(DungeonManager dungeon, DroneManager fleet, ReadOnlyCollection<DroneInfo> previous)
        {
            Id = Mission.Id;
            CampaignId = Campaign.Id;
            HasStarted = GlobalSettings.MissionStarted;
            IsExiting = dungeon.IsExiting;
            ElapsedSeconds = GlobalSettings.MissionTime;

            Drones = CaptureDrones(fleet, previous, out var selected);
            SelectedDrone = selected;

            var rooms = new List<RoomInfo>(dungeon.rooms.Length);
            foreach (var room in dungeon.rooms)
                if (room != null) rooms.Add(new RoomInfo(room));
            Rooms = rooms.AsReadOnly();
        }

        internal static ReadOnlyCollection<DroneInfo> CaptureDrones(DroneManager fleet,
            ReadOnlyCollection<DroneInfo> previous, out DroneInfo selected)
        {
            selected = null;
            var current = fleet.CurrentDrone;
            // A room listener may already have sampled the fleet. Reuse only
            // immutable data that still matches, including order and identity.
            if (previous != null && previous.Count == fleet.dronesList.Count)
            {
                int i = 0;
                for (; i < previous.Count; i++)
                {
                    var drone = fleet.dronesList[i];
                    if (drone == null || !previous[i].Matches(drone)) break;
                    if (drone == current) selected = previous[i];
                }
                if (i == previous.Count) return previous;
                selected = null;
            }

            var drones = new List<DroneInfo>(fleet.dronesList.Count);
            foreach (var drone in fleet.dronesList)
            {
                if (drone == null) continue;
                var info = new DroneInfo(drone);
                drones.Add(info);
                if (drone == current) selected = info;
            }
            return drones.AsReadOnly();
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
