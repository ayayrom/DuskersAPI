using System;
using System.Collections.Generic;
using DuskersAPI;

internal static class StoryTests
{
    static void Check(bool value, string reason)
    {
        if (!value) throw new Exception(reason);
    }

    internal static void Run(ModContext owner)
    {
        var split = new StoryObjective("a", "Signal", "Listen", 3, "b", "c");
        var end = new StoryObjective("c", "Rest", "");
        var arc = new StoryArc("Signal", split, new StoryObjective("b", "Continue", "", 1, "c"), end);
        foreach (var invalid in new[]
        {
            new[] { split, end },
            new[] { end, end },
            new[] { end, new StoryObjective("b", "Extra", "") },
            new[] { new StoryObjective("x", "Loop", "", 1, "x") }
        })
        {
            try { new StoryArc("Bad", invalid); throw new Exception("invalid story accepted"); }
            catch (ArgumentException) { }
        }
        string id = owner.ContentIdFor("signal");
        StoryProgress progress;
        using (Stories.Arcs.Register(owner, "signal", arc))
        {
            var start = StoryProgress.Begin(id, arc);
            Check(start.Count == 0 && start.Select("c") == null && start.Advance(0) == null, "early branch");
            progress = start.Advance(2).Advance(int.MaxValue);
            Check(progress.Count == 3 && progress.Finished("a") && progress.Advance(1) == null &&
                progress.Choices.Length == 2 && progress.Select("unknown") == null && start.Count == 0, "step threshold");
            progress = new StoryProgress(ContentState.Parse(progress.Select("b").State.Serialize()));
        }
        Check(progress.Current == null && progress.Advance(1) == null && progress.Key == "b", "missing provider");
        using (Stories.Arcs.Register(owner, "signal", arc))
        {
            var finish = progress.Advance(1).Select("c").Advance(1);
            Check(finish.History.Length == 3 && finish.IsComplete && finish.Advance(1) == null, "restore story");
        }
        var text = new LogTemplate("Message", MessageKind.Transmission, "{ship} {cargo} {bad}", "{ship} {cargo} {bad}.");
        var fields = new Dictionary<string, string> { ["ship"] = "{cargo}", ["cargo"] = "water \U0001F30A" };
        var log = text.Create(id, 1, 24, fields, 3);
        var body = text.Generate(24, fields);
        Check(log.Text.Contains("#") && log.Text == new LogEntry(ContentState.Parse(log.State.Serialize())).Text &&
            body.StartsWith("{cargo} water \U0001F30A {bad}"), "stable mask, single substitution");
        Check(log.Discover(1) == null && log.Discover(4) == null && log.Pending, "fragment bounds");
        var read = log.Read(2);
        var revealed = read.Discover(3).Discover(2);
        Check(revealed.Text == body && revealed.Pending && revealed.ReadCount == 1 && revealed.Found == 3 &&
            !read.Pending && read.LastRead == 2 && revealed.Read(4).ReadCount == 2, "fragments and read order");
        Console.WriteLine("Story branches, save recovery, generated logs and fragments passed.");
    }
}
