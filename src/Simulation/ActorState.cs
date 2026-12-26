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
            "VideoLossDuration", "TimeOfNextVideoRestore");
        private static readonly StateFields life = new StateFields(typeof(Drone),
            "IsDisabledButAlive", "CanBeFullyRepaired", "CanBeTowed", "isMicGlitching", "timerDelayUntilNextMicSound");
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

        internal static void WriteDrones(BinaryWriter w, bool extended)
        {
            var list = Drones();
            w.Size(list.Count, 128);
            foreach (var drone in list)
            {
                WriteActor(w, drone, drone.transform);
                bool fleet = DroneManager.Instance.dronesList.Contains(drone);
                w.Write(fleet);
                if (extended && fleet)
                {
                    // Entity keys follow slots. A drone-only transfer must also
                    // verify the occupant when the fleet has been reordered.
                    w.Write(drone.InternalID);
                    if (drone.InternalID <= 0) w.Label(drone.DroneName ?? "");
                }
                w.Write(drone.TotalHitpoints);
                drones.Write(w, drone);
                // Format 1 stored all three flags at the end of its drone schema.
                w.Write(drone.isGatheringLoot);
                w.Write(drone.isPumpingFuel);
                w.Write(drone.InterfaceDisconnected);
                if (extended) life.Write(w, drone);
            }
        }

        internal static void ReadDrones(BinaryReader r, List<Action> apply, bool extended)
        {
            var seen = new HashSet<Drone>();
            int count = r.Number(0, 128);
            if (count != Drones().Count) throw new InvalidDataException("Reconcile the drone roster before restoration.");
            for (int i = 0; i < count; i++)
            {
                var drone = ReadActor(r, seen, apply);
                bool fleet = r.Flag();
                if (fleet != DroneManager.Instance.dronesList.Contains(drone))
                    throw new InvalidDataException("Drone role mismatch.");
                if (extended && fleet && (r.ReadInt32() != drone.InternalID ||
                    drone.InternalID <= 0 && r.Label() != (drone.DroneName ?? "")))
                    throw new InvalidDataException("Fleet drone identity mismatch.");
                bool dead = drone.IsDead, repairable = drone.CanBeFullyRepaired, stunned = drone.IsStunned;
                bool micFault = drone.isMicGlitching;
                float maximum = r.Real(0, 10000000);
                apply.Add(() => droneMax.SetValue(drone, maximum));
                apply.Add(drones.Read(r, drone));
                // Keep the original wire layout. These two flags alone must never
                // start a pump without its source or issue an absent next command.
                // Equipment restores active pumps and Routes cancels local approaches.
                r.Flag();
                r.Flag();
                bool disconnected = r.Flag();
                var restoreLife = extended ? life.Read(r, drone) : null;
                apply.Add(() =>
                {
                    drone.InterfaceDisconnected = disconnected;
                    if (restoreLife != null) restoreLife();
                    else if (dead && !drone.IsDead)
                    {
                        drone.IsDisabledButAlive = false;
                        drone.CanBeTowed = false;
                    }
                    if (drone.IsBeingTowed) drone.CanBeTowed = false;
                    if (fleet) DroneDeathPatch.RestoreLife(drone, dead, micFault);
                    if (dead != drone.IsDead || repairable != drone.CanBeFullyRepaired || stunned != drone.IsStunned)
                        RefreshDrone(drone);
                });
            }
        }

        // Restore the two views without invoking Kill, Stun or an upgrade command.
        private static readonly FieldInfo body = StateFields.Field(typeof(Drone), "_imagePlaneRenderer");
        private static readonly FieldInfo schematic = StateFields.Field(typeof(Drone), "_imagePlaneSVRenderer");
        private static readonly FieldInfo original = StateFields.Field(typeof(Drone), "startMtl");
        private static readonly FieldInfo originalSV = StateFields.Field(typeof(Drone), "startMtlSV");
        private static readonly FieldInfo startColor = StateFields.Field(typeof(Drone), "startColor");

        internal static void RefreshDrone(Drone drone)
        {
            var color = (Color)startColor.GetValue(drone);
            var material = (Material)original.GetValue(drone);
            var mapMaterial = (Material)originalSV.GetValue(drone);
            if (drone.IsDead)
            {
                bool disabled = drone.CanBeFullyRepaired;
                material = disabled ? drone.DisabledMaterialDV : drone.DeathMtl;
                mapMaterial = disabled ? drone.DisabledMaterialSV : drone.DeathMtlSV;
                color = disabled ? drone.DisabledColor : drone.DeadColor;
            }
            else if (drone.IsStunned && drone.StunMtl != null)
            {
                material = drone.StunMtl;
                mapMaterial = drone.StunMtlSV;
            }
            else if (drone.IsHidden) color.a = 0.5f;
            Paint((Renderer)body.GetValue(drone), material, color);
            Paint((Renderer)schematic.GetValue(drone), mapMaterial, color);
        }

        private static void Paint(Renderer renderer, Material material, Color color)
        {
            if (renderer == null || material == null) return;
            renderer.material = material;
            renderer.material.color = color;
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
