using System;
using HarmonyLib;

namespace DuskersAPI
{
    [HarmonyPatch(typeof(DialogUI), "ValidateInput")]
    internal sealed class TextPrompt
    {
        private readonly Action<string> accept;
        private readonly int originalLimit;
        private readonly DialogUI dialog;

        internal TextPrompt(string title, string description, string initial, Action<string> accept)
        {
            dialog = DialogUI.Instance;
            this.accept = accept;
            var input = dialog.inputBox.GetComponent<UnityEngine.UI.InputField>();
            originalLimit = input.characterLimit;
            input.characterLimit = Math.Max(512, initial.Length);
            try
            {
                dialog.ShowDialog(title, description, ModalWindowType.OKCancelInput, Done, 0, initial);
            }
            catch
            {
                input.characterLimit = originalLimit;
                throw;
            }
        }

        private void Done(ModalWindowResult result, string _)
        {
            // Duskers passes only the visible part of a horizontally scrolled field.
            var input = dialog.inputBox.inputField;
            string value = input.text;
            input.characterLimit = originalLimit;
            if (result == ModalWindowResult.OK) accept(value);
        }

        // The stock name editor rejects spaces, decimal points and signs.
        // Check the actual delegate target so native dialogs retain their validation.
        private static bool Prefix(ModalWindowResultDelegate ___resultDelegate, char __2, ref char __result)
        {
            if (!(___resultDelegate?.Target is TextPrompt)) return true;
            __result = char.IsControl(__2) ? '\0' : __2;
            return false;
        }
    }
}
