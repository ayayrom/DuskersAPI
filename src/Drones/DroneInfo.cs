namespace DuskersAPI
{
    public sealed class DroneInfo
    {
        internal int InstanceId { get; }
        public string MissionId { get; }
        /// <summary>Native campaign fleet ID. A nonpositive value has no persistent identity.</summary>
        public int PersistentId { get; }
        public int Number { get; }
        public string Name { get; }
        public float Health { get; }
        public float MaxHealth { get; }
        public bool IsDead { get; }
        public bool IsDisabled { get; }
        public string RoomLabel { get; }

        internal bool Matches(Drone drone, string missionId)
        {
            var room = drone.CurrentRoom;
            return MissionId == missionId && InstanceId == drone.GetInstanceID() &&
                PersistentId == drone.InternalID && Number == drone.DroneNumber &&
                Name == drone.DroneName && Health == drone.CurrentHitPoints &&
                MaxHealth == drone.TotalHitpoints && IsDead == drone.IsDead &&
                IsDisabled == drone.IsDisabledButAlive &&
                RoomInfo.SameLabel(RoomLabel, room == null ? null : room.LabelSimple);
        }

        internal DroneInfo(Drone drone)
        {
            InstanceId = drone.GetInstanceID();
            MissionId = Mission.Id;
            PersistentId = drone.InternalID;
            Number = drone.DroneNumber;
            Name = drone.DroneName;
            Health = drone.CurrentHitPoints;
            MaxHealth = drone.TotalHitpoints;
            IsDead = drone.IsDead;
            IsDisabled = drone.IsDisabledButAlive;
            var room = drone.CurrentRoom;
            RoomLabel = room == null ? null : RoomInfo.ReadLabel(room);
        }
    }
}
