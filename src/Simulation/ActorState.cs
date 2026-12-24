using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace DuskersAPI
{
    internal static class ActorState
    {
        private static readonly StateFields drones = new StateFields(typeof(Drone),
            "_isDead", "IsInSpace", "isBeingPulledOut", "IsBraking", "_directionalBrakesDelayTimer",
            "HasMoved", "isMoving", "isMovingForwardBack", "isMovingBackwards", "_heading", "CurrentMaxSpeed", "CurrentRawSpeed",
            "IsStunned", "TimeStunned", "StunPosition",
            "TimeInMission", "VideoSignalLost", "TimeOfNextVideoLoss", "TimeOfNextWarningVideoLoss",
            "VideoLossDuration", "TimeOfNextVideoRestore", "isGatheringLoot", "isPumpingFuel", "InterfaceDisconnected");
        private static readonly StateFields enemies = new StateFields(typeof(BaseEnemy),
            "_currentSpeed", "LastVelocity", "_isDead", "TimeStunned", "IsStunned", "StunPosition", "TravelingInShip");
        private static readonly FieldInfo enemyBrain = StateFields.Field(typeof(BaseEnemy), "_brain");
        private static readonly FieldInfo swarmBrain = StateFields.Field(typeof(SwarmManager), "_brain");
        private static readonly FieldInfo enemyHp = StateFields.Field(typeof(BaseEnemy), "_currentHitpoints");
        private static readonly FieldInfo droneHp = StateFields.Field(typeof(Drone), "currentHitPoints");
        private static readonly FieldInfo droneMax = StateFields.Field(typeof(Drone), "_totalHitpoints");

        internal static List<Drone> Drones()
        {
            var result = new List<Drone>();
            foreach (var drone in World.Drones) result.Add(drone.Native);
            foreach (var drone in World.SalvageDrones)
                if (!result.Contains(drone.Native)) result.Add(drone.Native);
            return result;
        }

        private static void WriteActor(BinaryWriter w, ICombatTarget actor, Transform transform)
        {
            w.Reference(actor, false);
            w.Reference(actor.CurrentRoom);
            w.Reference(actor.CurrentCorridor);
            // A drone's moving root owns the collider and children. Its body can
            // have a local offset, so capture the root and the body's rotation.
            w.Vector(actor is Drone drone ? drone.GetDronePosition() : transform.position);
            w.Vector(transform.eulerAngles);
            w.Write(actor.CurrentHitPoints);
        }

        private static T ReadActor<T>(BinaryReader r, HashSet<T> seen, List<Action> apply) where T : MonoBehaviour, ICombatTarget
        {
            var actor = r.Reference<T>(false);
            if (!seen.Add(actor)) throw new InvalidDataException("Duplicate actor.");
            var room = r.Reference<Room>();
            var corridor = r.Reference<Corridor>();
            var position = r.Vector();
            var rotation = r.Vector();
            float health = r.Real(-10000000, 10000000);
            var hp = actor is Drone ? droneHp : enemyHp;
            apply.Add(() =>
            {
                if (actor is Drone drone)
                {
                    drone.MoveToPosition(position);
                    drone.SetRotation(Quaternion.Euler(rotation));
                }
                else if (actor is BaseEnemy enemy)
                {
                    enemy.SetPosition(position);
                    actor.transform.eulerAngles = rotation;
                }
                if (actor.CurrentRoom != room) actor.CurrentRoom = room;
                if (actor.CurrentCorridor != corridor) actor.CurrentCorridor = corridor;
                hp.SetValue(actor, health);
            });
            return actor;
        }

        internal static void WriteDrones(BinaryWriter w)
        {
            var list = Drones();
            w.Size(list.Count, 128);
            foreach (var drone in list)
            {
                WriteActor(w, drone, drone.transform);
                w.Write(DroneManager.Instance.dronesList.Contains(drone));
                w.Write(drone.TotalHitpoints);
                drones.Write(w, drone);
            }
        }

        internal static void ReadDrones(BinaryReader r, List<Action> apply)
        {
            var seen = new HashSet<Drone>();
            int count = r.Number(0, 128);
            if (count != Drones().Count) throw new InvalidDataException("Reconcile the drone roster before restoration.");
            for (int i = 0; i < count; i++)
            {
                var drone = ReadActor(r, seen, apply);
                if (r.Flag() != DroneManager.Instance.dronesList.Contains(drone))
                    throw new InvalidDataException("Drone role mismatch.");
                float maximum = r.Real(0, 10000000);
                apply.Add(() => droneMax.SetValue(drone, maximum));
                apply.Add(drones.Read(r, drone));
            }
        }

        private static BaseEnemyBrain Group(BaseEnemy enemy, HashSet<SwarmManager> seen)
        {
            if (!(enemy is SwarmEnemy member) || member.swarmManager == null || !seen.Add(member.swarmManager))
                return null;
            return (BaseEnemyBrain)swarmBrain.GetValue(member.swarmManager);
        }

        internal static void WriteEnemies(BinaryWriter w)
        {
            var list = Enemies.All;
            w.Size(list.Length, 4096);
            var groups = new HashSet<SwarmManager>();
            foreach (var item in list)
            {
                var enemy = item.Native;
                WriteActor(w, enemy, enemy.transform);
                w.Write((int)item.Kind);
                enemies.Write(w, enemy);
                EnemyState.Write(w, (BaseEnemyBrain)enemyBrain.GetValue(enemy));
                EnemyState.Write(w, Group(enemy, groups));
            }
        }

        internal static void ReadEnemies(BinaryReader r, List<Action> apply)
        {
            var seen = new HashSet<BaseEnemy>();
            var groups = new HashSet<SwarmManager>();
            var live = Enemies.All;
            int count = r.Number(0, 4096);
            if (count != live.Length) throw new InvalidDataException("Reconcile the enemy roster before restoration.");
            var kinds = new Dictionary<BaseEnemy, EnemyKind>();
            foreach (var item in live) kinds.Add(item.Native, item.Kind);
            for (int i = 0; i < count; i++)
            {
                var enemy = ReadActor(r, seen, apply);
                if (!kinds.TryGetValue(enemy, out var kind) || r.Choice<EnemyKind>() != kind)
                    throw new InvalidDataException("Enemy type mismatch.");
                apply.Add(enemies.Read(r, enemy));
                EnemyState.Read(r, (BaseEnemyBrain)enemyBrain.GetValue(enemy), apply);
                EnemyState.Read(r, Group(enemy, groups), apply);
            }
        }
    }
}
