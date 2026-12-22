// Last edited: 2026-12-22T09:13:39Z by Aaron Ba
namespace DuskersAPI
{
    public sealed class DroneInfo
    {
        internal int InstanceId { get; }
        public int Number { get; }
        public string Name { get; }
        public float Health { get; }
        public float MaxHealth { get; }
        public bool IsDead { get; }
        public bool IsDisabled { get; }
        public string RoomLabel { get; }

        internal bool Matches(Drone drone)
        {
            var room = drone.CurrentRoom;
            return InstanceId == drone.GetInstanceID() && Number == drone.DroneNumber &&
                Name == drone.DroneName && Health == drone.CurrentHitPoints &&
                MaxHealth == drone.TotalHitpoints && IsDead == drone.IsDead &&
                IsDisabled == drone.IsDisabledButAlive &&
                RoomLabel == (room == null ? null : RoomInfo.ReadLabel(room));
        }

        internal DroneInfo(Drone drone)
        {
            InstanceId = drone.GetInstanceID();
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
