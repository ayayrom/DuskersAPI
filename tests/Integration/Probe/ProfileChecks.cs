using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private void CheckProfiles()
    {
        const string supplier = "test.duskers.supplier";
        const string dependent = "test.duskers.dependent";
        const string extra = "test.duskers.extra";
        var plugins = ModDiagnostics.Plugins();
        var ids = Array.ConvertAll(plugins, p => p.Id);
        bool full = scenario == "profile-create" || scenario == "profile-all" || scenario == "profile-corrupt";
        bool minimal = scenario == "profile-minimal";
        Log("profiles " + ModProfiles.Available + " active " + ModProfiles.Current + " next " + ModProfiles.Selected +
            " installed " + ModProfiles.Installed.Length + " loaded " + string.Join(", ", ids) +
            " warning " + ModProfiles.Warning + " compatibility " + ModdedRun.CompatibilityWarning);
        Check(ModProfiles.Available && ModProfiles.Installed.Length == 5, "preloader discovery");
        Check(Array.IndexOf(ids, Plugin.PluginId) >= 0 && ModdedRun.IsActive && Array.IndexOf(ids, Id) >= 0,
            "mandatory API and selected probe");
        Check((Array.IndexOf(ids, extra) >= 0) == full && (AppDomain.CurrentDomain.GetData(extra) != null) == full,
            "independent Awake filter");
        Check((Array.IndexOf(ids, dependent) >= 0) == !minimal && (Array.IndexOf(ids, supplier) >= 0) == !minimal &&
            (AppDomain.CurrentDomain.GetData(dependent) != null) == !minimal, "hard dependencies");
        Check(!System.IO.Directory.Exists(ModdedRun.ProfileDirectory + "-Backups") &&
            (ModdedRun.CompatibilityWarning != null) == !full, "plugin change warning");
        switch (scenario)
        {
            case "profile-create":
                Check(ModProfiles.Current == null && ModProfiles.Names.Length == 0, "first selection");
                Select(KeyCode.F3);
                Select(KeyCode.L);
                Select(KeyCode.S);
                Answer(ModalWindowResult.OK, "Daily Crew");
                Check(ModProfiles.Get("daily crew").Length == 5, "capture");
                Select(KeyCode.Alpha1);
                Check(MenuItem(KeyCode.Alpha2).Label.Contains(extra) && MenuItem(KeyCode.Alpha4).Label.Contains(supplier),
                    "profile list");
                Select(KeyCode.Alpha2);
                Select(KeyCode.Alpha4);
                Check(MenuItem(KeyCode.Alpha4).Label.Contains("Required") && ModProfiles.Get("Daily Crew").Length == 3 &&
                    ModProfiles.Resolve("Daily Crew").Length == 4, "dependency display");
                Select(KeyCode.U);
                Check(ModProfiles.Current == null && ModProfiles.Selected == "Daily Crew", "selection is for next boot");
                break;
            case "profile-dependencies":
                Check(ModProfiles.Current == "Daily Crew" && ModProfiles.Warning == null &&
                    ModdedRun.CompatibilityWarning.Contains(extra), "first switch");
                ModProfiles.Save("Clean", new[] { Id, "test.duskers.missing" });
                ModProfiles.Select("Clean");
                break;
            case "profile-minimal":
                Check(ModProfiles.Current == "Clean" && ModProfiles.Warning.Contains("test.duskers.missing") &&
                    ModdedRun.CompatibilityWarning.Contains(supplier), "strict selection and missing entry");
                Select(KeyCode.F3);
                Select(KeyCode.L);
                Select(KeyCode.A);
                Check(ModProfiles.Selected == null && ModProfiles.Current == "Clean", "restore all");
                Select(KeyCode.Alpha2);
                Select(KeyCode.D);
                Answer(ModalWindowResult.No);
                Check(ModProfiles.Names.Length == 2, "unconfirmed delete");
                Select(KeyCode.D);
                Answer(ModalWindowResult.Yes);
                Check(ModProfiles.Names.Length == 1 && MenuItem(KeyCode.Alpha1).Label.Contains("Clean"), "confirmed delete");
                break;
            case "profile-all":
                Check(ModProfiles.Current == null && ModProfiles.Warning == null && ids.Length == 5, "reenable all");
                ModProfiles.Select("Clean");
                break;
            case "profile-corrupt":
                Check(ModProfiles.Current == null && ModProfiles.Warning != null && ids.Length == 5,
                    "malformed list did not fall back");
                ModProfiles.Select(null);
                ModProfiles.Delete("Clean");
                break;
        }
        Log("load profiles and modded save protection passed");
    }
}
