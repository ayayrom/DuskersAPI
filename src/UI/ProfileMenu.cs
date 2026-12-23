using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuskersAPI
{
    internal sealed class ProfileMenu : ModPage
    {
        protected override void Build()
        {
            ActiveText = "Load profiles";
            Row("Now: " + (ModProfiles.Current ?? "all installed"));
            if (!ModProfiles.Available)
            {
                Row("Missing DuskersAPI.Profiles.dll in BepInEx/patchers");
                Row("Install it and restart to select a load profile.");
            }
            if (ModProfiles.Warning != null)
                Row("[W]arning: " + ModProfiles.Warning, KeyCode.W, () => Message("Load profile", ModProfiles.Warning));
            Row("[A]ll installed on restart", KeyCode.A, () => { ModProfiles.Select(null); Refresh(); });
            try { Row("On restart: " + (ModProfiles.Selected ?? "all installed")); }
            catch (Exception) { Row("Unreadable selection. Press A to clear it."); }
            if (!ModProfiles.Available) return;
            Row("[S]ave loaded plugins as...", KeyCode.S, Capture);
            var names = ModProfiles.Names;
            if (names.Length == 0) Row("No saved lists");
            else Page(names, name => name, name => { MenuPanelUI.Instance.Clear(); new EditProfileMenu(name); }, 5);
        }

        private void Capture()
        {
            new TextPrompt("New load profile", "Save the currently loaded plugins. Use a new name.", "", text =>
            {
                try
                {
                    var name = (text ?? "").Trim();
                    if (Array.Exists(ModProfiles.Names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                        throw new ArgumentException("This profile already exists. Open it to edit plugins.");
                    ModProfiles.Capture(name);
                    FirstPage();
                }
                catch (Exception error) { Message("Cannot save profile", error.Message); }
            });
        }
    }

    internal sealed class EditProfileMenu : ModPage
    {
        private string Name => (string)MenuData;
        internal EditProfileMenu(string name) : base(name) { }

        protected override void Build()
        {
            ActiveText = Name;
            Row("[D]elete list", KeyCode.D, Delete);
            string[] selected;
            try { selected = ModProfiles.Get(Name); }
            catch (Exception) { Row("Unreadable list. Clear selection before deleting."); return; }
            Row("[U]se on restart", KeyCode.U, () =>
            {
                ModProfiles.Select(Name);
                Message("Load profile", "Using " + Name + " on restart. Removed or changed plugins trigger a save backup.");
            });
            Row("Toggle to save. DuskersAPI always loads.");
            var installed = new HashSet<string>(ModProfiles.Installed, StringComparer.Ordinal);
            var enabled = new HashSet<string>(selected, StringComparer.Ordinal);
            var effective = new HashSet<string>(ModProfiles.Resolve(Name), StringComparer.Ordinal);
            var ids = new HashSet<string>(installed, StringComparer.Ordinal);
            ids.UnionWith(enabled);
            ids.Remove(Plugin.PluginId);
            if (ids.Count == 0) { Row("Only DuskersAPI"); return; }
            Page(LoadProfileStore.Sorted(ids), id => (enabled.Contains(id) ? "On " :
                effective.Contains(id) ? "Required " : "Off ") + (installed.Contains(id) ? "" : "(missing) ") + id,
                id =>
                {
                    if (!enabled.Remove(id)) enabled.Add(id);
                    ModProfiles.Save(Name, enabled);
                    Refresh();
                });
        }

        private void Delete()
        {
            string name = Name;
            DialogUI.Instance.ShowDialog("Delete load profile?", "Remove " + name +
                " from the list? Installed files and saves stay in place.", ModalWindowType.YesNo, (result, text) =>
                {
                    if (result != ModalWindowResult.Yes) return;
                    try
                    {
                        ModProfiles.Delete(name);
                        MenuPanelUI.Instance.PopMenu(this);
                    }
                    catch (Exception error) { Message("Cannot delete profile", error.Message); }
                }, 1);
        }
    }
}
