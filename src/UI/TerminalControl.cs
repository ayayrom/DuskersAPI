using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DuskersAPI
{
    public sealed class CommandLine : Cancellable
    {
        public string Original { get; }
        public string Text { get; set; }
        public bool FromApi { get; }
        internal CommandLine(string text, bool fromApi) { Original = Text = text; FromApi = fromApi; }
    }

    public sealed class CommandExecution : Cancellable
    {
        public string Text { get; }
        public string Name { get; internal set; }
        public bool IsPartOfSequence { get; }
        public bool Handled { get; internal set; }
        public bool Queued { get; internal set; }
        public bool ConfirmationRequested { get; internal set; }
        public bool Confirmed { get; internal set; }
        internal CommandExecution(string text, bool sequence)
        {
            Text = text;
            Name = (text ?? "").Trim().Split(' ', '\t')[0];
            IsPartOfSequence = sequence;
        }
    }

    public static partial class Terminal
    {
        private static readonly Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        internal static CommandExecution CurrentCommand;
        internal static bool Submitting, FromApi;
        internal static ActionResult Result;
        internal static string pending;
        internal static ConsoleWindow3 Window => World.IsLoaded && !DungeonManager.Instance.IsExiting ? ConsoleWindow3.Instance : null;
        internal static FieldInfo Field(string name) => AccessTools.Field(typeof(ConsoleWindow3), name);
        internal static T Read<T>(string name) => Window == null ? default(T) : (T)Field(name).GetValue(Window);
        internal static void ClearPredictions() => AccessTools.Method(typeof(ConsoleWindow3), "ClearTextPredictionState").Invoke(Window, null);

        public static bool Available => Window != null && !Window.IsDisabled && Window.IsVisible && !GlobalSettings.GameIsOver;
        public static string InputText => Read<string>("_commandText") ?? "";
        public static string PendingConfirmation => Read<bool>("isInConfirmState") ? pending : null;
        public static string[] History => Read<List<string>>("_commandHistory")?.ToArray() ?? new string[0];
        public static int Uses(string name) => Window != null && name != null && counts.TryGetValue(name, out var value) ? value : 0;
        public static GameEvent<CommandLine> Sending { get; } = new GameEvent<CommandLine>("console.sending");
        public static GameEvent<CommandExecution> Executing { get; } = new GameEvent<CommandExecution>("console.executing");
        public static GameEvent<CommandExecution> Executed { get; } = new GameEvent<CommandExecution>("console.executed");

        /// <summary>Success means the native parser received the line. Queued actions can finish later.</summary>
        public static ActionResult Execute(string line) => GameActions.Run("console.execute", line, () =>
        {
            if (!Aliases.Valid(line)) return ActionResult.Reject("Use a single command line up to 100 characters.");
            if (!Api.Supports("console") || !Available || DialoguesBusy() || Submitting || InputText.Length != 0)
                return World.Blocked("The terminal is busy or has unfinished input.");
            Result = ActionResult.Success;
            FromApi = true;
            try
            {
                ClearPredictions();
                Window.InjectCommandText(line.Trim());
                return Result;
            }
            finally { FromApi = false; }
        });

        private static bool DialoguesBusy() => Dialogs.Visible || (AliasUI.Instance != null && AliasUI.Instance.IsShowing) ||
            GlobalSettings.ShowingGameOverlayWindow;

        public static ActionResult Sequence(params string[] commands)
        {
            if (commands == null || commands.Length == 0 || Array.Exists(commands, part => !Aliases.Valid(part)))
                return ActionResult.Reject("Supply one or more commands.");
            return Execute(string.Join(";", commands));
        }

        public static ActionResult Confirm() => PendingConfirmation == null ? ActionResult.Reject("No pending confirmation.") :
            Execute(PendingConfirmation);

        public static ActionResult CancelConfirmation() => GameActions.Run("console.cancel", null, () =>
        {
            if (Window == null || !Read<bool>("isInConfirmState")) return ActionResult.Reject("No pending confirmation.");
            Field("isInConfirmState").SetValue(Window, false);
            Field("confirmCommandText").SetValue(Window, "");
            adapter?.CancelConfirmation();
            pending = null;
            return ActionResult.Success;
        });

        internal static void Report(CommandExecution item)
        {
            if (item.IsCancelled) Result = ActionResult.Reject(item.Reason, ActionStatus.Cancelled);
            else if (item.Handled && !item.ConfirmationRequested && !string.IsNullOrEmpty(item.Name))
            {
                counts.TryGetValue(item.Name, out int old);
                if (old < int.MaxValue) counts[item.Name] = old + 1;
            }
            Executed.Raise(item);
        }

        internal static void ClearSession()
        {
            counts.Clear();
            pending = null;
            CurrentCommand = null;
        }

        public static Rect Bounds => Window == null ? new Rect() : Window.GetConsoleRect();
        public static bool Enlarged => Window != null && !Read<bool>("_isSmall");
        public static int FontSize => Read<Text>("_consoleText")?.fontSize ?? 0;
        public static Vector2 ScrollPosition => new Vector2(Read<Scrollbar>("_horizontalScrollbar")?.value ?? 0,
            Read<Scrollbar>("_verticalScrollbar")?.value ?? 0);

        public static ActionResult Layout(bool enlarged, int fontSize, Vector2? position = null) =>
            GameActions.Run("console.layout", null, () =>
            {
                var window = Window;
                if (window == null) return World.Blocked("No mission console.");
                if (fontSize < 8 || fontSize > 48 || position.HasValue && !Finite(position.Value))
                    return ActionResult.Reject("Choose a size from 8 to 48 and a finite position.");
                if (enlarged) window.SetWindowPositionLarge();
                else window.SetWindowPositionSmall();
                window.SetFontSize(fontSize);
                if (position.HasValue)
                {
                    var transform = Read<RectTransform>("_mainRectTransform");
                    var point = position.Value;
                    transform.position = new Vector3(Mathf.Clamp(point.x, 0, Mathf.Max(0, Screen.width - transform.rect.width)),
                        Mathf.Clamp(point.y, 0, Mathf.Max(0, Screen.height - transform.rect.height)), transform.position.z);
                }
                return ActionResult.Success;
            });

        private static bool Finite(Vector2 point) => Mathf.Abs(point.x) <= float.MaxValue && Mathf.Abs(point.y) <= float.MaxValue;
        public static ActionResult Scroll(Vector2 normalized) => GameActions.Run("console.scroll", null, () =>
        {
            if (Window == null) return World.Blocked("No mission console.");
            if (!Finite(normalized) || normalized.x < 0 || normalized.y < 0 || normalized.x > 1 || normalized.y > 1)
                return ActionResult.Reject("Use scrollbar values between zero and one.");
            var x = Read<Scrollbar>("_horizontalScrollbar");
            var y = Read<Scrollbar>("_verticalScrollbar");
            if (x == null && y == null) return World.Blocked("No scrollbars.");
            Field("_shouldScrollToEnd").SetValue(Window, false);
            if (x != null) x.value = normalized.x;
            if (y != null) y.value = normalized.y;
            return ActionResult.Success;
        });
    }

    public static partial class Aliases
    {
        public static CommandDefinition[] Player => Terminal.Window == null ? new CommandDefinition[0] :
            CommandHelper.GetAliasCommands().ToArray();
        public static ActionResult OpenEditor() => Terminal.Execute("alias");
    }
}
