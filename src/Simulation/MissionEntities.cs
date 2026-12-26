using System;
using System.Collections.Generic;
using Object = UnityEngine.Object;

namespace DuskersAPI
{
    public enum EntityKind { Room, Corridor, Door, Drone, Device, Enemy, Deployable, Loot, Projectile, ShipUpgrade }

    /// <summary>One positive, kind-specific number within a mission. Never a Unity instance ID.</summary>
    public sealed class EntityKey : IEquatable<EntityKey>
    {
        public EntityKind Kind { get; }
        public int Number { get; }

        public EntityKey(EntityKind kind, int number)
        {
            if (number <= 0 || !Enum.IsDefined(typeof(EntityKind), kind)) throw new ArgumentOutOfRangeException();
            Kind = kind;
            Number = number;
        }

        public bool Equals(EntityKey other) => other != null && Kind == other.Kind && Number == other.Number;
        public override bool Equals(object obj) => Equals(obj as EntityKey);
        public override int GetHashCode() => unchecked(Number * 31 + (int)Kind);
        public override string ToString() => Kind + "/" + Number;
    }

    /// <summary>Stable layout slots and authority-assigned identities. Bind replicas after creating them,
    /// before resolving cross-references. All bindings expire on scene exit.</summary>
    public static class MissionEntities
    {
        private static readonly Dictionary<EntityKey, Object> forward = new Dictionary<EntityKey, Object>();
        private static readonly Dictionary<Object, EntityKey> reverse = new Dictionary<Object, EntityKey>();
        private static readonly Dictionary<Projectile, ProjectileLaunch> flights = new Dictionary<Projectile, ProjectileLaunch>();
        private static readonly Dictionary<EntityKind, int> last = new Dictionary<EntityKind, int>();
        private static readonly List<RoomItem> devices = new List<RoomItem>();
        private static string mission;

        internal static void Clear()
        {
            forward.Clear();
            reverse.Clear();
            flights.Clear();
            last.Clear();
            devices.Clear();
            mission = null;
        }

        private static bool Ready()
        {
            if (!World.IsLoaded) return false;
            if (mission == Mission.Id) return true;
            Clear();
            mission = Mission.Id;
            var dungeon = DungeonManager.Instance;
            for (int i = 0; i < dungeon.rooms.Length; i++) Register(EntityKind.Room, i + 1, dungeon.rooms[i]);
            for (int i = 0; i < dungeon.corridors.Length; i++)
            {
                var corridor = dungeon.corridors[i];
                if (corridor == null) continue;
                Register(EntityKind.Corridor, i + 1, corridor);
                Register(EntityKind.Door, i + 1, corridor.door);
            }
            foreach (var room in dungeon.rooms)
            {
                if (room == null || room.roomItems == null) continue;
                var installed = new List<RoomItem>();
                foreach (var item in room.roomItems)
                    if (item != null && Fixed(item)) installed.Add(item);
                installed.Sort((a, b) =>
                {
                    int type = string.CompareOrdinal(a.GetType().FullName, b.GetType().FullName);
                    return type == 0 ? ReceiverPatch.Compare(a, b) : type;
                });
                foreach (var item in installed)
                {
                    devices.Add(item);
                    Register(EntityKind.Device, devices.Count, item);
                }
            }
            if (dungeon.ShipUpgrades != null)
                for (int i = 0; i < dungeon.ShipUpgrades.Count; i++)
                    Register(EntityKind.ShipUpgrade, i + 1, dungeon.ShipUpgrades[i]);
            return true;
        }

        private static bool Fixed(RoomItem item) => item is DungeonPowerInlet || item is FuelAccess ||
            item is DungeonTerminal || item is DungeonDefense || item is TransporterReceiver || item is SwamSpawnVent;

        internal static IList<RoomItem> DeviceLayout()
        {
            if (!Ready()) throw new InvalidOperationException("No loaded mission.");
            int count = 0;
            foreach (var room in DungeonManager.Instance.rooms)
            {
                if (room == null || room.roomItems == null) continue;
                foreach (var item in room.roomItems)
                {
                    if (item == null || !Fixed(item)) continue;
                    if (item.roomLocation != room || !reverse.ContainsKey(item))
                        throw new InvalidOperationException("Changed mission device layout.");
                    count++;
                }
            }
            if (count != devices.Count) throw new InvalidOperationException("Incomplete mission device layout.");
            return devices;
        }

        private static bool Installed(RoomItem item) => item.roomLocation != null &&
            item.roomLocation.roomItems != null && item.roomLocation.roomItems.Contains(item);

        private static EntityKey Register(EntityKind kind, int number, Object native)
        {
            if (native == null) return null;
            var key = new EntityKey(kind, number);
            if (forward.TryGetValue(key, out var old) && !ReferenceEquals(old, null)) reverse.Remove(old);
            if (reverse.TryGetValue(native, out var existing)) forward.Remove(existing);
            forward[key] = native;
            reverse[native] = key;
            if (!last.TryGetValue(kind, out int prior) || number > prior) last[kind] = number;
            return key;
        }

        private static EntityKey Assign(EntityKind kind, Object value, int preferred = 0)
        {
            if (preferred > 0 && (!forward.TryGetValue(new EntityKey(kind, preferred), out var prior) || prior == null))
                return Register(kind, preferred, value);
            last.TryGetValue(kind, out int current);
            return Register(kind, checked(current + 1), value);
        }

        /// <summary>Returns null for an unsupported, destroyed or inactive object. Drone numbers match fleet
        /// and salvage slots. Enemy IDs prefer the native ID until a replica is explicitly bound.</summary>
        public static EntityKey Identify(Object native)
        {
            if (native == null || !Ready()) return null;
            if (native is Projectile projectile && !Flying(projectile)) return null;
            if (native is DropableItem removed && !Deployables.Contains(removed)) return null;
            if (native is LootItem pile && !Loot.Contains(pile)) return null;
            if (native is ShipUpgradeInGameObject unit && !OnShip(unit)) return null;
            if (native is BaseEnemy actor && !Enemies.Contains(actor)) return null;
            if (reverse.TryGetValue(native, out var existing) && !(native is Drone))
                return existing.Kind == EntityKind.Device && !Installed((RoomItem)native) ? null : existing;
            if (native is Drone drone && drone.DroneNumber > 0)
            {
                var drones = DroneManager.Instance;
                if (drones != null && (drones.dronesList?.Contains(drone) == true || drones.LootableDronesList?.Contains(drone) == true))
                    return existing != null && existing.Number == drone.DroneNumber ? existing :
                        Register(EntityKind.Drone, drone.DroneNumber, drone);
            }
            if (native is BaseEnemy enemy)
                return Assign(EntityKind.Enemy, enemy, enemy.Id);
            if (native is LootItem loot) return Assign(EntityKind.Loot, loot);
            if (native is DropableItem drop) return Assign(EntityKind.Deployable, drop);
            if (native is Projectile shot) return Assign(EntityKind.Projectile, shot);
            if (native is ShipUpgradeInGameObject hardware) return Assign(EntityKind.ShipUpgrade, hardware);
            return null;
        }

        private static bool OnShip(ShipUpgradeInGameObject item) =>
            item != null && DungeonManager.Instance?.ShipUpgrades?.Contains(item) == true;

        public static Object Resolve(EntityKey key)
        {
            if (key == null || !Ready()) return null;
            // Drone numbers follow fleet slots. Look them up on every resolution so
            // collecting salvage or reordering the fleet cannot return the old occupant.
            if (key.Kind != EntityKind.Drone && forward.TryGetValue(key, out var value))
            {
                if (value == null || value is Projectile p && !Flying(p) || value is DropableItem item && !Deployables.Contains(item))
                    return null;
                if (value is LootItem loot && !Loot.Contains(loot)) return null;
                if (key.Kind == EntityKind.Device && !Installed((RoomItem)value)) return null;
                if (value is ShipUpgradeInGameObject unit && !OnShip(unit)) return null;
                if (value is BaseEnemy e && !Enemies.Contains(e)) return null;
                return value;
            }
            if (key.Kind == EntityKind.Drone)
            {
                var drones = DroneManager.Instance;
                if (drones == null) return null;
                var drone = drones.dronesList?.Find(d => d != null && d.DroneNumber == key.Number) ??
                    drones.LootableDronesList?.Find(d => d != null && d.DroneNumber == key.Number);
                if (drone != null && Identify(drone)?.Equals(key) == true) return drone;
            }
            if (key.Kind == EntityKind.Enemy && EnemyManager.Instance != null)
                foreach (var enemy in EnemyManager.Instance.Enemies)
                    if (enemy != null && enemy.Id == key.Number && Identify(enemy)?.Equals(key) == true) return enemy;
            return null;
        }

        /// <summary>Replace a transient object's local binding with its authority's number. Layout slots are immutable.</summary>
        public static void Bind(EntityKey key, Object replica)
        {
            if (key == null || replica == null) throw new ArgumentNullException();
            if (!Ready()) throw new InvalidOperationException("No loaded mission.");
            bool valid = key.Kind == EntityKind.Enemy && replica is BaseEnemy enemy && Enemies.Contains(enemy) ||
                key.Kind == EntityKind.Loot && replica is LootItem loot && Loot.Contains(loot) ||
                key.Kind == EntityKind.Deployable && replica is DropableItem drop && Deployables.Contains(drop) ||
                key.Kind == EntityKind.ShipUpgrade && replica is ShipUpgradeInGameObject unit && OnShip(unit) ||
                key.Kind == EntityKind.Projectile && replica is Projectile p && Flying(p);
            if (!valid || key.Number > 100000000) throw new ArgumentException("Invalid replica binding.");
            if (!reverse.TryGetValue(replica, out var current) || !current.Equals(key))
                Register(key.Kind, key.Number, replica);
        }

        internal static bool Flying(Projectile p) => p != null && p.gameObject.activeSelf && p.State == ProjectileStateEnum.InFlight;

        internal static void Launched(ProjectileLaunch launch)
        {
            if (!Ready()) return;
            // Native SetId ignores subsequent launches when the same object leaves the pool.
            Assign(EntityKind.Projectile, launch.Projectile);
            flights[launch.Projectile] = launch;
        }

        internal static void RestoreFlight(EntityKey key, ProjectileLaunch launch)
        {
            Bind(key, launch.Projectile);
            flights[launch.Projectile] = launch;
        }

        internal static IEnumerable<ProjectileLaunch> Flights
        {
            get
            {
                foreach (var pair in flights)
                    if (Flying(pair.Key)) yield return pair.Value;
            }
        }
    }
}
