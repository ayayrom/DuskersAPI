using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;

namespace DuskersAPI
{
    internal abstract class ModPage : MenuScreenClass
    {
        private int index;
        private int offset;

        protected ModPage(object data = null) : base(data) { }

        protected abstract void Build();

        public sealed override void LoadMenu()
        {
            index = 0;
            IgnoreCancel = false;
            try { Build(); }
            catch (Exception error)
            {
                Row("Cannot load page. See BepInEx log.");
                Api.Report(Plugin.PluginId, ActiveText, error);
            }
            base.LoadMenu();
        }

        protected void Refresh()
        {
            MenuPanelUI.Instance.Clear();
            MenuPanelUI.Instance.Reset();
            LoadMenu();
        }

        protected static void Message(string title, string text) =>
            DialogUI.Instance.ShowDialog(title, text, DialogUI.Options.ScrollableText);

        protected void Row(string title, KeyCode key = KeyCode.None, Action action = null, string detail = null)
        {
            title = title.Replace('\n', ' ').Replace('\r', ' ');
            if (title.Length > 56)
            {
                if (detail == null) detail = title;
                title = title.Substring(0, 53) + "...";
            }
            DuskersMenuItem.MenuItemSelection select = null;
            if (action != null)
                select = item =>
                {
                    try { action(); }
                    catch (Exception error) { Message("Mods", error.Message); }
                };
            var row = new DuskersMenuItem(title, key, select, index++, action == null) { Description = detail ?? "" };
            GameMenus.FitLabel(MenuPanelUI.Instance.AddMenuItem(row));
        }

        protected void Page<T>(IList<T> list, Func<T, string> title, Action<T> select, int size = 6)
        {
            if (offset >= list.Count) offset = 0;
            if (list.Count == 0) Row("No matches");
            for (int i = 0; i < size && offset + i < list.Count; i++)
            {
                T entry = list[offset + i];
                Row("[" + (i + 1) + "] " + title(entry), (KeyCode)((int)KeyCode.Alpha1 + i), () => select(entry));
            }
            if (offset > 0) Row("[P]revious", KeyCode.P, () => { offset -= size; Refresh(); });
            if (offset + size < list.Count) Row("[N]ext", KeyCode.N, () => { offset += size; Refresh(); });
        }

        protected void FirstPage() { offset = 0; Refresh(); }
    }

    internal sealed class ModsMenu : ModPage
    {
        private string search;

        protected override void Build()
        {
            var all = ModDiagnostics.Plugins();
            ActiveText = "Mods (" + all.Length + ")";
            Row("Modded profile | Steam scores and achievements disabled");
            if (ModdedRun.BackupDirectory != null)
                Row("Backup: " + Path.GetFileName(ModdedRun.BackupDirectory));
            if (ModdedRun.PendingRestore != null) Row("Restore on restart: " + ModdedRun.PendingRestore);
            Row("[F]ind " + search, KeyCode.F, Find);
            if (!string.IsNullOrEmpty(search))
                Row("[C]lear filter", KeyCode.C, () => { search = ""; FirstPage(); });
            var matches = new List<ModInfo>();
            foreach (var mod in all)
                if (string.IsNullOrEmpty(search) || (mod.Name + " " + mod.Id + " " + mod.Author)
                    .IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0) matches.Add(mod);
            Page(matches, mod => mod.Name + " " + mod.Version + (mod.Issues.Length > 0 ? " (!)" : ""),
                mod => { MenuPanelUI.Instance.Clear(); new ModDetails(mod); }, 5);
            Row("[R]estore a backup", KeyCode.R, () => { MenuPanelUI.Instance.Clear(); new RestoreMenu(); });
            Row("[L]oad profiles" + (ModProfiles.Warning == null ? "" : " (!)"), KeyCode.L,
                () => { MenuPanelUI.Instance.Clear(); new ProfileMenu(); });
            int errors = ModDiagnostics.LoaderErrors.Length + Api.Errors.Length;
            Row("[D]iagnostics (" + errors + " errors)", KeyCode.D,
                () => Message("Compatibility and startup", ModDiagnostics.Report()));
        }

        private void Find()
        {
            new TextPrompt("Find a mod", "Name, plugin ID or author", search ?? "", text =>
                {
                    search = (text ?? "").Trim();
                    FirstPage();
                });
        }
    }

    internal sealed class ModDetails : ModPage
    {
        internal ModDetails(ModInfo info) : base(info) { }

        protected override void Build()
        {
            var info = (ModInfo)MenuData;
            ActiveText = info.Name + " " + info.Version;
            Row(info.Id + (info.UsesApi ? "" : " (independent)"));
            Row("By " + (string.IsNullOrEmpty(info.Author) ? "unknown author" : info.Author));
            Row("[I]nfo and dependencies", KeyCode.I, () =>
                Message(info.Name, info.Description + "\nLoad order " + info.LoadOrder + "\n" +
                    string.Join("\n", info.Dependencies) + "\n" + string.Join("\n", info.Issues)));
            Row(ModSettings.Changed(info.Id) ? "Changes saved. Restart may be required." : "Settings");
            var entries = ModSettings.Entries(info.Id);
            if (entries.Length == 0) Row("No settings registered");
            else Page(entries, entry => entry.Definition.Section + " / " + entry.Definition.Key,
                entry => Edit(info.Id, entry));
        }

        private void Edit(string id, ConfigEntryBase entry)
        {
            string description = entry.Description.Description + "\n" + entry.Description.AcceptableValues?.ToDescriptionString();
            new TextPrompt(entry.Definition.Key, description, entry.GetSerializedValue(), text =>
                {
                    var change = ModSettings.Set(id, entry, text);
                    if (change.Succeeded) Refresh();
                    else Message("Setting unchanged", change.Reason);
                });
        }
    }

    internal sealed class RestoreMenu : ModPage
    {
        protected override void Build()
        {
            ActiveText = "Restore profile";
            Row("Applies on restart. Current progress will be saved.");
            if (ModdedRun.PendingRestore != null)
                Row("[C]ancel " + ModdedRun.PendingRestore, KeyCode.C,
                    () => { ModdedRun.ScheduleRestore(null); Refresh(); });
            var backups = ModdedRun.Backups;
            if (backups.Length == 0) Row("No completed backups");
            else Page(backups, name => name, Confirm);
        }

        private void Confirm(string name)
        {
            DialogUI.Instance.ShowDialog("Restore on restart?",
                "Restore all saves, settings and mod data from " + name +
                "?\nYour current profile will become a backup. Installed plugins stay unchanged.",
                ModalWindowType.YesNo, (result, text) =>
                {
                    if (result != ModalWindowResult.Yes) return;
                    try { ModdedRun.ScheduleRestore(name); Refresh(); }
                    catch (Exception error) { Message("Restore unavailable", error.Message); }
                }, 1);
        }
    }
}
