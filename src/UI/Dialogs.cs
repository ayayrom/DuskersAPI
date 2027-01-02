using System;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed class DialogRequest
    {
        public string Title { get; }
        public string Text { get; }
        public ModalWindowType Kind { get; }
        public bool CanSuppress { get; }
        public bool Suppressed { get; private set; }
        internal DialogRequest(string title, string text, ModalWindowType kind, bool notice)
        {
            Title = title;
            Text = text;
            Kind = kind;
            CanSuppress = notice;
        }
        public bool Suppress() => Suppressed = CanSuppress;
    }

    public sealed class DialogAnswer
    {
        public ModalWindowResult Button { get; }
        public string Input { get; }
        internal DialogAnswer(ModalWindowResult button, string input) { Button = button; Input = input; }
    }

    public static partial class Dialogs
    {
        public static GameEvent<DialogRequest> Opening { get; } = new GameEvent<DialogRequest>("dialog.opening");
        public static GameEvent<ModalWindowResult> Answered { get; } = new GameEvent<ModalWindowResult>("dialog.answered");
        public static bool Visible => GameThread.IsCurrent && DialogUI.Instance != null && DialogUI.Instance.IsShowing;

        public static ActionResult Warn(string title, string message) => GameActions.Run("dialog.warn", title, () =>
        {
            if (!Ready(title, message)) return World.Blocked("Supply a title and message while the dialog is free.");
            DialogUI.Instance.ShowDialog(title, message);
            return Visible ? ActionResult.Success : ActionResult.Reject("Notice suppressed.", ActionStatus.Cancelled);
        });

        public static ActionResult Ask(ModContext owner, string title, string message, Action<DialogAnswer> callback,
            ModalWindowType kind = ModalWindowType.YesNo, string initial = "") => GameActions.Run("dialog.ask", title, () =>
        {
            if (!Ready(title, message)) return World.Blocked("Supply a title and message while the dialog is free.");
            if (owner == null || owner.IsDisposed || callback == null || kind < ModalWindowType.OK || kind > ModalWindowType.YesNoCancel)
                return ActionResult.Reject("Supply a live owner, callback and standard dialog type.");
            var dialog = DialogUI.Instance;
            dialog.ShowDialog(title, message, kind, (result, _) =>
            {
                if (owner.IsDisposed) return;
                // The native callback supplies the display label, which can be scrolled.
                string input = kind == ModalWindowType.OKCancelInput ? dialog.inputBox.inputField.text : null;
                owner.Invoke("dialog.result", callback, new DialogAnswer(result, input));
            }, 0, initial ?? "");
            return ActionResult.Success;
        });

        private static bool Ready(string title, string message) =>
            DialogUI.Instance != null && !Visible && !string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(message);
    }

    [HarmonyPatch(typeof(DialogUI), "ShowDialog", typeof(string), typeof(string), typeof(ModalWindowType),
        typeof(ModalWindowResultDelegate), typeof(int), typeof(string), typeof(DialogUI.Options))]
    internal static class NoticePatch
    {
        private static bool Prefix(string __0, string __1, ModalWindowType __2, ModalWindowResultDelegate __3,
            ref bool ___focusOnInput, ref bool ___initialFocusOnInput)
        {
            if (!GameThread.IsCurrent) return true;
            if (Dialogs.Opening.Count != 0)
            {
                var request = new DialogRequest(__0, __1, __2, __2 == ModalWindowType.OK && __3 == null);
                Dialogs.Opening.Raise(request);
                if (request.Suppressed) return false;
            }
            InputPrompt.Replacing(__3);
            // Duskers reuses DialogUI and leaves text focus set, skipping button shortcuts like O.
            if (__2 != ModalWindowType.OKCancelInput)
            {
                ___focusOnInput = false;
                ___initialFocusOnInput = false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(DialogUI), "CloseDialogWithResult")]
    internal static class AnswerPatch
    {
        private static void Postfix(ModalWindowResult __0) => Dialogs.Answered.Raise(__0);
    }
}
