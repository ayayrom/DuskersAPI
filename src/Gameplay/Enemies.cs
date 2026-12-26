using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace DuskersAPI
{
    public enum EnemyKind { Brute, PatrolBot, Slime, Swarm, Companion }

    public sealed class EnemySpec
    {
        public EnemyKind Kind { get; }
        public float Health { get; }
        public float SpeedFactor { get; }
        public float DamageFactor { get; }
        public EnemyAiBehaviors? Behaviors { get; }
        public int SwarmSize { get; }
        public string StartState { get; }
        public string LootTable { get; }

        public EnemySpec(EnemyKind kind, float health = 0, float speedFactor = 1, float damageFactor = 1,
            EnemyAiBehaviors? behaviors = null, int swarmSize = 4, string startState = null, string lootTable = null)
        {
            if (!Enum.IsDefined(typeof(EnemyKind), kind) || !ItemSpec.Valid(health) || !ItemSpec.Valid(speedFactor) ||
                !ItemSpec.Valid(damageFactor) || swarmSize <= 0 || startState != null && !ContentId.IsValid(startState) ||
                lootTable != null && !ContentId.IsValid(lootTable)) throw new ArgumentException("Invalid enemy attributes.");
            Kind = kind;
            Health = health;
            SpeedFactor = speedFactor;
            DamageFactor = damageFactor;
            Behaviors = behaviors;
            SwarmSize = swarmSize;
            StartState = startState;
            LootTable = lootTable;
        }
    }

    public sealed class EnemyMovement
    {
        public EnemyHandle Enemy { get; }
        public RoomHandle Previous { get; }
        public RoomHandle Current { get; }
        internal EnemyMovement(BaseEnemy enemy, Room before, Room after)
        { Enemy = new EnemyHandle(enemy); Previous = World.Wrap(before); Current = World.Wrap(after); }
    }

    internal sealed class EnemyDetails
    {
        internal string Id;
        internal EnemySpec Spec;
        internal Vector3? Sighting;
        internal string PersistenceKey;
        internal bool Removed;
        internal bool Ready;
    }

    public static partial class Enemies
    {
        private static readonly Dictionary<BaseEnemy, EnemyDetails> tracked = new Dictionary<BaseEnemy, EnemyDetails>();
        internal static readonly FieldInfo Health = AccessTools.Field(typeof(BaseEnemy), "_currentHitpoints");

        public static ContentRegistry<EnemySpec> Types { get; } = new ContentRegistry<EnemySpec>();
        public static GameEvent<EnemyHandle> Spawned { get; } = new GameEvent<EnemyHandle>("enemy.spawned");
        public static GameEvent<EnemyHandle> Died { get; } = new GameEvent<EnemyHandle>("enemy.died");
        public static GameEvent<EnemyMovement> Moved { get; } = new GameEvent<EnemyMovement>("enemy.moved");
        public static GameEvent<EnemyHandle> Sighted { get; } = new GameEvent<EnemyHandle>("enemy.sighted");

        internal static EnemyDetails Detail(BaseEnemy enemy, bool create = false)
        {
            if (!tracked.TryGetValue(enemy, out var info) && create)
                tracked.Add(enemy, info = new EnemyDetails());
            return info;
        }

        internal static void Clear()
        {
            tracked.Clear();
            saves.Clear();
            store = null;
        }

        internal static void Ready(BaseEnemy enemy)
        {
            if (enemy == null) return;
            var info = Detail(enemy, true);
            if (info.Ready) return;
            var handle = new EnemyHandle(enemy);
            if (!handle.IsCurrent) return;
            info.Ready = true;
            if (info.Spec?.StartState != null) handle.Transition(info.Spec.StartState);
            if (handle.IsKnown) See(enemy);
            Spawned.Raise(handle);
        }

        private static bool Present(BaseEnemy enemy) => enemy != null && Detail(enemy)?.Removed != true &&
            !(enemy is SwarmEnemy member && member.swarmManager?.IsVaporizing == true);

        internal static bool Contains(BaseEnemy enemy) => Present(enemy) && EnemyManager.Instance != null &&
            EnemyManager.Instance.Enemies.Contains(enemy);

        public static EnemyHandle[] All
        {
            get
            {
                var list = new List<EnemyHandle>();
                if (World.IsLoaded && EnemyManager.Instance?.Enemies != null)
                    foreach (var value in EnemyManager.Instance.Enemies)
                        if (Present(value)) list.Add(new EnemyHandle(value));
                return list.ToArray();
            }
        }

        public static ActionResult Spawn(EnemyKind kind, RoomHandle room, out EnemyHandle created, int swarmSize = 4) =>
            Create(new EnemySpec(kind, swarmSize: swarmSize), null, room, out created);

        public static ActionResult Spawn(string id, RoomHandle room, out EnemyHandle created) =>
            Create(Types.Get(id), id, room, out created);

        private static ActionResult Create(EnemySpec spec, string id, RoomHandle room, out EnemyHandle created)
        {
            EnemyHandle handle = null;
            var result = GameActions.Run("enemy.spawn", room, () =>
            {
                if (room == null || !room.IsCurrent || EnemyManager.Instance == null) return World.Stale();
                if (spec == null || id != null && Types.Get(id) != spec || DungeonManager.Instance.IsExiting)
                    return World.Blocked("Spawn unavailable.");
                var waypoint = NavigationHelper.GetMainRoomWaypoint(room.Native);
                if (waypoint == null) return World.Blocked("No main waypoint.");
                var manager = EnemyManager.Instance;
                int before = manager.Enemies.Count;
                BaseEnemy enemy;
                switch (spec.Kind)
                {
                    case EnemyKind.Brute: enemy = manager.CreateBrute(waypoint); break;
                    case EnemyKind.PatrolBot: enemy = manager.CreatePatrolBot(waypoint); break;
                    case EnemyKind.Slime: enemy = manager.CreateSlime(waypoint, true); break;
                    case EnemyKind.Swarm:
                        enemy = manager.SpawnSwarm(waypoint.transform.position, spec.SwarmSize, room.Native).GetAlphaEnemy();
                        break;
                    case EnemyKind.Companion: enemy = manager.CreateDronesBestFriend(waypoint); break;
                    default: return ActionResult.Reject("Unknown enemy type.");
                }
                if (enemy == null) return World.Blocked("No enemy was created.");
                for (int i = before; i < manager.Enemies.Count; i++)
                {
                    var value = manager.Enemies[i];
                    var info = Detail(value, true);
                    info.Id = id;
                    info.Spec = spec;
                    if (spec.Health > 0) Health.SetValue(value, spec.Health);
                    if (spec.SpeedFactor != 1) value.AddSpeedModifier(Plugin.PluginId, spec.SpeedFactor);
                }
                handle = new EnemyHandle(enemy);
                return ActionResult.Success;
            });
            created = handle;
            return result;
        }

        public static ActionResult Populate(string id, RoomHandle[] rooms, float probability, int limit, int seed)
        {
            if (rooms == null || Types.Get(id) == null || !ItemSpec.Valid(probability) || probability > 1 || limit < 0)
                return ActionResult.Reject("Expected a registered enemy, rooms, probability and limit.");
            var random = new System.Random(seed);
            int count = 0;
            foreach (var room in rooms)
            {
                if (count >= limit) break;
                if (room == null || !room.IsCurrent || random.NextDouble() >= probability) continue;
                var result = Spawn(id, room, out _);
                if (!result.Succeeded) return result;
                count++;
            }
            return ActionResult.Success;
        }

        internal static void See(BaseEnemy enemy)
        {
            if (enemy == null || !World.IsLoaded || enemy.IsHidden) return;
            var info = Detail(enemy, true);
            info.Sighting = enemy.Position;
            if (Sighted.Count > 0) Sighted.Raise(new EnemyHandle(enemy));
        }
    }

    public sealed partial class RoomHandle
    {
        public EnemyHandle[] EnemyHandles
        {
            get
            {
                var room = Native;
                return Array.FindAll(DuskersAPI.Enemies.All, value => value.Native.CurrentRoom == room);
            }
        }
    }

    public sealed partial class EnemyHandle : MissionObject<BaseEnemy>
    {
        internal EnemyHandle(BaseEnemy value) : base(value) { }
        internal override bool Contains(BaseEnemy value) => Enemies.Contains(value);
        public string TypeId => Enemies.Detail(Native)?.Id;
        public EnemyKind Kind => Native is SwarmEnemy ? EnemyKind.Swarm : Native is PatrolBotEnemy ? EnemyKind.PatrolBot :
            Native is SlimeEnemy ? EnemyKind.Slime : Native is DronesBestFriend ? EnemyKind.Companion : EnemyKind.Brute;
        public Vector3 Position => Native.Position;
        public RoomHandle Room => World.Wrap(Native.CurrentRoom);
        public float Health => Native.CurrentHitPoints;
        public float MaxHealth => Enemies.Detail(Native)?.Spec?.Health > 0 ? Enemies.Detail(Native).Spec.Health : Native.TotalHitpoints;
        public bool IsHibernating => Native is SlimeEnemy slime && slime.IsHibernating;
        public bool IsDead => Native.IsDead && !IsHibernating;
        public bool IsStunned => Native.IsStunned;
        public bool IsKnown => Native.CurrentRoom != null &&
            (Native.CurrentRoom.IsVisible || Native.CurrentRoom.boardingVessel) && !Native.IsHidden;
        public Vector3? LastSeen => IsKnown ? (Vector3?)Position : Enemies.Detail(Native)?.Sighting;
        public bool IsBoarding => Native.CurrentRoom == DungeonManager.Instance.BoardingVessel;
        public bool IsAlpha => Native is SwarmEnemy member && member.swarmManager.IsAlphaEnemy(member);

        public ActionResult Relocate(RoomHandle room) => Act("enemy.relocate", enemy =>
        {
            if (room == null || !room.IsCurrent || enemy.IsDead) return World.Stale();
            var waypoint = NavigationHelper.GetMainRoomWaypoint(room.Native);
            if (waypoint == null) return World.Blocked("No room waypoint.");
            var position = waypoint.transform.position;
            position.z = enemy.transform.position.z;
            if (enemy is SwarmEnemy swarm)
            {
                swarm.swarmManager.SetSwarmPosition(position);
                foreach (var member in EnemyManager.Instance.Enemies)
                    if (member is SwarmEnemy child && child.swarmManager == swarm.swarmManager)
                    {
                        child.CurrentCorridor = null;
                        child.CurrentRoom = room.Native;
                    }
            }
            else
            {
                enemy.SetPosition(position);
                enemy.CurrentCorridor = null;
                enemy.CurrentRoom = room.Native;
            }
            return ActionResult.Success;
        });

        private static readonly FieldInfo members = AccessTools.Field(typeof(SwarmManager), "_swarmEnemies");

        public ActionResult Remove() => Act("enemy.remove", enemy =>
        {
            if (enemy is SwarmEnemy swarm)
            {
                var group = swarm.swarmManager;
                // Vaporize needs the models created by the native Start callback.
                if (group == null || !(members?.GetValue(group) is List<SwarmEnemy> list) ||
                    !list.Contains(swarm) || list.Exists(member => member == null || member.MainVisibleObject == null))
                    return World.Blocked("Wait for the swarm to finish spawning.");
                var alpha = group.GetAlphaEnemy();
                if (alpha == swarm || alpha == null)
                {
                    foreach (var member in list) Enemies.Detail(member, true).Removed = true;
                    group.Vaporize();
                    return ActionResult.Success;
                }
                // The manager keeps its own roster and uses the last member's
                // sound. Destroying that member alone leaves both references stale.
                list.Remove(swarm);
                if (group.asRSwarmContinuous == swarm.swarmContinuousSound)
                    group.asRSwarmContinuous = alpha.swarmContinuousSound;
            }
            Enemies.Detail(enemy, true).Removed = true;
            enemy.Vaporize();
            return ActionResult.Success;
        });

        public ActionResult Rescue() => Act("companion.rescue", enemy =>
        {
            if (!(enemy is DronesBestFriend friend) || enemy.IsDead) return World.Blocked("No living companion.");
            var result = Relocate(World.BoardingRoom);
            if (result.Succeeded) friend.StartTimedWag(2);
            return result;
        });
    }
}
