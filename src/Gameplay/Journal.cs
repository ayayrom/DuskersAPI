using System;
using HarmonyLib;

namespace DuskersAPI
{
    public static partial class Stories
    {
        static partial void Refresh() { Journal.Dirty = true; }
    }

    // Use plain text entries. The native Log category expects resource paths
    // and would try to save baked files for user-provided message strings.
    [HarmonyPatch(typeof(ObjectivesUI), "Reset")]
    internal static class Journal
    {
        private static ObjectivesUI instance;
        internal static bool Dirty;
        private static void Postfix() { Dirty = true; }

        internal static void Update()
        {
            var ui = ObjectivesUI.Instance;
            if (ui == null || !Dirty && ui == instance || ui.categoryList == null || ui.objectiveList == null) return;
            Dirty = false;
            instance = ui;
            try
            {
                foreach (var story in Stories.All)
                {
                    var arc = story.Arc;
                    if (arc == null) continue;
                    string category = "DAPI_" + story.Id;
                    foreach (var key in story.History)
                    {
                        var step = arc.Find(key);
                        if (step == null) continue;
                        bool done = story.Finished(key);
                        string text = step.Text + "\n\n" + (done ? step.Goal : story.Count) + " / " + step.Goal;
                        if (story.AwaitingChoice && key == story.Key)
                            foreach (var choice in story.Choices) text += "\n> " + arc.Find(choice)?.Title;
                        Entry(ui, category, arc.Title, key, step.Title, text, done);
                    }
                    ui.SetCategoryDim(category, story.IsComplete);
                }
                foreach (var entry in LogBook.History)
                    Entry(ui, "DAPI_LOGS", "Recovered logs", entry.Id, entry.Title, entry.Text, !entry.Pending);
            }
            catch (Exception error) { Api.Report(Plugin.PluginId, "journal.refresh", error); }
        }

        private static void Entry(ObjectivesUI ui, string category, string title, string key, string name, string text, bool dim)
        {
            if (!ui.CategoryExists(category) && !ui.AddCategory(category, title, EntryTypeEnum.Objective)) return;
            string body = text + "\n";
            var item = ui.GetEntryObject(category, key);
            if (item == null)
            {
                if (!ui.AddEntryListing(category, key, name, body, false)) return;
            }
            else item.EntryUIItem.EntryKey = body;
            ui.SetEntryDim(category, key, dim);
        }
    }

    [HarmonyPatch(typeof(LogUI), "CloseWindow")]
    internal static class ReadLogPatch
    {
        private static void Postfix(LogUI __instance)
        {
            try { LogBook.Closed(__instance); }
            catch (Exception error) { Api.Report(Plugin.PluginId, "log.close", error); }
        }
    }

    [HarmonyPatch(typeof(LogManager), "GetLogHeader")]
    internal static class HeaderPatch
    {
        [ThreadStatic] internal static LogHeader Current;
        private static void Prefix(out LogHeader __state)
        {
            __state = Current;
            Current = GameThread.IsCurrent && LogBook.Describing.Count > 0 ? LogBook.Describe() : null;
        }
        private static void Finalizer(LogHeader __state) { Current = __state; }
    }

    [HarmonyPatch(typeof(LogManager), "GetRandomShipName")]
    internal static class ShipNamePatch
    {
        private static void Postfix(ref string __result) { __result = HeaderPatch.Current?.Name ?? __result; }
    }

    [HarmonyPatch(typeof(LogManager), "GetDirectiveAndCargoByShipType")]
    internal static class ManifestPatch
    {
        private static void Postfix(ref string __0, ref string __1, bool __result)
        {
            if (__result) Apply(ref __0, ref __1);
        }

        internal static void Apply(ref string directive, ref string cargo)
        {
            directive = HeaderPatch.Current?.Directive ?? directive;
            cargo = HeaderPatch.Current?.Cargo ?? cargo;
        }
    }

    [HarmonyPatch(typeof(LogManager), "GetRandomDirectiveAndCargo")]
    internal static class RandomManifestPatch
    {
        private static void Postfix(ref string __0, ref string __1) => ManifestPatch.Apply(ref __0, ref __1);
    }
}
