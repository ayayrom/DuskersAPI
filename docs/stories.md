# Write a story with a player choice

In a test campaign, the crew finds a broken relay. Typing `shipnotes`
activates it. The player can then choose whether to share the data.
The campaign remembers the choice.

## Register the story

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
The definition loads once. The map callback starts the story only if it
has no saved progress.

```csharp
var id = mod.ContentIdFor("signal");
Stories.Arcs.Register(mod, "signal", new StoryArc("Broken relay",
    new StoryObjective("relay", "Relay", "Activate the relay.", 1, "share", "keep"),
    new StoryObjective("share", "Transmit", "Send the data."),
    new StoryObjective("keep", "Archive", "Keep the data.")));
Campaign.MapReady.Subscribe(mod, player =>
{
    if (Stories.Get(id) != null) return;
    var result = Stories.Start(id);
    if (!result.Succeeded) Logger.LogWarning(result.Reason);
});
Stories.Completed.Subscribe(mod, story =>
{
    if (story.Id == id) Logger.LogInfo("Relay finished: " + story.Key);
});
```

## Let the player choose

Put this inside **Run**. Start a mission in that campaign and try
the commands below.

```csharp
var id = mod.ContentIdFor("signal");
var story = Stories.Get(id);
if (story == null) { command.Alert("Load a campaign first."); return; }
if (story.IsComplete) { command.Reply("Saved choice: " + story.Key); return; }

if (story.AwaitingChoice)
{
    if (command.Arguments.Count != 1) { command.Alert("Choose share or keep."); return; }
    var choice = Stories.Choose(id, command.Arguments[0]);
    if (!choice.Succeeded) { command.Alert(choice.Reason); return; }
}
var step = Stories.Advance(id);
if (!step.Succeeded) { command.Alert(step.Reason); return; }
story = Stories.Get(id);
command.Reply(story.IsComplete ? "Saved choice: " + story.Key
    : "Relay online. Enter shipnotes share or shipnotes keep.");
```

| In the terminal | What you should see |
| --- | --- |
| `shipnotes` | A prompt to share or keep the data. |
| `shipnotes share` | `Saved choice: share`. Choose `keep` instead for the other ending. |
| `shipnotes` after reloading | The same saved choice. The completion event runs only when the story finishes. |

`Choose` moves to a new objective. `Advance` completes work on it. Even a
single outgoing branch needs a choice. An objective with no branches ends
the story when its goal is met.

For a longer story, use `Stories.Count` to advance an objective when a game
event matches your filter. `Stories.Changing` can reject a branch before
the save. Grant rewards from `ObjectiveCompleted` or `Completed` after
saving and check cargo capacity. Keep the step keys stable across updates.
Missing definitions leave saved progress inactive until the mod returns.

## Read the game's investigations

Use `Stories.Investigations` to read the built-in storylines or
`Stories.Investigation(id)` for one. Until the active profile has opened
its log, the list is empty and individual lookups return null. The
snapshot keeps `Steps` and `Notes` in save order, with A at index zero.
Reading it cannot complete an investigation or award an achievement.

```csharp
Stories.InvestigationChanged.Subscribe(mod, change =>
{
    var story = change.After;
    Logger.LogInfo(story.Key + " complete " + story.IsComplete +
        ", notes complete " + story.AllNotesComplete);
});
```

Check `Api.Supports("investigations")` before relying on this event.
It reports a changed step or note in the current log. Read an initial
snapshot after loading a profile, since loading does not replay writes.

## Send and recover a log

For a separate example, replace the code inside **Run**. Enter
`shipnotes` in a campaign mission. Close the reader, then repeat twice.
Each repeat recovers another fragment until the whole message is readable.

```csharp
var id = mod.ContentIdFor("distress");
var entry = LogBook.Get(id);
if (entry == null)
{
    var fields = LogBook.Fields();
    fields["cargo"] = "ice";
    var text = new LogTemplate("Dispatch", MessageKind.Transmission,
        "{ship} requests {cargo}. Send supplies before the next jump.");
    var queued = LogBook.Enqueue(id, text, fields: fields, fragments: 3);
    if (!queued.Succeeded) { command.Alert(queued.Reason); return; }
}
else if (entry.Corrupted)
{
    var found = LogBook.Discover(id, entry.Found + 1);
    if (!found.Succeeded) { command.Alert(found.Reason); return; }
}
var shown = LogBook.Show(id);
if (!shown.Succeeded) command.Alert(shown.Reason);
```

The first fragment is included. This example discovers the rest in order.
Each ID is unique per campaign. Field substitutions happen once at enqueue.
Closing the reader triggers `LogBook.Read`. New fragments put the message
back in the queue. `ShowNext()` opens the oldest pending entry.
`History` lists recent reads first. Saved text survives provider removal.

[Story and log methods](reference/stories.md) · [Guide index](README.md)
