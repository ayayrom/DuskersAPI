using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Configuration;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private ConfigEntry<float> gain;

    private static List<MenuPanelUI.UITextWithValue> MenuRows() =>
        (List<MenuPanelUI.UITextWithValue>)typeof(MenuPanelUI).GetField("menuItems", Private)
            .GetValue(MenuPanelUI.Instance);

    private static DuskersMenuItem MenuItem(KeyCode key)
    {
        foreach (var row in MenuRows())
        {
            var item = row?.Text?.underlyingMenuItem;
            if (item != null && item.ShortcutKey == key) return item;
        }
        return null;
    }

    private static void Select(KeyCode key)
    {
        var item = MenuItem(key);
        Check(item != null && !item.Disabled && item.SelectAction != null, "Missing menu item " + key);
        item.SelectAction(item);
    }

    private static void Answer(ModalWindowResult result, string text = null)
    {
        var dialog = DialogUI.Instance;
        if (text != null)
        {
            var method = typeof(DialogUI).GetMethod("ValidateInput", Private);
            Check((char)method.Invoke(dialog, new object[] { "", 0, '.' }) == '.', "decimal point");
            dialog.inputBox.inputField.text = text;
        }
        typeof(DialogUI).GetField("resultType", Private).SetValue(dialog, result);
        typeof(DialogUI).GetMethod("CloseDialogWithResult", Private).Invoke(dialog, new object[] { result });
    }

    private static void SubmitScrolledInput(string text)
    {
        var field = DialogUI.Instance.inputBox.inputField;
        Canvas.ForceUpdateCanvases();
        typeof(UnityEngine.UI.InputField).GetMethod("ActivateInputFieldInternal", Private).Invoke(field, null);
        field.text = text;
        field.MoveTextEnd(false);
        field.ForceLabelUpdate();
        Answer(ModalWindowResult.OK);
    }

    private void CheckMenu()
    {
        var note = Config.Bind("Text", "Note", "", "Long text setting");
        Select(KeyCode.F3);
        Check(MenuItem(KeyCode.Alpha2) != null, "plugin list");
        Select(KeyCode.F);
        Answer(ModalWindowResult.OK, Id);
        Check(MenuItem(KeyCode.Alpha1).Label.Contains("probe") && MenuItem(KeyCode.Alpha2) == null, "search");
        Select(KeyCode.Alpha1);
        Select(KeyCode.Alpha1);
        Answer(ModalWindowResult.OK, "0.5");
        Check(gain.Value == 0.5f && ModSettings.Changed(Id), "edit settings");
        Check(!ModSettings.Set(Id, gain, "2.0").Succeeded && gain.Value == 0.5f, "range validation");
        Select(KeyCode.Alpha2);
        string longValue = "start," + new string('x', 200) + ",end";
        SubmitScrolledInput(longValue);
        Check(note.Value == longValue, "Long setting was truncated");
        DialogAnswer answer = null;
        Ok(Dialogs.Ask(mod, "Input", "Review the text", a => answer = a, ModalWindowType.OKCancelInput, longValue),
            "open text dialog");
        SubmitScrolledInput(longValue);
        Check(answer?.Input == longValue, "Long dialog answer was truncated");
        Check(!ModSettings.Set(Id, gain, "0,1").Succeeded && gain.Value == 0.5f,
            "Ambiguous decimal saved as " + gain.Value);
        Select(KeyCode.B);
        Select(KeyCode.C);
        Check(MenuItem(KeyCode.Alpha2) != null, "clear search");
        Select(KeyCode.B);
        Check(MenuItem(KeyCode.F3) != null, "return to main menu");
        Log("F3, search, input and validation passed");
    }

    private static void CheckLabelFits(string expected)
    {
        var label = MenuRows().Find(row => row.Text.label.text.Contains(expected))?.Text.label;
        Check(label != null, "Missing menu text " + expected);
        // Rows are still inactive here. Use the measured native label bounds in canvas units.
        var settings = label.GetGenerationSettings(new Vector2(373, 20));
        var generator = new TextGenerator();
        Check(generator.Populate(label.text, settings) && generator.characterCountVisible == label.text.Length,
            "Clipped menu text " + label.text);
    }

    private static void QueueRestore()
    {
        Check(ModdedRun.BackupDirectory != null, "missing plugin backup");
        Directory.CreateDirectory(Path.Combine(ModdedRun.ProfileDirectory + "-Backups", "20000101-000000-00000000"));
        Check(ModdedRun.Backups.Length == 1, "empty backup listed for restore");
        CheckLabelFits("Mods changed");
        Select(KeyCode.F3);
        CheckLabelFits(ModdedRun.Backups[0]);
        Select(KeyCode.R);
        Select(KeyCode.Alpha1);
        Answer(ModalWindowResult.No);
        Check(ModdedRun.PendingRestore == null, "unconfirmed restore");
        Select(KeyCode.Alpha1);
        Answer(ModalWindowResult.Yes);
        Check(ModdedRun.PendingRestore == ModdedRun.Backups[0], "restore not queued");
    }
}
