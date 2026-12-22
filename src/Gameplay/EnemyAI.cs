using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed class TargetChoice
    {
        public EnemyHandle Enemy { get; }
        public ICombatTarget Target { get; set; }
        internal TargetChoice(BaseEnemy enemy, ICombatTarget target)
        { Enemy = new EnemyHandle(enemy); Target = target; }
    }

    public sealed class EnemyThinking
    {
        public EnemyHandle Enemy { get; }
        public float Elapsed { get; internal set; }
        public string State { get; }
        public object Data { get; set; }
        internal EnemyThinking(EnemyHandle enemy, string state) { Enemy = enemy; State = state; }
    }

    public static partial class Enemies
    {
        public static GameEvent<TargetChoice> ChoosingTarget { get; } = new GameEvent<TargetChoice>("enemy.target");
        public static GameEvent<EnemyHandle> Charging { get; } = new GameEvent<EnemyHandle>("enemy.charge");
        public static GameEvent<TargetChoice> Impact { get; } = new GameEvent<TargetChoice>("enemy.impact");
        public static GameEvent<EnemyHandle> Scanning { get; } = new GameEvent<EnemyHandle>("enemy.scan");

        private static readonly ContentRegistry<Behavior> states = new ContentRegistry<Behavior>();

        public static IDisposable RegisterState(ModContext owner, string name, Action<EnemyThinking> update,
            Action<EnemyThinking> enter = null, Action<EnemyThinking> exit = null)
        {
            if (update == null) throw new ArgumentNullException(nameof(update));
            return states.Register(owner, name, new Behavior { Owner = owner, Update = update, Enter = enter, Exit = exit });
        }

        private sealed class Behavior
        {
            internal ModContext Owner;
            internal Action<EnemyThinking> Update, Enter, Exit;
        }

        internal static IState State(EnemyHandle enemy, string id)
        {
            var behavior = states.Get(id);
            return behavior == null ? null : new CustomState(enemy, id, behavior);
        }

        private sealed class CustomState : IState
        {
            private readonly Behavior behavior;
            private readonly EnemyThinking context;
            private bool failed;
            public string StateId => context.State;
            public event ChangeStateDelegate ChangeState;

            internal CustomState(EnemyHandle enemy, string name, Behavior behavior)
            {
                this.behavior = behavior;
                context = new EnemyThinking(enemy, name);
            }

            public void EnterState() => Invoke(behavior.Enter);
            public void ExitState() => Invoke(behavior.Exit);
            public void Update()
            {
                if (!context.Enemy.IsCurrent) return;
                if (failed || states.Get(StateId) != behavior || behavior.Owner.IsDisposed)
                {
                    var brain = context.Enemy.Brain;
                    ChangeState?.Invoke((IState)brain.StatePatrol ?? brain.StateNil);
                    return;
                }
                context.Elapsed += Time.deltaTime;
                Invoke(behavior.Update);
            }

            private void Invoke(Action<EnemyThinking> action)
            {
                if (action != null && !behavior.Owner.IsDisposed &&
                    !behavior.Owner.Invoke(StateId, action, context)) failed = true;
            }
        }
    }

    public sealed partial class EnemyHandle
    {
        private static readonly FieldInfo brainField = AccessTools.Field(typeof(BaseEnemy), "_brain");
        private static readonly FieldInfo machine = AccessTools.Field(typeof(BaseEnemyBrain), "_stateMachine");
        public BaseEnemyBrain Brain => (BaseEnemyBrain)brainField.GetValue(Native);
        public string State => Native.CurrentState;
        public ICombatTarget Target => Native.CurrentTarget;
        public bool Detects(ICombatTarget target) => Valid(target) && !Native.IsTargetHidden(target);
        public bool Has(EnemyAiBehaviors behavior) => Native.HasBehavior(behavior);
        public ICombatTarget SelectTarget() => Native.SelectBestCombatTarget();

        private static bool Valid(ICombatTarget target) => target != null &&
            (!(target is UnityEngine.Object obj) || obj != null);

        private ActionResult Think(string name, Func<BaseEnemyBrain, ActionResult> action) =>
            Act("enemy." + name, value =>
            {
                if (value.IsDead || value.IsStunned || Brain == null) return World.Blocked("Enemy not ready.");
                return action(Brain);
            });

        private static ActionResult Enter(BaseEnemyBrain brain, IState state)
        {
            var controller = (StateMachine)machine.GetValue(brain);
            if (controller == null || state == null) return World.Blocked("Unsupported state for this brain.");
            controller.ChangeState(state);
            return ActionResult.Success;
        }

        public ActionResult Transition(string id) => Think("state", brain => Enter(brain, Enemies.State(this, id)));
        public ActionResult Patrol() => Think("patrol", brain => Enter(brain, brain.StatePatrol));
        public ActionResult Investigate(ICombatTarget target) => Think("investigate", brain =>
        {
            if (!Valid(target) || brain.StatePatrolCurious == null || brain.StatePatrol == null)
                return World.Blocked("No investigation target or behavior.");
            brain.StatePatrolCurious.Initialize(target, brain.StatePatrol);
            return Enter(brain, brain.StatePatrolCurious);
        });

        public ActionResult MoveTo(RoomHandle room) => Think("move", brain =>
        {
            if (room == null || !room.IsCurrent) return World.Stale();
            if (brain.StateNavigatePath == null || NavigationHelper.GetMainRoomWaypoint(room.Native) == null)
                return World.Blocked("No navigation state or waypoint.");
            Native.NavigateToRoomMainWaypoint(room.Native);
            return ActionResult.Success;
        });

        public ActionResult Retreat(float speed = 0) => Think("retreat", brain =>
        {
            if (brain.StateFlee == null || !ItemSpec.Valid(speed)) return World.Blocked("No flee state or invalid speed.");
            brain.StateFlee.Initialize(speed);
            return Enter(brain, brain.StateFlee);
        });

        public ActionResult Pursue(ICombatTarget target) => Think("pursue", brain =>
        {
            if (!Valid(target)) return World.Stale();
            if (Native is SwarmEnemy swarm)
            {
                swarm.SetCombatTarget(target);
                return ActionResult.Success;
            }
            if (brain is PatrolBotBrain patrol && patrol.StatePatrolBotCombat != null)
            {
                patrol.StatePatrolBotCombat.Initialize(target);
                return Enter(brain, patrol.StatePatrolBotCombat);
            }
            if (brain.StateCombat == null) return World.Blocked("No combat state.");
            brain.StateCombat.Initialize(target);
            return Enter(brain, brain.StateCombat);
        });

        public ActionResult Attack(ICombatTarget target, bool projectile = false) => Think("attack", brain =>
        {
            if (!Valid(target) || !Detects(target) || Vector3.Distance(Position, target.Position) > Native.AttackRadius)
                return World.Blocked("Target hidden or out of range.");
            Native.AttackTarget(target, projectile);
            return ActionResult.Success;
        });

        public ActionResult Charge(ICombatTarget target) => Think("charge", brain =>
        {
            if (!(Native is BruteEnemy) || !Valid(target) || target.ObjectCollider == null ||
                brain.StateCombatCharge == null || !Native.TargetIsInSameRoom(target))
                return World.Blocked("Brute needs a target in this room.");
            brain.SetCombatTarget(target);
            return Enter(brain, brain.StateCombatCharge);
        });

        public ActionResult Scan() => Think("scan", brain => brain is PatrolBotBrain patrol ?
            Enter(brain, patrol.StatePatrolBotScan) : World.Blocked("Requires a patrol bot."));

        public ActionResult Access(DoorHandle door, bool breach = false) => Think("door", brain =>
        {
            if (door == null || !door.IsCurrent || Native.CurrentRoom == null ||
                Array.Find(door.Rooms, room => room.Native == Native.CurrentRoom) == null) return World.Stale();
            if (!breach)
                return Has(EnemyAiBehaviors.OpensPoweredDoors) ? door.Open() : World.Blocked("Cannot open doors.");
            if (!Has(EnemyAiBehaviors.ChewsThroughDoors) || brain.StatePatrolChewDoor == null)
                return World.Blocked("Cannot breach doors.");
            brain.StatePatrolChewDoor.Initialize(door.Native);
            return Enter(brain, brain.StatePatrolChewDoor);
        });

        public ActionResult Hibernate(bool sleep = true) => Act("enemy.hibernate", enemy =>
        {
            // Hibernation deliberately uses the game's dead flag until wake-up.
            if (!(enemy is SlimeEnemy slime) || slime.IsDead && !slime.IsHibernating)
                return World.Blocked("Requires living or hibernating slime.");
            if (sleep == slime.IsHibernating) return ActionResult.Success;
            if (sleep) slime.ForceHibernation();
            else slime.UnHibernate();
            return ActionResult.Success;
        });

        public ActionResult Replicate(Vector3 direction) => Think("replicate", brain =>
        {
            if (!(Native is SlimeEnemy slime) || !World.Positive(direction.sqrMagnitude) || slime.IsHibernating)
                return World.Blocked("Requires awake slime and a direction.");
            return slime.ReplicateSlime(direction.normalized) ? ActionResult.Success : World.Blocked("No space to grow.");
        });
    }
}
