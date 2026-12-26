using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private EnemyHandle guard, sentry, swarm, slime, friend;
    private RoomHandle den;
    private int thought, entered, left, scans, moved, deaths;
    private IDisposable customState;
    private LootHandle dropped;
    private int collected, delivered;
    private string visit, enemyKey;
    private int residentRoom;

    private bool CheckRevisit()
    {
        if (visit == null)
        {
            visit = Mission.Id;
            Enemies.Types.Register(mod, "returning", new EnemySpec(EnemyKind.Brute, 125));
            var room = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.Waypoints.Length > 0);
            residentRoom = Array.IndexOf(DungeonManager.Instance.rooms, room.Native);
            Ok(Enemies.Spawn(mod.ContentIdFor("returning"), room, out var resident), "resident");
            Ok(resident.Persist(), "persist enemy");
            enemyKey = resident.PersistenceKey;
            Ok(MissionControl.Restart(), "campaign reload");
            frames = 0;
            return false;
        }
        if (visit == Mission.Id) return false;
        var restored = Array.Find(Enemies.All, enemy => enemy.PersistenceKey == enemyKey);
        Check(restored != null && restored.Health == 125 && restored.Room.Native == DungeonManager.Instance.rooms[residentRoom],
            "restored resident " + restored?.Room?.Label + " expected " + residentRoom);
        Ok(restored.Persist(false), "forget resident");
        Ok(restored.Remove(), "remove resident");
        Log("restored enemy on board reload");
        return true;
    }

    private void SpawnEnemies()
    {
        Check(Api.Supports("enemies"), "enemy hooks");
        den = Array.Find(World.Rooms, room => !room.IsBoardingVessel && room.Waypoints.Length != 0);
        Equipment.Items.Register(mod, "part", new ItemSpec("Part"));
        Loot.Tables.Register(mod, "parts", new LootTable(new LootEntry(new Ingredient(mod.ContentIdFor("part"), 2))));
        Loot.Dropped.Subscribe(mod, item => dropped = item);
        Loot.Delivered.Subscribe(mod, item => delivered += item.Count);
        Cargo.Collected.Subscribe(mod, item => collected++);
        customState = Enemies.RegisterState(mod, "watch", state => thought++, state => entered++, state => left++);
        Enemies.Types.Register(mod, "guard", new EnemySpec(EnemyKind.Brute, 155, 0.8f, 0.4f,
            EnemyAiBehaviors.AttacksProbes | EnemyAiBehaviors.AttractedToLures | EnemyAiBehaviors.DetectsStealth,
            startState: mod.ContentIdFor("watch"), lootTable: mod.ContentIdFor("parts")));
        Enemies.Scanning.Subscribe(mod, bot => scans++);
        Enemies.Moved.Subscribe(mod, movement => moved++);
        Enemies.Died.Subscribe(mod, dead => deaths++);
        Ok(Enemies.Spawn(mod.ContentIdFor("guard"), den, out guard), "guard");
        Ok(Enemies.Spawn(EnemyKind.PatrolBot, den, out sentry), "patrol");
        Check(guard.IsCurrent && guard.MaxHealth == 155 && guard.Health == 155 &&
            guard.Has(EnemyAiBehaviors.AttacksProbes) && !guard.Has(EnemyAiBehaviors.Wanders),
            "enemy attributes " + guard.Health);
        Log("spawned guard and sentry in " + den.Label);
    }

    private void EnemyBehaviors()
    {
        Check(entered == 1 && thought > 0 && guard.State == mod.ContentIdFor("watch"),
            "AI state " + guard.State + " enter " + entered + " ticks " + thought);
        customState.Dispose();
        var drone = World.Drones[0];
        using (Enemies.ChoosingTarget.Subscribe(mod, choice => choice.Target = drone.Native))
            Check(ReferenceEquals(guard.SelectTarget(), drone.Native), "target override");
        Ok(sentry.Scan(), "sentry scan");
        Check(scans > 0, "scan event");
        var other = Array.Find(World.Rooms, room => !room.IsBoardingVessel && room.Native != den.Native);
        int before = moved;
        Ok(sentry.Relocate(other), "relocate sentry");
        Check(sentry.Room.Native == other.Native && moved > before, "enemy room movement");
        Ok(Enemies.Spawn(EnemyKind.Swarm, other, out swarm, 3), "swarm");
        Check(!swarm.Remove().Succeeded && swarm.IsCurrent, "premature swarm removal");
        Ok(Enemies.Spawn(EnemyKind.Slime, den, out slime), "slime");
        Ok(Enemies.Spawn(EnemyKind.Companion, other, out friend), "companion");
        Log("AI ticks " + thought + ", room transitions " + moved);
    }

    private void FinishEnemies()
    {
        Check(left == 1 && guard.State != mod.ContentIdFor("watch"), "AI cleanup " + guard.State);
        Check(swarm.Kind == EnemyKind.Swarm && swarm.IsAlpha, "swarm alpha");
        Ok(slime.Hibernate(), "slime sleep");
        Check(slime.IsHibernating && !slime.IsDead, "hibernation status");
        Ok(slime.Hibernate(false), "slime wake");
        Ok(friend.Rescue(), "companion rescue");
        Check(friend.IsBoarding, "companion in boarding room");
        guard.Native.TakeDamage(1000, DamageType.Impact, World.Drones[0].Native);
        Check(guard.IsDead && deaths > 0, "enemy death");
        Check(dropped != null && dropped.IsCurrent && dropped.Bonus.Count == 2, "salvage drop");
        Ok(sentry.Remove(), "remove sentry");
        Check(!sentry.IsCurrent, "stale sentry");
        var group = ((SwarmEnemy)swarm.Native).swarmManager;
        var last = Array.FindLast(Enemies.All, e => e.Native is SwarmEnemy member && member.swarmManager == group);
        Check(!last.IsAlpha, "expected a follower");
        var key = MissionEntities.Identify(last.Native);
        var memberToRemove = last.Native;
        Ok(last.Remove(), "remove one follower");
        Check(!last.IsCurrent && swarm.IsCurrent && swarm.IsAlpha, "follower removal destroyed the group");
        Check(key != null && MissionEntities.Resolve(key) == null && MissionEntities.Identify(memberToRemove) == null,
            "removed follower still bound");
        Ok(slime.Remove(), "remove slime");
        Ok(friend.Remove(), "remove companion");
        Log("enemy bookkeeping, AI, rescue, damage and removal passed");
    }

    private void GatherDrop()
    {
        var drone = Array.Find(World.Drones, d => d.Native.Upgrades.Exists(u => u is GathererUpgrade));
        int initial = drone.Scrap;
        var room = drone.Native.CurrentRoom;
        drone.Native.CurrentRoom = dropped.Room.Native;
        Ok(dropped.Room.SetExplored(true), "explore salvage room");
        Ok(dropped.SetHidden(true), "hide");
        Check(dropped.Hidden, "hidden drop");
        Ok(dropped.SetHidden(false), "reveal");
        Ok(drone.Gather(dropped), "gather");
        Check(!dropped.IsCurrent && drone.Scrap == initial + 1 && collected == 1 && delivered == 0 &&
            Equipment.Current.Count(mod.ContentIdFor("part")) == 0, "delivery deferred");
        drone.Native.CurrentRoom = room;
    }
}
