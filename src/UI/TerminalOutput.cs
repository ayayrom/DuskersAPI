using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    /// <summary>One native message before display, including messages emitted by command handlers.
    /// A banner and its automatic console echo are a single output.</summary>
    public sealed class TerminalOutput : Cancellable
    {
        public string Text { get; }
        public ConsoleMessageType Severity { get; }
        public bool IsBanner { get; }
        public bool DuringCommand { get; }
        public SystemMessageImageType Icon { get; }

        internal TerminalOutput(string text, ConsoleMessageType severity, bool banner, SystemMessageImageType icon)
        {
            Text = text;
            Severity = severity;
            IsBanner = banner;
            Icon = icon;
            DuringCommand = OutputScope.Depth > 0;
        }
    }

    public static partial class Terminal
    {
        public static GameEvent<TerminalOutput> Output { get; } = new GameEvent<TerminalOutput>("terminal.output");

        [ThreadStatic] private static bool delivering;

        internal static bool Display(string text, ConsoleMessageType severity, bool banner, SystemMessageImageType icon)
        {
            if (!GameThread.IsCurrent || Output.Count == 0 || delivering) return true;
            var message = new TerminalOutput(text, severity, banner, icon);
            delivering = true;
            try { Output.Raise(message); }
            finally { delivering = false; }
            return !message.IsCancelled;
        }
    }

    [HarmonyPatch]
    internal static class OutputScope
    {
        [ThreadStatic] internal static int Depth;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var method in AccessTools.GetDeclaredMethods(typeof(ConsoleWindow3)))
                if (method.Name == "AttemptExecuteCommand" || method.Name == "ProcessCommandText")
                    yield return method;
        }

        [HarmonyPriority(Priority.First)]
        private static void Prefix(out bool __state) { __state = true; Depth++; }
        private static void Finalizer(bool __state) { if (__state) Depth--; }
    }

    [HarmonyPatch(typeof(SystemMessageManager), "ShowSystemMessageInternal")]
    internal static class BannerPatch
    {
        [ThreadStatic] internal static int Depth;

        private static bool Prefix(string __0, ConsoleMessageType __1, SystemMessageImageType __2, out bool __state)
        {
            __state = Terminal.Display(__0, __1, true, __2);
            if (__state) Depth++;
            return __state;
        }

        private static void Finalizer(bool __state) { if (__state) Depth--; }
    }

    [HarmonyPatch(typeof(ConsoleWindow3), "SendConsoleResponse")]
    internal static class ConsoleOutputPatch
    {
        private static bool Prefix(string __0, ConsoleMessageType __1) =>
            BannerPatch.Depth > 0 || Terminal.Display(__0, __1, false, SystemMessageImageType.None);
    }
}
