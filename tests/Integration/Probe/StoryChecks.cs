using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private string arcId, logId;
    private int payoffs, logReads;
    private void PrepareStory()
    {
        Check(Api.Supports("stories"), "story hooks");
        arcId = mod.ContentIdFor("relay");
        logId = mod.ContentIdFor("beacon");
        Stories.Arcs.Register(mod, "relay", new StoryArc("Broken relay",
            new StoryObjective("scan", "Locate", "Collect scrap twice", 2, "return", "keep"),
            new StoryObjective("return", "Share", "Read the message"),
            new StoryObjective("keep", "Keep", "Keep the data")));
        Stories.Count(mod, Cargo.Changed, arcId, "scan", e => e.Resource == Supply.Scrap && e.Current > e.Previous);
        Stories.Count(mod, LogBook.Read, arcId, "return", e => e.Id == logId && !e.Corrupted);
        Stories.Changing.Subscribe(mod, e =>
        {
            if (e.Entering && e.Proposed.Key == "keep") e.Cancel("Need a relay");
        });
        Stories.Completed.Subscribe(mod, e =>
        {
            if (e.Id != arcId) return;
            Ok(Cargo.Add(Supply.Scrap, 3), "story reward");
            payoffs++;
        });
        LogBook.Read.Subscribe(mod, e => logReads++);
        LogBook.Describing.Subscribe(mod, e =>
        {
            e.Name = "Half Light";
            e.Directive = "recover";
            e.Cargo = "ice";
        });
    }

    private void CheckInvestigations()
    {
        Check(Api.Supports("investigations"), "investigation hooks");
        var progress = Stories.Investigations;
        Check(progress.Length == 5 && Stories.Investigation((StorylineId)999) == null, "native investigation count " + progress.Length);
        foreach (var story in StorylineManager.Instance.AllStorylines)
        {
            var item = Array.Find(progress, p => p.Id == story.Id);
            Check(item != null && item.Key == story.StringId && item.Steps.Count == story.StepsCount &&
                item.Notes.Count == story.NotesCount, "investigation layout " + story.Id);
        }
        var file = LogManager.LogDataFile;
        var predator = Stories.Investigation(StorylineId.SuperPredator);
        int changes = 0;
        using (Stories.InvestigationChanged.Subscribe(mod, change =>
        {
            if (change.After.Id == predator.Id && (change.Before.Steps[4] != change.After.Steps[4] ||
                change.Before.Notes[0] != change.After.Notes[0])) changes++;
        }))
        {
            file.SaveValue(predator.Key, "stepE", (int)ObjectiveManual.StepStateEnum.AddedNew);
            file.SaveValue(predator.Key, "stepE", (int)ObjectiveManual.StepStateEnum.AddedNew);
            file.SaveValue(predator.Key, "noteA", (int)ObjectiveManual.StepStateEnum.AddedExisting);
            var now = Stories.Investigation(predator.Id);
            Check(now.Steps[4] == ObjectiveManual.StepStateEnum.AddedNew &&
                now.Notes[0] == ObjectiveManual.StepStateEnum.AddedExisting &&
                predator.Steps[4] != now.Steps[4] && changes == 2, "read modified progress or duplicated an event " + changes);
            file.SaveValue(predator.Key, "stepE", (int)predator.Steps[4]);
            file.SaveValue(predator.Key, "noteA", (int)predator.Notes[0]);
            Check(changes == 4, "restored investigation progress");
        }
    }

    private void CheckStory()
    {
        if (scenario.EndsWith("reload"))
        {
            Check(Stories.Get(arcId)?.IsComplete == true && Stories.Get(arcId).Finished("return") &&
                !Stories.Start(arcId).Succeeded && !Stories.Advance(arcId).Succeeded && payoffs == 0, "saved completion");
            Check(LogBook.History.Length == 1 && LogBook.Get(logId).ReadCount == 2 &&
                LogBook.Queue.Length == 1 && LogBook.Queue[0].Title == "Second", "saved queue");
            Log("reloaded story, two reads and one pending message");
            return;
        }
        CheckInvestigations();
        Ok(Stories.Start(arcId), "story start");
        Ok(Cargo.Add(Supply.Scrap, 1), "first scrap");
        Check(Stories.Get(arcId).Count == 1 && !Stories.Choose(arcId, "keep").Succeeded, "early choice");
        Ok(Cargo.Add(Supply.Scrap, 1), "second scrap");
        Check(Stories.Get(arcId).Choices.Length == 2 && Stories.Choose(arcId, "keep").Status == ActionStatus.Cancelled,
            "prerequisite");
        Ok(Stories.Choose(arcId, "return"), "branch");
        Ok(LogBook.Enqueue(logId, new LogTemplate("Dispatch", MessageKind.Transmission, "{ship}: {directive} {cargo}"),
            seed: 113, fragments: 3), "transmission");
        Ok(LogBook.Enqueue(mod.ContentIdFor("second"), new LogTemplate("Second", MessageKind.ShipLog, "A", "B")), "queued");
        Check(LogBook.Queue[0].Corrupted && LogBook.Queue[0].Text.Contains("#"), "corruption");
        var reader = LogUI.Instance;
        Log("log reader " + (reader != null) + " visible " + reader?.IsShowing + " objectives " + (ObjectivesUI.Instance != null));
        if (reader.IsShowing)
        {
            Check(!LogBook.ShowNext().Succeeded, "overwrote native message");
            reader.CloseWindow();
            Check(logReads == 0, "counted vanilla message");
        }
        Ok(LogBook.ShowNext(), "display log");
        Check(reader.IsShowing && !LogBook.ShowNext().Succeeded, "reader in use");
        Ok(LogBook.Discover(logId, 3), "partial recovery");
        reader.CloseWindow();
        Check(LogBook.Queue.Length == 2 && logReads == 1 && payoffs == 0, "stale reader");
        Ok(LogBook.Discover(logId, 2), "complete recovery");
        Check(!LogBook.Discover(logId, 2).Succeeded && LogBook.Queue[0].Text == "Half Light: recover ice", "fields");
        int before = Cargo.Get(Supply.Scrap);
        Ok(LogBook.ShowNext(), "read all");
        reader.CloseWindow();
        Check(Stories.Get(arcId).IsComplete && logReads == 2 && payoffs == 1 && Cargo.Get(Supply.Scrap) == before + 3 &&
            LogBook.Queue.Length == 1 && LogBook.History[0].ReadCount == 2, "credit on completion");
        Log("game event, branch veto, recovered transmission and paid once");
    }

    private void CheckJournal()
    {
        var ui = ObjectivesUI.Instance;
        Check(ui != null && ui.GetEntryObject("DAPI_" + arcId, "return")?.EntryUIItem.EntryKey.Contains("1 / 1") == true &&
            ui.GetEntryObject("DAPI_LOGS", logId)?.EntryUIItem.EntryKey.Contains("recover ice") == true,
            "objective and message in native journal");
    }
}
