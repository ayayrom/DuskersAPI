using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Duskers.EnemyStates;
using UnityEngine;

namespace DuskersAPI
{
    internal static class EnemyState
    {
        private static readonly StateFields controls = new StateFields(typeof(BaseEnemyBrain),
            "IgnoreCombatWhileNavigating", "_startAngleRads", "_desiredAngleRads", "_rotateStep", "_rotateSpeed",
            "_isRotating", "WanderCheckTimer", "DroneMovingDoorChewTimer", "DroneIdleDoorChewTimer",
            "LureDoorChewTimer", "GeneralDoorChewTimer", "LastChewedDoorTimer", "ChargeCooldownTimer",
            "SeeStealthedDronesTimer", "CollisionMemoryTimer");
        private static readonly StateFields colony = new StateFields(typeof(SlimeBrain), "generalReplicateTimer",
            "combatReplicateTimer", "CheckForSplit");
        private static readonly Dictionary<Type, StateFields> timing = new Dictionary<Type, StateFields>
        {
            { typeof(StatePatrol), new StateFields(typeof(StatePatrol), "_localTargetSelectionTimer", "_fleeCheckTimer", "_stealthCheckTimer") },
            { typeof(StateCombat), new StateFields(typeof(StateCombat), "_targetSwapTimer") },
            { typeof(StatePatrolBotCombat), new StateFields(typeof(StatePatrolBotCombat), "_initialPauseTimer", "_postCombatTimer", "_lureStareTimer") },
            { typeof(StatePatrolBotScan), new StateFields(typeof(StatePatrolBotScan), "_sitStillTimer", "_degreesLeft", "_direction", "_idleTimer", "_doneWithInitialRotation") },
            { typeof(StatePatrolChewDoor), new StateFields(typeof(StatePatrolChewDoor), "_doorAttackTimer") },
            { typeof(StateCurious), new StateFields(typeof(StateCurious), "_sitAndStareTimer", "_totalMoveToLastKnownTimer", "_overallCuriousSeekTimer", "_finishedInitialLookRotation") },
            { typeof(StateFlee), new StateFields(typeof(StateFlee), "_fleeCheckTimer", "_overrideSpeed") },
            { typeof(StateSlimeHibernate), new StateFields(typeof(StateSlimeHibernate), "_hibernatingTimer") },
            { typeof(StateSlimeReplicate), new StateFields(typeof(StateSlimeReplicate), "_droneCheckTimer") },
            { typeof(StateNavigatePath), new StateFields(typeof(StateNavigatePath), "_overrideSpeed", "_firstNodeForRotating") },
            { typeof(StateCombatNavigate), new StateFields(typeof(StateNavigatePath), "_overrideSpeed", "_firstNodeForRotating") }
        };

        private static readonly Dictionary<Type, PropertyInfo[]> slots = new Dictionary<Type, PropertyInfo[]>();
        private static PropertyInfo[] Slots(BaseEnemyBrain brain)
        {
            var type = brain.GetType();
            if (!slots.TryGetValue(type, out var list))
            {
                list = Array.FindAll(type.GetProperties(BindingFlags.Instance | BindingFlags.Public),
                    p => p.DeclaringType.Assembly == typeof(BaseEnemyBrain).Assembly &&
                    typeof(IState).IsAssignableFrom(p.PropertyType) && p.GetIndexParameters().Length == 0 &&
                    !p.Name.StartsWith("StateGlobal", StringComparison.Ordinal));
                Array.Sort(list, (a, b) => string.CompareOrdinal(a.Name, b.Name));
                slots.Add(type, list);
            }
            return list;
        }

        // Resolve only the existing native states on this brain. Never look up a property,
        // method or type using a name read from the checkpoint.
        private static void WriteSlot(BinaryWriter w, BaseEnemyBrain brain, IState state)
        {
            if (state == null) { w.Label(""); return; }
            foreach (var slot in Slots(brain))
                if (ReferenceEquals(state, slot.GetValue(brain, null))) { w.Label(slot.Name); return; }
            throw new InvalidDataException("Unsupported enemy state " + state.StateId);
        }

        private static IState ReadSlot(BinaryReader r, BaseEnemyBrain brain)
        {
            var name = r.Label();
            if (name.Length == 0) return null;
            foreach (var slot in Slots(brain))
                if (slot.Name == name && slot.GetValue(brain, null) is IState state) return state;
            throw new InvalidDataException("Enemy state does not exist on this brain.");
        }

        private static StateMachine Child(IState state) => state is StatePatrol || state is StateCombat ?
            (StateMachine)StateFields.Field(state.GetType(), "_subStateMachine").GetValue(state) : null;

        private static object Value(IState state, string field) => StateFields.Field(state.GetType(), field).GetValue(state);

        private static void WriteState(BinaryWriter w, BaseEnemyBrain brain, IState state)
        {
            WriteSlot(w, brain, state);
            if (state == null) return;
            if (timing.TryGetValue(state.GetType(), out var fields)) fields.Write(w, state);
            if (state is StatePatrolChewDoor) w.Reference(Value(state, "_doorToChew"));
            if (state is StatePatrolBotCombat || state is StateCurious || state is StateCombatNavigate || state is StateSlimeCombat)
                w.Reference(Value(state, "_combatTarget"));
            if (state is StateStunned || state is StateNavigatePath || state is StateCurious)
                WriteSlot(w, brain, Value(state, "_returnState") as IState);
            if (state is StatePatrolBotCombat || state is StateCurious)
            {
                var last = Value(state, "_lastKnownTargetPosition") as TargetLocationPlaceholder;
                w.Write(last != null);
                if (last != null) { w.Vector(last.Position); w.Reference(last.CurrentRoom); w.Reference(last.CurrentCorridor); }
            }
            if (state is StateFlee || state is StateNavigatePath)
            {
                var node = Value(state, state is StateFlee ? "_currentRoomWaypoint" : "_targetWaypoint") as Waypoint;
                w.Reference(node?.Room);
                if (state is StateNavigatePath) MachineState.WritePath(w, state);
            }
        }

        private static IState ReadState(BinaryReader r, BaseEnemyBrain brain, StateMachine machine, IState parent, List<Action> apply)
        {
            var state = ReadSlot(r, brain);
            if (parent is StatePatrol && state != null && !(state is StateNavigatePath || state is StatePatrolIdle ||
                state is StatePatrolChewDoor || state is StateCurious || state is StatePatrolBotScan) ||
                parent is StateCombat && state != null && !(state is StateCombatCharge || state is StateCombatAttack || state is StateCombatNavigate))
                throw new InvalidDataException("Invalid nested enemy decision.");
            apply.Add(() => MachineState.Select(machine, state));
            if (state == null) return null;
            void Set(string name, object value)
            {
                var field = StateFields.Field(state.GetType(), name);
                if (value != null && !field.FieldType.IsInstanceOfType(value))
                    throw new InvalidDataException("Invalid state reference.");
                apply.Add(() => field.SetValue(state, value));
            }
            if (timing.TryGetValue(state.GetType(), out var fields)) apply.Add(fields.Read(r, state));
            if (state is StatePatrolChewDoor) Set("_doorToChew", r.Reference<Door>());
            if (state is StatePatrolBotCombat || state is StateCurious || state is StateCombatNavigate || state is StateSlimeCombat)
                Set("_combatTarget", r.Reference<ICombatTarget>());
            if (state is StateStunned || state is StateNavigatePath || state is StateCurious)
                Set("_returnState", ReadSlot(r, brain));
            if (state is StatePatrolBotCombat || state is StateCurious)
            {
                TargetLocationPlaceholder last = null;
                if (r.Flag())
                {
                    last = new TargetLocationPlaceholder(null);
                    StateFields.Field(typeof(TargetLocationPlaceholder), "_position").SetValue(last, r.Vector());
                    last.CurrentRoom = r.Reference<Room>();
                    last.CurrentCorridor = r.Reference<Corridor>();
                }
                Set("_lastKnownTargetPosition", last);
            }
            if (state is StateFlee || state is StateNavigatePath)
            {
                var room = r.Reference<Room>();
                Set(state is StateFlee ? "_currentRoomWaypoint" : "_targetWaypoint",
                    room == null ? null : NavigationHelper.GetMainRoomWaypoint(room));
                if (state is StateNavigatePath)
                {
                    var restore = MachineState.ReadPath(r, state, null);
                    apply.Add(() => restore(null));
                }
            }
            return state;
        }

        internal static void Write(BinaryWriter w, BaseEnemyBrain brain)
        {
            w.Write(brain != null);
            if (brain == null) return;
            w.Label(brain.GetType().Name);
            w.Reference(brain.CombatTarget);
            w.Reference(brain.CollisionTarget);
            w.Reference(brain.LastChewedDoor);
            w.Reference(brain.LastChewedDoorInRoom);
            w.Write(Time.time - brain.LastAttackTimestamp);
            controls.Write(w, brain);
            if (brain is SlimeBrain) colony.Write(w, brain);
            var state = MachineState.Current(MachineState.Machine(brain));
            WriteState(w, brain, state);
            var nested = Child(state);
            if (nested != null) WriteState(w, brain, MachineState.Current(nested));
        }

        internal static void Read(BinaryReader r, BaseEnemyBrain brain, List<Action> apply)
        {
            if (r.Flag() != (brain != null)) throw new InvalidDataException("Enemy controller mismatch.");
            if (brain == null) return;
            if (r.Label() != brain.GetType().Name) throw new InvalidDataException("Incompatible enemy controller.");
            var target = r.Reference<ICombatTarget>();
            var collision = r.Reference<ICombatTarget>();
            var door = r.Reference<Door>();
            var room = r.Reference<Room>();
            float attack = r.Real(-10000000, 10000000);
            apply.Add(() =>
            {
                StateFields.Field(typeof(BaseEnemyBrain), "_combatTarget").SetValue(brain, target);
                StateFields.Field(typeof(BaseEnemyBrain), "CollisionTarget").SetValue(brain, collision);
                brain.LastChewedDoor = door;
                brain.LastChewedDoorInRoom = room;
                brain.LastAttackTimestamp = Time.time - attack;
            });
            apply.Add(controls.Read(r, brain));
            if (brain is SlimeBrain) apply.Add(colony.Read(r, brain));
            var root = ReadState(r, brain, MachineState.Machine(brain), null, apply);
            var child = Child(root);
            if (child != null) ReadState(r, brain, child, root, apply);
        }
    }
}
