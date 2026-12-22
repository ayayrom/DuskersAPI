using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    /// <summary>Only open during Training.Preparing. Index zero runs first.</summary>
    public sealed class TrainingPlan
    {
        private List<TutorialStep> steps;
        internal TrainingPlan(List<TutorialStep> steps) { this.steps = steps; }
        internal void Close() { steps = null; }
        private List<TutorialStep> Open => steps ?? throw new InvalidOperationException("Training has already begun.");
        public int Count => Open.Count;
        public TutorialStep this[int index] => Open[index];

        public void Insert(ModContext owner, int index, string text, Func<bool> completed, bool allowJumpAhead = false)
        {
            if (owner == null || string.IsNullOrEmpty(text) || completed == null)
                throw new ArgumentException("Supply an owner, instructions and completion test.");
            owner.Check();
            bool finished = false;
            Action<bool> test = _ => finished = completed();
            // A broken or unloaded lesson must not trap the player in training.
            Open.Insert(index, new TutorialStep(text, new Vector2(Screen.width * 0.5f, 20), Color.green,
                () => owner.IsDisposed || !owner.Invoke("training.test", test, false) || finished, allowJumpAhead));
        }

        public void RemoveAt(int index) => Open.RemoveAt(index);
    }

    public static class Training
    {
        public static GameEvent<TrainingPlan> Preparing { get; } = new GameEvent<TrainingPlan>("training.preparing");
        public static GameEvent<TutorialStep> Started { get; } = new GameEvent<TutorialStep>("training.started");
        public static GameEvent<TutorialStep> Ended { get; } = new GameEvent<TutorialStep>("training.ended");
        public static TutorialStep Current { get; internal set; }
        public static bool Active => GameThread.IsCurrent && GlobalSettings.IsTutorial && DungeonManager.Instance != null;

        public static ActionResult Launch() => GameActions.Run("training.launch", null, () =>
        {
            if (MainMenu.Instance == null || MenuPanelUI.Instance == null || World.IsLoaded ||
                DialogUI.Instance != null && DialogUI.Instance.IsShowing) return World.Blocked("Launch training at the main menu.");
            if (UniverseSaveFile.Instance == null) UniverseSaveFile.ReInitSetting();
            AccessTools.Method(typeof(MainMenu), "MenuPlayTutorial").Invoke(MainMenu.Instance, new object[] { null });
            return ActionResult.Success;
        });
    }

    [HarmonyPatch(typeof(TutorialManagerClass), MethodType.Constructor)]
    internal static class TrainingPlanPatch
    {
        private static void Postfix(List<TutorialStep> ____tutorialSteps)
        {
            var plan = new TrainingPlan(____tutorialSteps);
            try { Training.Preparing.Raise(plan); }
            finally { plan.Close(); }
        }
    }

    [HarmonyPatch(typeof(TutorialStep), "StartStep")]
    internal static class TrainingStartPatch
    {
        private static void Postfix(TutorialStep __instance)
        {
            Training.Current = __instance;
            Training.Started.Raise(__instance);
        }
    }

    [HarmonyPatch(typeof(TutorialManagerClass), "SwitchToNextStep", typeof(bool))]
    internal static class TrainingEndPatch
    {
        private static void Prefix(TutorialStep ____currentStep)
        {
            if (____currentStep == null) return;
            Training.Current = null;
            Training.Ended.Raise(____currentStep);
        }
    }
}
