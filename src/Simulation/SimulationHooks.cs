using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace DuskersAPI
{
    internal static class SimulationHooks
    {
        internal static readonly Type[] Patches = {
            typeof(Events), typeof(Ai), typeof(Contact), typeof(ShipUpgrade), typeof(DroneUpgrade),
            typeof(RoomUpdate), typeof(DoorUpdate), typeof(Defense), typeof(Devices), typeof(Sensor),
            typeof(Arming), typeof(Voyage), typeof(SteeringPatch), typeof(BrainPatch), typeof(CollisionInputPatch)
        };

        [HarmonyPatch]
        private static class Events
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(GameEventManager), "Update");
                yield return AccessTools.Method(typeof(VideoFailManager), "Update");
            }

            private static bool Prefix() => Simulation.Runs(SimulationSystem.Hazards);
        }

        [HarmonyPatch]
        private static class Ai
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(BaseEnemyBrain), "Update");
                yield return AccessTools.Method(typeof(SlimeBrain), "Update");
                yield return AccessTools.Method(typeof(EnemyManager), "CheckForRandomSlimeSpawn");
                yield return AccessTools.Method(typeof(EnemyManager), "CalcEnemyCurrentRoom");
                yield return AccessTools.Method(typeof(EnemyManager), "CalcEnemyCurrentCorridor");
                yield return AccessTools.Method(typeof(SwamSpawnVent), "Update");
            }

            private static bool Prefix() => Simulation.Runs(SimulationSystem.Enemies);
        }

        [HarmonyPatch(typeof(BaseShipUpgrade), "Update")]
        private static class ShipUpgrade
        {
            private static bool Prefix() => Simulation.Runs(SimulationSystem.Equipment);
        }

        [HarmonyPatch]
        private static class DroneUpgrade
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(BaseDroneUpgrade), "Update");
                yield return AccessTools.Method(typeof(GathererUpgrade), "Update");
            }

            private static bool Prefix(BaseDroneUpgrade __instance)
            {
                if (Simulation.Runs(SimulationSystem.Equipment)) return true;
                if (__instance.IsBlinking) __instance.StopBlinkForUI();
                return false;
            }
        }

        [HarmonyPatch]
        private static class Devices
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ProbeItem), "Update");
                yield return AccessTools.Method(typeof(AreaSensorVisual), "AttemptToDetectEnemies");
                yield return AccessTools.Method(typeof(StunItem), "Detonate");
                yield return AccessTools.Method(typeof(ProximityMineItem), "Detonate");
                yield return AccessTools.Method(typeof(TrapItem), "Detonate");
            }

            private static bool Prefix() => Simulation.Runs(SimulationSystem.Devices);
        }

        // The remaining Update methods mix decisions with animation. Only gate the
        // decision blocks. Refuse the whole controller on unrecognised native code.
        internal static CodeInstruction Test(SimulationSystem system) =>
            new CodeInstruction(OpCodes.Ldc_I4, (int)system);
        internal static CodeInstruction Runs() => CodeInstruction.Call(typeof(Simulation), nameof(Simulation.Runs));

        private static IEnumerable<CodeInstruction> Skip(List<CodeInstruction> code, ILGenerator generator,
            int start, int end, SimulationSystem system)
        {
            if (start < 0 || end <= start || end >= code.Count || code[start].opcode != OpCodes.Ldarg_0)
                throw new MissingMethodException("Unknown native simulation block for " + system);
            var done = generator.DefineLabel();
            code[end].labels.Add(done);
            code.InsertRange(start, new[] { Test(system).MoveLabelsFrom(code[start]), Runs(),
                new CodeInstruction(OpCodes.Brfalse, done) });
            return code;
        }

        [HarmonyPatch(typeof(Room), "Update")]
        private static class RoomUpdate
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            {
                var code = new List<CodeInstruction>(instructions);
                var radiation = AccessTools.PropertyGetter(typeof(Room), "IsFillingWithRadiation");
                var outline = AccessTools.Field(typeof(Room), "notVisitedOutline");
                var camera = AccessTools.Field(typeof(GlobalSettings), "cameraMode");
                int start = code.FindIndex(i => i.Calls(radiation)) - 1;
                int limit = code.FindIndex(i => i.LoadsField(outline));
                int end = limit < 0 ? -1 : code.FindLastIndex(limit, i => i.LoadsField(camera));
                return Skip(code, generator, start, end, SimulationSystem.Environment);
            }
        }

        [HarmonyPatch(typeof(SensorItem), "Update")]
        private static class Sensor
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            {
                var code = new List<CodeInstruction>(instructions);
                var flag = AccessTools.Field(typeof(SensorItem), "enemiesDetected");
                var disabled = AccessTools.PropertyGetter(typeof(DropableItem), "Deactivated");
                return Skip(code, generator, code.FindIndex(i => i.LoadsField(flag)) - 1,
                    code.FindIndex(i => i.Calls(disabled)) - 1, SimulationSystem.Devices);
            }
        }

        [HarmonyPatch(typeof(Door), "Update")]
        private static class DoorUpdate
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            {
                var code = new List<CodeInstruction>(instructions);
                var field = AccessTools.Field(typeof(Door), "isDisconnecting");
                int start = code.FindIndex(i => i.LoadsField(field)) - 1;
                if (start < 0 || code[start].opcode != OpCodes.Ldarg_0)
                    throw new MissingMethodException("Unknown door simulation.");
                var run = generator.DefineLabel();
                var test = Test(SimulationSystem.Doors).MoveLabelsFrom(code[start]);
                code[start].labels.Add(run);
                code.InsertRange(start, new[] { test, Runs(), new CodeInstruction(OpCodes.Brtrue, run),
                    new CodeInstruction(OpCodes.Ret) });
                return code;
            }
        }

        [HarmonyPatch(typeof(SlimeEnemy), "OnUpdate")]
        private static class Contact
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var code = new List<CodeInstruction>(instructions);
                var animate = AccessTools.Method(typeof(SlimeEnemy), "GrowShrinkSlime");
                var sleeping = AccessTools.PropertyGetter(typeof(SlimeEnemy), "IsHibernating");
                int first = code.FindIndex(i => i.Calls(animate));
                int index = first < 0 ? -1 : code.FindIndex(first, i => i.Calls(sleeping));
                if (index < 0) throw new MissingMethodException("Unknown slime contact loop.");
                code.InsertRange(index + 1, new[] { Test(SimulationSystem.Enemies), Runs(),
                    new CodeInstruction(OpCodes.Ldc_I4_0), new CodeInstruction(OpCodes.Ceq), new CodeInstruction(OpCodes.Or) });
                return code;
            }
        }

        private static IEnumerable<CodeInstruction> Gate(IEnumerable<CodeInstruction> instructions,
            SimulationSystem system, Predicate<CodeInstruction> condition)
        {
            bool found = false;
            foreach (var op in instructions)
            {
                yield return op;
                if (!condition(op)) continue;
                found = true;
                yield return Test(system);
                yield return Runs();
                yield return new CodeInstruction(OpCodes.And);
            }
            if (!found) throw new MissingMethodException("Unknown native update for " + system);
        }

        [HarmonyPatch(typeof(DungeonDefense), "Update")]
        private static class Defense
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var field = AccessTools.Field(typeof(DungeonDefense), "armed");
                return Gate(instructions, SimulationSystem.Combat, i => i.LoadsField(field));
            }
        }

        [HarmonyPatch(typeof(BoardingShip), "Update")]
        private static class Voyage
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var moving = AccessTools.PropertyGetter(typeof(BoardingShip), "IsRedockingShip");
                var scanning = AccessTools.PropertyGetter(typeof(BoardingShip), "isExecutingPandemicQuarantineObjective");
                return Gate(instructions, SimulationSystem.Boarding, i => i.Calls(moving) || i.Calls(scanning));
            }
        }

        [HarmonyPatch]
        private static class Arming
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(StunItem), "Update");
                yield return AccessTools.Method(typeof(ProximityMineItem), "Update");
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var mine = AccessTools.PropertyGetter(typeof(ProximityMineItem), "IsTripped");
                var stun = AccessTools.PropertyGetter(typeof(StunItem), "IsTripped");
                return Gate(instructions, SimulationSystem.Devices, i => i.Calls(mine) || i.Calls(stun));
            }
        }
    }
}
