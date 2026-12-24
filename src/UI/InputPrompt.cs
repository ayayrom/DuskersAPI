using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DuskersAPI
{
    public static partial class Dialogs
    {
        /// <summary>Focus a single-line text field, including at the main menu. The filter runs on initial,
        /// typed, pasted and submitted text. Only an OK answer contains input. Passwords use a blank placeholder.</summary>
        public static ActionResult Prompt(ModContext owner, string title, string message, Action<DialogAnswer> callback,
            int characterLimit = 128, bool password = false, string initial = "", Func<char, bool> accepts = null) =>
            GameActions.Run("dialog.prompt", title, () =>
            {
                if (!Ready(title, message)) return World.Blocked("Supply a title and message while the dialog is free.");
                if (owner == null || owner.IsDisposed || callback == null || characterLimit < 1 || characterLimit > 4096)
                    return ActionResult.Reject("Supply a live owner, callback and limit of 1 to 4096 characters.");
                var prompt = new InputPrompt(owner, callback, characterLimit, accepts);
                return prompt.Open(title, message, initial ?? "", password);
            });
    }

    internal sealed class InputPrompt
    {
        private static readonly FieldInfo focus = AccessTools.Field(typeof(DialogUI), "initialFocusOnInput");
        private static readonly FieldInfo handler = AccessTools.Field(typeof(DialogUI), "resultDelegate");
        private static InputPrompt current;
        private readonly DialogUI dialog = DialogUI.Instance;
        private readonly ModContext owner;
        private readonly Action<DialogAnswer> callback;
        private readonly int limit;
        private readonly Func<char, bool> accepts;
        private readonly InputField field;
        private readonly int oldLimit;
        private readonly InputField.InputType oldType;
        private readonly InputField.ContentType oldContent;
        private readonly InputField.CharacterValidation oldValidation;
        private readonly InputField.OnValidateInput oldFilter;
        private GameObject temporary, previous;
        private IDisposable cleanup;

        internal InputPrompt(ModContext owner, Action<DialogAnswer> callback, int limit, Func<char, bool> accepts)
        {
            this.owner = owner;
            this.callback = callback;
            this.limit = limit;
            this.accepts = accepts;
            field = dialog.inputBox.GetComponent<InputField>();
            oldLimit = field.characterLimit;
            oldType = field.inputType;
            oldContent = field.contentType;
            oldValidation = field.characterValidation;
            oldFilter = field.onValidateInput;
        }

        internal ActionResult Open(string title, string message, string initial, bool password)
        {
            if (!Valid(initial)) return ActionResult.Reject("Initial input is too long or contains invalid characters.");
            cleanup = owner.OnDispose(Close);
            current = this;
            try
            {
                // The stock dialog copies its initial value into the visible label and placeholder.
                dialog.ShowDialog(title, message, ModalWindowType.OKCancelInput, Complete, 0, "", DialogUI.Options.None);
                if (!OwnsDialog) throw new InvalidOperationException("Input dialog did not open.");
                focus.SetValue(dialog, false);
                if (EventSystem.current == null)
                    temporary = new GameObject("DuskersAPI input", typeof(EventSystem), typeof(StandaloneInputModule));
                previous = EventSystem.current.currentSelectedGameObject;
                field.characterLimit = limit;
                field.contentType = InputField.ContentType.Custom;
                field.inputType = password ? InputField.InputType.Password : InputField.InputType.Standard;
                field.characterValidation = InputField.CharacterValidation.None;
                field.onValidateInput = Filter;
                field.text = initial;
                EventSystem.current.SetSelectedGameObject(field.gameObject);
                field.ActivateInputField();
                return ActionResult.Success;
            }
            catch
            {
                cleanup.Dispose();
                throw;
            }
        }

        private bool OwnsDialog => dialog != null && (handler.GetValue(dialog) as Delegate)?.Target == this;

        private char Filter(string text, int index, char c)
        {
            if (char.IsControl(c) || owner.IsDisposed) return '\0';
            try { return accepts == null || accepts(c) ? c : '\0'; }
            catch (Exception error) { owner.Report("dialog.filter", error); return '\0'; }
        }

        private bool Valid(string text)
        {
            if (text.Length > limit) return false;
            for (int i = 0; i < text.Length; i++)
                if (Filter(text, i, text[i]) == '\0') return false;
            return true;
        }

        private void Complete(ModalWindowResult result, string displayed)
        {
            if (current != this) return;
            var value = field.text;
            cleanup.Dispose();
            if (owner.IsDisposed) return;
            if (result == ModalWindowResult.OK && !Valid(value)) result = ModalWindowResult.Cancel;
            owner.Invoke("dialog.result", callback, new DialogAnswer(result, result == ModalWindowResult.OK ? value : null));
        }

        internal static void Replacing(ModalWindowResultDelegate next)
        {
            if (current != null && next?.Target != current) current.cleanup.Dispose();
        }

        internal static void Update()
        {
            if (current != null && (!current.OwnsDialog || !current.dialog.IsShowing)) current.cleanup.Dispose();
        }

        private void Close()
        {
            if (current != this) return;
            current = null;
            if (OwnsDialog)
            {
                handler.SetValue(dialog, null);
                focus.SetValue(dialog, false);
                if (dialog.IsShowing) dialog.CloseDialog();
            }
            if (field != null)
            {
                field.DeactivateInputField();
                field.text = "";
                field.characterLimit = oldLimit;
                field.contentType = oldContent;
                field.inputType = oldType;
                field.characterValidation = oldValidation;
                field.onValidateInput = oldFilter;
                if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == field.gameObject)
                    EventSystem.current.SetSelectedGameObject(previous);
            }
            if (temporary != null)
            {
                temporary.SetActive(false);
                UnityEngine.Object.Destroy(temporary);
            }
        }
    }
}
