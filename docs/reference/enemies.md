# Enemies and combat

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Show visible enemies and create a guard](../enemies.md) · [See how much damage a hit actually caused](../combat.md)

[`Enemies`](#enemies) · [`EnemyHandle`](#enemyhandle) · [`EnemyKind`](#enemykind) · [`EnemySpec`](#enemyspec) · [`EnemyMovement`](#enemymovement) · [`EnemyThinking`](#enemythinking) · [`TargetChoice`](#targetchoice) · [`VentHandle`](#venthandle) · [`Combat`](#combat) · [`DamageHit`](#damagehit) · [`DamageSpec`](#damagespec) · [`WeaponSpec`](#weaponspec) · [`Shot`](#shot) · [`ShotResult`](#shotresult)

## Enemies

```csharp
public static class Enemies
{
    public static EnemyHandle[] All { get; }
    public static GameEvent<EnemyHandle> Charging { get; }
    public static GameEvent<TargetChoice> ChoosingTarget { get; }
    public static GameEvent<EnemyHandle> Died { get; }
    public static GameEvent<TargetChoice> Impact { get; }
    public static GameEvent<EnemyMovement> Moved { get; }
    public static GameEvent<VentHandle> Outbreak { get; }
    public static GameEvent<EnemyHandle> Scanning { get; }
    public static GameEvent<EnemyHandle> Sighted { get; }
    public static GameEvent<EnemyHandle> Spawned { get; }
    public static ContentRegistry<EnemySpec> Types { get; }

    public static ActionResult Populate(string id, RoomHandle[] rooms, float probability, int limit,
        int seed);
    public static IDisposable RegisterState(ModContext owner, string name,
        Action<EnemyThinking> update, Action<EnemyThinking> enter = null,
        Action<EnemyThinking> exit = null);
    public static ActionResult Spawn(EnemyKind kind, RoomHandle room, out EnemyHandle created,
        int swarmSize = 4);
    public static ActionResult Spawn(string id, RoomHandle room, out EnemyHandle created);
}
```

[Enemies.cs](../../src/Gameplay/Enemies.cs) · [EnemyAI.cs](../../src/Gameplay/EnemyAI.cs) · [EnemyPersistence.cs](../../src/Gameplay/EnemyPersistence.cs) · [Vents.cs](../../src/Gameplay/Vents.cs)

## EnemyHandle

```csharp
public sealed class EnemyHandle : MissionObject<BaseEnemy>
{
    public BaseEnemyBrain Brain { get; }
    public float Health { get; }
    public bool IsAlpha { get; }
    public bool IsBoarding { get; }
    public bool IsDead { get; }
    public bool IsHibernating { get; }
    public bool IsKnown { get; }
    public bool IsStunned { get; }
    public EnemyKind Kind { get; }
    public Vector3? LastSeen { get; }
    public float MaxHealth { get; }
    public string PersistenceKey { get; }
    public Vector3 Position { get; }
    public RoomHandle Room { get; }
    public string State { get; }
    public ICombatTarget Target { get; }
    public string TypeId { get; }

    public ActionResult Access(DoorHandle door, bool breach = false);
    public ActionResult Attack(ICombatTarget target, bool projectile = false);
    public ActionResult Charge(ICombatTarget target);
    public bool Detects(ICombatTarget target);
    public ActionResult DirectSwarm(RoomHandle target, float flightSpeed);
    public bool Has(EnemyAiBehaviors behavior);
    public ActionResult Hibernate(bool sleep = true);
    public ActionResult Investigate(ICombatTarget target);
    public ActionResult MoveTo(RoomHandle room);
    public ActionResult Patrol();
    // Opt in a named custom enemy to returning on later visits to this ship.
    public ActionResult Persist(bool enabled = true);
    public ActionResult Pursue(ICombatTarget target);
    public ActionResult Relocate(RoomHandle room);
    public ActionResult Remove();
    public ActionResult Replicate(Vector3 direction);
    public ActionResult Rescue();
    public ActionResult Retreat(float speed = 0);
    public ActionResult Scan();
    public ICombatTarget SelectTarget();
    public ActionResult Transition(string id);
}
```

[Enemies.cs](../../src/Gameplay/Enemies.cs) · [EnemyAI.cs](../../src/Gameplay/EnemyAI.cs) · [EnemyPersistence.cs](../../src/Gameplay/EnemyPersistence.cs) · [Vents.cs](../../src/Gameplay/Vents.cs)

## EnemyKind

```csharp
public enum EnemyKind
{
    Brute = 0,
    PatrolBot = 1,
    Slime = 2,
    Swarm = 3,
    Companion = 4,
}
```

[Enemies.cs](../../src/Gameplay/Enemies.cs)

## EnemySpec

```csharp
public sealed class EnemySpec
{
    public EnemySpec(EnemyKind kind, float health = 0, float speedFactor = 1,
        float damageFactor = 1, EnemyAiBehaviors? behaviors = null, int swarmSize = 4,
        string startState = null, string lootTable = null);

    public EnemyAiBehaviors? Behaviors { get; }
    public float DamageFactor { get; }
    public float Health { get; }
    public EnemyKind Kind { get; }
    public string LootTable { get; }
    public float SpeedFactor { get; }
    public string StartState { get; }
    public int SwarmSize { get; }
}
```

[Enemies.cs](../../src/Gameplay/Enemies.cs)

## EnemyMovement

```csharp
public sealed class EnemyMovement
{
    public RoomHandle Current { get; }
    public EnemyHandle Enemy { get; }
    public RoomHandle Previous { get; }
}
```

[Enemies.cs](../../src/Gameplay/Enemies.cs)

## EnemyThinking

```csharp
public sealed class EnemyThinking
{
    public object Data { get; set; }
    public float Elapsed { get; }
    public EnemyHandle Enemy { get; }
    public string State { get; }
}
```

[EnemyAI.cs](../../src/Gameplay/EnemyAI.cs)

## TargetChoice

```csharp
public sealed class TargetChoice
{
    public EnemyHandle Enemy { get; }
    public ICombatTarget Target { get; set; }
}
```

[EnemyAI.cs](../../src/Gameplay/EnemyAI.cs)

## VentHandle

```csharp
public sealed class VentHandle : MissionObject<SwamSpawnVent>
{
    public bool Active { get; }
    public int Released { get; }
    public float Remaining { get; }
    public RoomHandle Room { get; }

    public ActionResult Release(int count);
    public ActionResult SetActive(bool active, float seconds = 0, bool resetLimit = false);
}
```

[Vents.cs](../../src/Gameplay/Vents.cs)

## Combat

```csharp
public static class Combat
{
    public static GameEvent<DamageHit> AfterDamage { get; }
    public static GameEvent<DamageHit> BeforeDamage { get; }
    public static GameEvent<DamageHit> Destroyed { get; }
    public static GameEvent<Shot> Ended { get; }
    // Currently flying native and API launches. Objects are recycled after impact.
    public static ProjectileLaunch[] InFlight { get; }
    public static GameEvent<Shot> Launched { get; }
    public static GameEvent<Shot> Moving { get; }
    public static GameEvent<ProjectileLaunch> ProjectileLaunched { get; }
    public static ContentRegistry<DamageSpec> Types { get; }
    public static ContentRegistry<WeaponSpec> Weapons { get; }

    public static ActionResult Area(Vector2 center, float radius, float damage,
        DamageType type = DamageType.Splash, ICombatTarget source = null, string damageId = null,
        Predicate<ICombatTarget> include = null, bool falloff = true);
    public static float Cooldown(string id, ICombatTarget source);
    public static ActionResult Fire(string id, ICombatTarget source, ICombatTarget target,
        out Shot shot);
    public static ActionResult Hit(IDamagableObject target, float amount,
        DamageType type = DamageType.Physical, ICombatTarget source = null, string damageId = null);
    public static IDisposable Resist(ModContext owner, Predicate<DamageHit> applies, float fraction,
        int priority = 0);
    public static ActionResult Stun(ICombatTarget target, float seconds);
    // All live mission combatants, doors and damageable room devices within an XY radius.
    public static ICombatTarget[] Targets(Vector2 center, float radius);
    public static Shot TrackedShot(Projectile projectile);
}
```

[Combat.cs](../../src/Gameplay/Combat.cs) · [Damage.cs](../../src/Gameplay/Damage.cs) · [Presentation.cs](../../src/Gameplay/Presentation.cs) · [Weapons.cs](../../src/Gameplay/Weapons.cs) · [FlightCheckpoint.cs](../../src/Simulation/FlightCheckpoint.cs)

## DamageHit

```csharp
public sealed class DamageHit : Cancellable
{
    public float Amount { get; set; }
    public ICombatTarget Attacker { get; }
    public string DamageId { get; }
    public float HealthAfter { get; }
    public float HealthBefore { get; }
    public float Requested { get; }
    public IDamagableObject Target { get; }
    public DamageType Type { get; }
}
```

[Combat.cs](../../src/Gameplay/Combat.cs)

## DamageSpec

Custom damage retains a native damage type for game calculations.

```csharp
public sealed class DamageSpec
{
    public DamageSpec(DamageType type, float stunSeconds = 0, float impulse = 0);

    public float Impulse { get; }
    public float StunSeconds { get; }
    public DamageType Type { get; }
}
```

[Damage.cs](../../src/Gameplay/Damage.cs)

## WeaponSpec

```csharp
public sealed class WeaponSpec
{
    public WeaponSpec(float damage, float range, float speed, float cooldown = 0,
        int accuracy = 100, float blastRadius = 0, DamageType type = DamageType.Physical,
        string damageId = null, ProjectileTypeEnum model = ProjectileTypeEnum.Small,
        bool guided = true);

    public int Accuracy { get; }
    public float BlastRadius { get; }
    public float Cooldown { get; }
    public float Damage { get; }
    public string DamageId { get; }
    public bool Guided { get; }
    public ProjectileTypeEnum Model { get; }
    public float Range { get; }
    public float Speed { get; }
    public DamageType Type { get; }
}
```

[Weapons.cs](../../src/Gameplay/Weapons.cs)

## Shot

One pooled projectile. Position and velocity use the mission's XY plane.

```csharp
public sealed class Shot : Cancellable
{
    public ICombatTarget Collision { get; }
    public ActionResult DamageResult { get; }
    public float Distance { get; }
    public bool Guided { get; set; }
    public Projectile Native { get; }
    public Vector2 Position { get; }
    public ShotResult Result { get; }
    public ICombatTarget Source { get; }
    public ICombatTarget Target { get; }
    public Vector2 Velocity { get; set; }
    public WeaponSpec Weapon { get; }
    public string WeaponId { get; }
}
```

[Weapons.cs](../../src/Gameplay/Weapons.cs)

## ShotResult

```csharp
public enum ShotResult
{
    Flying = 0,
    Hit = 1,
    Missed = 2,
    OutOfRange = 3,
    Cancelled = 4,
    TargetLost = 5,
}
```

[Weapons.cs](../../src/Gameplay/Weapons.cs)
