using System;
using DuskersAPI;
using HarmonyLib;

public sealed partial class Probe
{
    private int trainingStarts, inserted, lessonsDone, hints;
    private bool exitLesson;
    private float lessonRequestedAt;
    private TrainingPlan closedPlan;
    private IDisposable page;

    private void SetupLessons()
    {
        Check(Api.Supports("training") && Api.Supports("guidance"), "training features");
        int notices = 0, decisions = 0;
        using (Dialogs.Opening.Subscribe(mod, e =>
        {
            if (e.Title == "Notice" && e.Suppress()) notices++;
            if (e.Title == "Decision" && !e.Suppress()) decisions++;
        }))
        {
            Check(Dialogs.Warn("Notice", "Dismiss me").Status == ActionStatus.Cancelled && !Dialogs.Visible &&
                notices == 1, "notice suppression");
            DialogAnswer answer = null;
            Ok(Dialogs.Ask(mod, "Decision", "Return?", e => answer = e), "ask");
            Check(Dialogs.Visible && decisions == 1 && answer == null, "protected prompt");
            AccessTools.Method(typeof(DialogUI), "CloseDialogWithResult").Invoke(DialogUI.Instance, new object[] { ModalWindowResult.No });
            Check(answer?.Button == ModalWindowResult.No && !Dialogs.Visible, "decline");
        }
        page = HelpTopics.Add(mod, "apiprobe", "Probe help");
        Training.Preparing.Subscribe(mod, plan =>
        {
            Check(plan.Count > 1, "training steps");
            closedPlan = plan;
            plan.Insert(mod, 0, "Probe lesson", () => exitLesson);
            inserted++;
        });
        Training.Started.Subscribe(mod, step =>
        {
            if (step.DisplayText == "Probe lesson") trainingStarts++;
        });
        Training.Ended.Subscribe(mod, step =>
        {
            if (step.DisplayText == "Probe lesson") lessonsDone++;
        });
        Hints.Started.Subscribe(mod, hint => hints++);
        Ok(Training.Launch(), "launch training");
    }

    private void CheckHints()
    {
        HintManager.CancelAllHints();
        GameSaveFile.Save("HNT_DISABLE", true);
        Check(!Hints.Show("Hidden").Succeeded, "disabled hints");
        GameSaveFile.Save("HNT_DISABLE", false);
        Hints.Started.Subscribe(mod, hint => { if (Hints.IsCustom(hint)) hints++; });
        using (Hints.On(mod, GameActions.After, a => a.Name == "probe.tip" ? "Check your drone" : null))
            Ok(GameActions.Run("probe.tip", null, () => ActionResult.Success), "hint trigger");
        Log("hint queued, current " + Hints.Current?.GetType().Name + " enabled " + Hints.Enabled);
    }

    private void VerifyHints()
    {
        Log("hints shown " + hints + " current " + Hints.Current?.GetType().Name);
        Check(hints == 1 && Hints.IsCustom(Hints.Current) && !Hints.Show("Overlap").Succeeded, "contextual hint");
        Hints.Dismiss();
        Log("contextual hint and disabled hint checks passed");
    }

    private void CheckLessons()
    {
        Log("training " + inserted + " started " + trainingStarts + " ended " + lessonsDone + " hints " + hints);
        Check(Training.Active && inserted == 1 && trainingStarts == 1 && Training.Current?.DisplayText == "Probe lesson" &&
            hints > 0 && !Hints.Show("Wait").Succeeded, "inserted lesson");
        try { closedPlan.RemoveAt(0); throw new Exception("mutated closed plan"); }
        catch (InvalidOperationException) { }
        var manual = HelpManual.Instance.helper;
        Check(manual.FindHelpText("apiprobe") == "Probe help", "native help lookup");
        page.Dispose();
        Check(manual.FindHelpText("apiprobe") != "Probe help", "help cleanup");
        exitLesson = true;
        lessonRequestedAt = UnityEngine.Time.realtimeSinceStartup;
    }

    private bool LessonFinished()
    {
        // Duskers delays the next step in simulation time. Batch mode can run
        // hundreds of frames before the native timer reaches zero.
        float elapsed = UnityEngine.Time.realtimeSinceStartup - lessonRequestedAt;
        if (lessonsDone == 0 && elapsed < 8) return false;
        Check(lessonsDone == 1, "lesson completions " + lessonsDone + " after " + elapsed +
            "s, current lesson " + Training.Current?.DisplayText);
        return true;
    }
}
