using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuskersAPI
{
    /// <summary>A live Unity object from one specific mission. Access on the main thread.</summary>
    public abstract class MissionObject<T> where T : UnityEngine.Object
    {
        private readonly T native;
        public int InstanceId { get; }
        public EntityKey Key => IsCurrent ? MissionEntities.Identify(native) : null;
        public string MissionId { get; }

        internal MissionObject(T value)
        {
            native = value;
            InstanceId = value.GetInstanceID();
            MissionId = Mission.Id;
        }

        public bool IsCurrent => GameThread.IsCurrent && MissionId != null && MissionId == Mission.Id &&
            Mission.IsCurrent && native != null && Contains(native);

        internal abstract bool Contains(T value);

        /// <summary>Advanced access. Never cache this object across scene changes.</summary>
        public T Native
        {
            get
            {
                if (!IsCurrent) throw new InvalidOperationException("Stale object or wrong thread.");
                return native;
            }
        }

        internal ActionResult Act(string name, Func<T, ActionResult> run) =>
            GameActions.Run(name, this, () =>
            {
                if (!IsCurrent) return World.Stale();
                if (DungeonManager.Instance.IsExiting) return World.Blocked("Mission is ending.");
                return run(native);
            });
    }

    public static partial class World
    {
        public static bool IsLoaded => GameThread.IsCurrent && Mission.IsCurrent;

        public static DroneHandle SelectedDrone => IsLoaded ? Wrap(DroneManager.Instance.CurrentDrone) : null;

        public static DroneHandle[] Drones => IsLoaded ? WrapAll(DroneManager.Instance.dronesList) : new DroneHandle[0];
        public static DroneHandle[] SalvageDrones => IsLoaded ? WrapAll(DroneManager.Instance.LootableDronesList) : new DroneHandle[0];

        public static RoomHandle[] Rooms
        {
            get
            {
                var list = new List<RoomHandle>();
                if (IsLoaded)
                    foreach (var room in DungeonManager.Instance.rooms)
                        if (room != null) list.Add(new RoomHandle(room));
                return list.ToArray();
            }
        }

        private static DroneHandle[] WrapAll(List<Drone> drones)
        {
            var list = new List<DroneHandle>();
            if (drones != null)
                foreach (var drone in drones)
                    if (drone != null) list.Add(new DroneHandle(drone));
            return list.ToArray();
        }

        internal static DroneHandle Wrap(Drone drone) => drone == null ? null : new DroneHandle(drone);
        internal static RoomHandle Wrap(Room room) => room == null ? null : new RoomHandle(room);

        public static DroneHandle FindDrone(int number)
        {
            if (!IsLoaded || number <= 0) return null;
            foreach (var drone in DroneManager.Instance.dronesList)
                if (drone != null && drone.DroneNumber == number) return Wrap(drone);
            return null;
        }

        public static DroneHandle FindDroneById(int persistentId)
        {
            if (!IsLoaded || persistentId <= 0) return null;
            foreach (var drone in DroneManager.Instance.dronesList)
                if (drone != null && drone.InternalID == persistentId) return Wrap(drone);
            return null;
        }

        public static DroneHandle Resolve(DroneInfo snapshot)
        {
            if (!IsLoaded || snapshot == null || snapshot.MissionId != Mission.Id) return null;
            foreach (var drone in DroneManager.Instance.dronesList)
                if (drone != null && drone.GetInstanceID() == snapshot.InstanceId) return Wrap(drone);
            return null;
        }

        public static RoomHandle FindRoom(string label)
        {
            if (!IsLoaded || string.IsNullOrEmpty(label)) return null;
            foreach (var room in DungeonManager.Instance.rooms)
                if (room != null && string.Equals(RoomInfo.ReadLabel(room), label, StringComparison.OrdinalIgnoreCase))
                    return Wrap(room);
            return null;
        }

        public static RoomHandle Resolve(RoomInfo snapshot)
        {
            if (!IsLoaded || snapshot == null || snapshot.MissionId != Mission.Id) return null;
            foreach (var room in DungeonManager.Instance.rooms)
                if (room != null && room.GetInstanceID() == snapshot.InstanceId) return Wrap(room);
            return null;
        }

        internal static bool Finite(float f) => !float.IsInfinity(f) && !float.IsNaN(f);
        internal static bool Positive(float f) => Finite(f) && f > 0;
        internal static ActionResult Stale() => ActionResult.Reject("Object no longer available.", ActionStatus.Stale);
        internal static ActionResult Blocked(string why) => ActionResult.Reject(why, ActionStatus.Unavailable);
    }

    public sealed partial class RoomHandle : MissionObject<Room>
    {
        internal RoomHandle(Room room) : base(room) { }
        internal override bool Contains(Room value) => Array.IndexOf(DungeonManager.Instance.rooms, value) >= 0;
        public string Label => RoomInfo.ReadLabel(Native);
        public RoomInfo Snapshot() => new RoomInfo(Native);
    }

    public sealed partial class DroneHandle : MissionObject<Drone>
    {
        internal DroneHandle(Drone drone) : base(drone) { }
        internal override bool Contains(Drone value)
        {
            var manager = DroneManager.Instance;
            return manager.dronesList.Contains(value) || manager.LootableDronesList?.Contains(value) == true;
        }

        public int PersistentId => Native.InternalID;
        public int Number => Native.DroneNumber;
        public string Name => Native.DroneName;
        public DroneInfo Snapshot() => new DroneInfo(Native);
        public RoomHandle Room => World.Wrap(Native.CurrentRoom);
        public bool IsSalvage
        {
            get
            {
                var drone = Native;
                return DroneManager.Instance.LootableDronesList?.Contains(drone) == true;
            }
        }
        public Vector3 Position => Native.Position;
        public Vector3 Heading => Native.transform.up;
        public Vector3 Velocity => Native.GetVelocityVectorRawNoDelta(Native.CurrentRawSpeed);
    }
}
