using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    [HarmonyPatch(typeof(ConsoleWindow3), "AttemptExecuteCommand")]
    internal static class SubmitPatch
    {
        private static bool Prefix(ConsoleWindow3 __instance, ref string ____commandText, string ____predictedCommandNameOnly,
            out bool __state)
        {
            __state = false;
            if (!GameThread.IsCurrent || __instance != Terminal.Window || string.IsNullOrEmpty(____commandText)) return true;
            if (Terminal.Submitting) return false;
            Terminal.Submitting = __state = true;
            string text = string.IsNullOrEmpty(____predictedCommandNameOnly) ? ____commandText : ____predictedCommandNameOnly;
            var line = new CommandLine(text, Terminal.FromApi);
            Terminal.Sending.Raise(line);
            string expanded = null;
            if (!line.IsCancelled && (line.Text == text || Aliases.Valid(line.Text)) && Aliases.Expand(line.Text, out expanded))
            {
                if (expanded != text)
                {
                    Terminal.ClearPredictions();
                    ____commandText = expanded;
                }
                return true;
            }
            string reason = line.IsCancelled ? line.Reason : "Invalid alias, missing argument, loop or line too long.";
            Terminal.Result = ActionResult.Reject(reason, line.IsCancelled ? ActionStatus.Cancelled : ActionStatus.Invalid);
            __instance.ResetConsoleText(true);
            Terminal.ClearPredictions();
            ConsoleWindow3.SendConsoleResponse(reason, ConsoleMessageType.Warning);
            return false;
        }

        private static void Finalizer(bool __state)
        {
            if (__state) Terminal.Submitting = false;
        }
    }

    // The native console has a direct lookup path and a general parser.
    // Hook those two boundaries once instead of counting every provider it tries.
    [HarmonyPatch]
    internal static class CommandPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var method in AccessTools.GetDeclaredMethods(typeof(ConsoleWindow3)))
                if (method.Name == "ProcessCommandText") yield return method;
        }

        private static bool Prefix(string commandText, bool partOfMultiCommand, ref bool commandQueued,
            ref bool __result, out CommandExecution __state)
        {
            __state = null;
            if (!GameThread.IsCurrent || Terminal.Window == null) return true;
            var item = new CommandExecution(commandText, partOfMultiCommand);
            __state = Terminal.CurrentCommand = item;
            Terminal.Executing.Raise(item);
            if (!item.IsCancelled) return true;
            ConsoleWindow3.SendConsoleResponse(item.Reason, ConsoleMessageType.Warning);
            commandQueued = false;
            __result = true;
            return false;
        }

        private static void Postfix(CommandExecution __state, bool __result, bool commandQueued)
        {
            if (__state == null) return;
            Terminal.CurrentCommand = null;
            __state.Handled = __result && !__state.IsCancelled;
            __state.Queued = commandQueued;
            Terminal.Report(__state);
        }

        private static void Finalizer(CommandExecution __state)
        {
            if (Terminal.CurrentCommand == __state) Terminal.CurrentCommand = null;
        }
    }

    [HarmonyPatch(typeof(ConsoleWindow3), "SendCommandToObject")]
    internal static class CommandResultPatch
    {
        private static void Postfix(ExecutedCommand __1, string __2, bool __result)
        {
            var item = Terminal.CurrentCommand;
            if (!__result || item == null) return;
            item.Name = __1.Command.CommandName;
            item.Confirmed = __1.RequestConfirmed;
            item.ConfirmationRequested = __1.RequestConfirmation;
            Terminal.pending = item.ConfirmationRequested ? __2 : null;
        }
    }
}
