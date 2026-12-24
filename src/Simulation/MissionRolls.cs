using System;
using System.Collections.Generic;
using System.Reflection;
using Duskers.EnemyStates;
using HarmonyLib;
using UnityRandom = UnityEngine.Random;

namespace DuskersAPI
{
    // This version of Unity exposes a seed, but no restorable generator state.
    // In a seeded mission, route gameplay rolls to a stream we can checkpoint.
    // Leave Unity's global generator available for the HUD, effects and other mods.
    [HarmonyPatch]
    internal static class MissionRolls
    {
        private static Random Active => Determinism.Rolls != null && World.IsLoaded ? Determinism.Rolls : null;

        internal static int Integer(int min, int max)
        {
            var stream = Active;
            if (stream == null) return UnityRandom.Range(min, max);
            return min == max ? min : min < max ? stream.Next(min, max) : stream.Next(max, min);
        }

        private static float Real(float min, float max)
        {
            var stream = Active;
            return stream == null ? UnityRandom.Range(min, max) : (float)(min + (max - min) * stream.NextDouble());
        }

        internal static float Unit() => Active is Random stream ? (float)stream.NextDouble() : UnityRandom.value;

        private static void Add(List<MethodBase> targets, Type type, params string[] names)
        {
            foreach (var name in names)
                targets.Add(AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.Name, name));
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var targets = new List<MethodBase>();
            Add(targets, typeof(Projectile), "Update");
            Add(targets, typeof(Drone), "Stun", "TakeDamage", "SelfDestruct", "EnforceNonPenetrationConstraint", "Update");
            Add(targets, typeof(DroneManager), "PlaceLootableDroneInRoom");
            Add(targets, typeof(ProximityMineItem), "Detonate");
            Add(targets, typeof(StunItem), "Detonate");
            Add(targets, typeof(TrapItem), "Detonate");
            Add(targets, typeof(DungeonDefense), "Stun");
            Add(targets, typeof(DungeonPowerInlet), "PowerUp", "Stun");
            Add(targets, typeof(DungeonTerminal), "Stun");
            Add(targets, typeof(FuelAccess), "Stun");
            Add(targets, typeof(DungeonManager), "RevealUsefulRoom");
            Add(targets, typeof(Room), "Update", "PickSafeLocationForBounds", "DamageItemsInArea", "StunInRoom",
                "NaturalRadiateEvent", "DestroyByImpact", "RandomlyBreakRoomDoor", "DoorClosed",
                "DepressurizeRoom", "PressurizeRoom");
            Add(targets, typeof(StateCombatAttack), "MoveToAndAttackTarget");
            Add(targets, typeof(StateDbfCombatAvoid), "EnterState", "ChooseHowToFlee");
            Add(targets, typeof(StatePatrolBotScan), "EnterState", "Update");
            Add(targets, typeof(StateStunned), "Update");
            Add(targets, typeof(BruteEnemy), "Stun");
            Add(targets, typeof(PatrolBotEnemy), "Stun", "OnDamageTaken");
            Add(targets, typeof(SwarmEnemy), "Stun");
            Add(targets, typeof(SwamSpawnVent), "Update");
            Add(targets, typeof(EnemyManager), "CreateSwarm");
            Add(targets, typeof(CollectorPermUpgrade), "CanCollect");
            Add(targets, typeof(OverloadPermUpgrade), "ExecuteCommand");
            Add(targets, typeof(TransporterShipUpgrade), "Reset", "InitalizeReceiver", "OnUpdate", "ReceiverWentOffline");
            foreach (var method in AccessTools.GetDeclaredMethods(typeof(Drone)))
                if (method.Name == "Drop") targets.Add(method);
            targets.Add(AccessTools.DeclaredMethod(typeof(Room), "PickSafeLocationForDrone",
                new[] { typeof(Drone), typeof(UnityEngine.Vector3).MakeByRefType(), typeof(UnityEngine.Vector3).MakeByRefType() }));
            targets.Add(AccessTools.DeclaredMethod(typeof(Room), "ExplosionInRoom",
                new[] { typeof(float), typeof(DamageType), typeof(UnityEngine.Vector3) }));
            targets.Add(AccessTools.DeclaredMethod(typeof(EnemyManager), "getRandomPointOnWall", new[] { typeof(Room) }));
            targets.Add(AccessTools.DeclaredMethod(typeof(DungeonManager), "PlaceLootInRoom",
                new[] { typeof(Room), typeof(bool), typeof(UnityEngine.Vector3), typeof(bool), typeof(Random) }));
            return targets;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var integer = AccessTools.Method(typeof(UnityRandom), "Range", new[] { typeof(int), typeof(int) });
            var real = AccessTools.Method(typeof(UnityRandom), "Range", new[] { typeof(float), typeof(float) });
            var value = AccessTools.PropertyGetter(typeof(UnityRandom), "value");
            bool damageOnly = original.DeclaringType == typeof(Drone) && original.Name == "Update";
            CodeInstruction previous = null;
            bool found = false;
            foreach (var instruction in instructions)
            {
                // Other rolls in Drone.Update only time local microphone and video effects.
                if (!damageOnly || previous != null && previous.LoadsConstant(3))
                {
                    string name = instruction.Calls(integer) ? nameof(Integer) :
                        instruction.Calls(real) ? nameof(Real) : instruction.Calls(value) ? nameof(Unit) : null;
                    if (name != null)
                    {
                        instruction.operand = AccessTools.Method(typeof(MissionRolls), name);
                        found = true;
                    }
                }
                previous = instruction;
                yield return instruction;
            }
            if (!found) throw new MissingMethodException("No gameplay random call in " + original);
        }
    }
}
