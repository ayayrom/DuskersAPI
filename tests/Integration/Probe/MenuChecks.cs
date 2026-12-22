using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private ConfigEntry<float> gain;

    private static DuskersMenuItem MenuItem(KeyCode key)
    {
        var rows = (List<MenuPanelUI.UITextWithValue>)typeof(MenuPanelUI).GetField("menuItems", Private)
            .GetValue(MenuPanelUI.Instance);
        foreach (var row in rows)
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
            dialog.inputBox.label.text = text;
        }
        typeof(DialogUI).GetField("resultType", Private).SetValue(dialog, result);
        typeof(DialogUI).GetMethod("CloseDialogWithResult", Private).Invoke(dialog, new object[] { result });
    }

    private void CheckMenu()
    {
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
        Select(KeyCode.B);
        Select(KeyCode.C);
        Check(MenuItem(KeyCode.Alpha2) != null, "clear search");
        Select(KeyCode.B);
        Check(MenuItem(KeyCode.F3) != null, "return to main menu");
        Log("F3, search, input and validation passed");
    }

    private static void QueueRestore()
    {
        Check(ModdedRun.BackupDirectory != null && ModdedRun.Backups.Length == 1, "missing plugin backup");
        Select(KeyCode.F3);
        Select(KeyCode.R);
        Select(KeyCode.Alpha1);
        Answer(ModalWindowResult.No);
        Check(ModdedRun.PendingRestore == null, "unconfirmed restore");
        Select(KeyCode.Alpha1);
        Answer(ModalWindowResult.Yes);
        Check(ModdedRun.PendingRestore == ModdedRun.Backups[0], "restore not queued");
    }
}
