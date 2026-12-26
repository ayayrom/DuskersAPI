using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    /// <summary>Native investigation status in save order. Index zero is step A or note A.</summary>
    public sealed class InvestigationProgress
    {
        public StorylineId Id { get; }
        public string Key { get; }
        public ReadOnlyCollection<ObjectiveManual.StepStateEnum> Steps { get; }
        public ReadOnlyCollection<ObjectiveManual.StepStateEnum> Notes { get; }
        public bool IsComplete { get; }
        public bool AllNotesComplete { get; }

        internal InvestigationProgress(Storyline story)
        {
            // Some Storyline.ReadStatus overrides complete steps and unlock
            // achievements. Read the stored states without invoking those overrides.
            var reader = new StorylineStatusReader(story);
            reader.ReadStatus();
            Id = story.Id;
            Key = story.StringId;
            Steps = new List<ObjectiveManual.StepStateEnum>(reader.StepsStatus).AsReadOnly();
            Notes = new List<ObjectiveManual.StepStateEnum>(reader.NotesStatus).AsReadOnly();
            IsComplete = reader.IsInvestigationComplete;
            AllNotesComplete = reader.AllNotesComplete;
        }

        internal bool Matches(InvestigationProgress other)
        {
            if (Steps.Count != other.Steps.Count || Notes.Count != other.Notes.Count) return false;
            for (int i = 0; i < Steps.Count; i++) if (Steps[i] != other.Steps[i]) return false;
            for (int i = 0; i < Notes.Count; i++) if (Notes[i] != other.Notes[i]) return false;
            return true;
        }
    }

    public static partial class Stories
    {
        private static bool CanReadInvestigations => GameThread.IsCurrent && Api.IsReady && ModdedRun.IsActive &&
            LogManager.LogDataFile != null;

        /// <summary>Empty until the game has opened the current log data.</summary>
        public static InvestigationProgress[] Investigations
        {
            get
            {
                var all = new List<InvestigationProgress>();
                if (CanReadInvestigations)
                    foreach (var story in StorylineManager.Instance.AllStorylines)
                        all.Add(new InvestigationProgress(story));
                return all.ToArray();
            }
        }

        public static InvestigationProgress Investigation(StorylineId id)
        {
            if (CanReadInvestigations)
                foreach (var story in StorylineManager.Instance.AllStorylines)
                    if (story.Id == id) return new InvestigationProgress(story);
            return null;
        }

        /// <summary>Individual step or note writes in the active log. Loading a profile does not replay progress.</summary>
        public static GameEvent<Change<InvestigationProgress>> InvestigationChanged { get; } =
            new GameEvent<Change<InvestigationProgress>>("story.investigation");
    }

    [HarmonyPatch]
    internal static class InvestigationPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(SettingsFile), "SaveSetting", new[] { typeof(string), typeof(string), typeof(string) });
            yield return AccessTools.Method(typeof(SettingsFile), "RemoveSetting", new[] { typeof(string), typeof(string) });
        }

        private static void Prefix(SettingsFile __instance, string __0, string __1, out InvestigationProgress __state)
        {
            __state = null;
            if (Stories.InvestigationChanged.Count == 0 || !GameThread.IsCurrent ||
                !ReferenceEquals(__instance, LogManager.LogDataFile) || __1 == null || __1.Length != 5 ||
                !(__1.StartsWith("step", StringComparison.Ordinal) || __1.StartsWith("note", StringComparison.Ordinal))) return;
            try
            {
                foreach (var story in StorylineManager.Instance.AllStorylines)
                    if (story.StringId == __0) { __state = Stories.Investigation(story.Id); break; }
            }
            catch (Exception error) { Api.Report(Plugin.PluginId, "story.read", error); }
        }

        private static void Postfix(SettingsFile __instance, InvestigationProgress __state)
        {
            if (__state == null || !ReferenceEquals(__instance, LogManager.LogDataFile)) return;
            try
            {
                var after = Stories.Investigation(__state.Id);
                if (after != null && !__state.Matches(after))
                    Stories.InvestigationChanged.Raise(new Change<InvestigationProgress>(__state, after));
            }
            catch (Exception error) { Api.Report(Plugin.PluginId, "story.read", error); }
        }
    }
}
