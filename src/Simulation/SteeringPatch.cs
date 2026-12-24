using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    // Substitute the selection gate and six native button reads, leaving motion,
    // towing, collision response and braking in the game's own update loop.
    [HarmonyPatch(typeof(Drone), "Update")]
    internal static class SteeringPatch
    {
        private static bool CanSteer(Drone drone, SteeringInput input) =>
            (input & SteeringInput.Manual) != 0 && GlobalSettings.MissionStarted && !drone.IsUnderShipControl &&
            !drone.IsBeingSwapped && !drone.IsDead && !drone.IsDisabledButAlive && !drone.IsInSpace &&
            !drone.IsBeingTowed && !drone.isPumpingFuel;

        internal static bool Button(string name, SteeringInput input)
        {
            if (input == SteeringInput.Native) return Input.GetButton(name);
            switch (name)
            {
                case "Up": return (input & SteeringInput.Forward) != 0;
                case "Down": return (input & SteeringInput.Reverse) != 0;
                case "Left": return (input & SteeringInput.Left) != 0;
                case "Right": return (input & SteeringInput.Right) != 0;
                default: return false;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = new List<CodeInstruction>(instructions);
            var button = AccessTools.Method(typeof(Input), "GetButton", new[] { typeof(string) });
            var swap = AccessTools.PropertyGetter(typeof(Drone), "IsBeingSwapped");
            var control = AccessTools.PropertyGetter(typeof(Drone), "IsUnderShipControl");
            var camera = AccessTools.Field(typeof(GlobalSettings), "cameraMode");
            var armed = AccessTools.Field(typeof(Drone), "isInSelfDestructMode");
            var pulled = AccessTools.PropertyGetter(typeof(Drone), "isBeingPulledOut");
            int first = code.FindIndex(i => i.Calls(button));
            int swapped = first < 0 ? -1 : code.FindLastIndex(first, i => i.Calls(swap));
            int ship = swapped < 0 ? -1 : code.FindLastIndex(swapped, i => i.Calls(control));
            int gate = ship < 0 ? -1 : code.FindLastIndex(ship, i => i.LoadsField(camera));
            int eject = code.FindLastIndex(i => i.Calls(pulled));
            if (gate < 0 || code[swapped + 1].opcode != OpCodes.Brfalse || code[ship + 1].opcode != OpCodes.Brtrue ||
                code.FindAll(i => i.Calls(button)).Count != 6 || code.FindAll(i => i.LoadsField(armed)).Count != 1 ||
                eject <= first) throw new MissingMethodException("Unknown native steering loop.");

            var input = generator.DeclareLocal(typeof(SteeringInput));
            var vanilla = generator.DefineLabel();
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (i == gate)
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                    yield return CodeInstruction.Call(typeof(Simulation), nameof(Simulation.Read));
                    yield return new CodeInstruction(OpCodes.Stloc, input);
                    yield return new CodeInstruction(OpCodes.Ldloc, input);
                    yield return new CodeInstruction(OpCodes.Brfalse, vanilla);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldloc, input);
                    yield return CodeInstruction.Call(typeof(SteeringPatch), nameof(CanSteer));
                    yield return new CodeInstruction(OpCodes.Brtrue, code[swapped + 1].operand);
                    yield return new CodeInstruction(OpCodes.Br, code[ship + 1].operand);
                    op.labels.Add(vanilla);
                }
                if (op.Calls(button))
                {
                    yield return new CodeInstruction(OpCodes.Ldloc, input).MoveLabelsFrom(op);
                    yield return CodeInstruction.Call(typeof(SteeringPatch), nameof(Button));
                }
                else yield return op;
                if (op.LoadsField(armed) || i == eject)
                {
                    yield return SimulationHooks.Test(i == eject ? SimulationSystem.Environment : SimulationSystem.Combat);
                    yield return SimulationHooks.Runs();
                    yield return new CodeInstruction(OpCodes.And);
                }
            }
        }
    }

    [HarmonyPatch(typeof(Drone), "ProcessCollisionBasedOnAngle")]
    internal static class CollisionInputPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var button = AccessTools.Method(typeof(Input), "GetButton", new[] { typeof(string) });
            foreach (var op in instructions)
            {
                if (!op.Calls(button)) { yield return op; continue; }
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                yield return CodeInstruction.Call(typeof(Simulation), nameof(Simulation.Read));
                yield return CodeInstruction.Call(typeof(SteeringPatch), nameof(SteeringPatch.Button));
            }
        }
    }

    [HarmonyPatch(typeof(DroneBrain), "Update")]
    internal static class BrainPatch
    {
        private static bool Prefix(DroneBrain __instance) => Simulation.Runs(SimulationSystem.Navigation) ||
            (Simulation.Read(__instance.ThisDrone) & SteeringInput.Predict) != 0;
    }
}
