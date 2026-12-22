# Stories and transmissions

Register the definition when your mod starts. Start it once the campaign exists,
for example from `Campaign.MapReady`. Each step names its outgoing branches.
A finished step with branches waits for `Stories.Choose(id, key)`, even with
one branch. A step with no branches finishes the story.

```csharp
var id = mod.ContentIdFor("signal");
Stories.Arcs.Register(mod, "signal", new StoryArc("Broken relay",
    new StoryObjective("scan", "Locate", "Gather scrap twice.", 2, "share", "keep"),
    new StoryObjective("share", "Transmit", "Send a message."),
    new StoryObjective("keep", "Collect", "Keep the data.")));
Campaign.MapReady.Subscribe(mod, _ => {
    if (Stories.Get(id) == null) Stories.Start(id);
});
Stories.Count(mod, Cargo.Changed, id, "scan",
    e => e.Resource == Supply.Scrap && e.Current > e.Previous);
Stories.Changing.Subscribe(mod, e => {
    if (e.Proposed.Id == id && e.Entering && e.Proposed.Key == "share" &&
        Cargo.Get(Supply.Jump) == 0) e.Cancel("Need jump fuel.");
});
Stories.Completed.Subscribe(mod, e => {
    if (e.Id == id && e.Finished("share")) Cargo.Add(Supply.Scrap, 3);
});
```

Present `Stories.Get(id).Choices` through your own UI or command. Check the
result of `Stories.Choose(id, "share")` before calling `Stories.Advance(id)`
when the player transmits. `ObjectiveCompleted` and `Completed` fire after
saving, never on restore. Check reward capacity first if the reward is required.
The native journal shows the chosen path, counts and choices. Missing definitions
leave campaign progress inert. Keep step keys stable across releases.

## Send and recover a log

```csharp
var message = mod.ContentIdFor("distress");
var fields = LogBook.Fields();
fields["cargo"] = "ice";
var template = new LogTemplate("Dispatch", MessageKind.Transmission,
    "{ship} requests {cargo}.", "{ship} has lost its {cargo}.");
LogBook.Enqueue(message, template, seed: 17, fields: fields, fragments: 3);
```

Use a single text variant for a scripted message. `LogBook.Describing` can set
`Name`, `Directive` and `Cargo` on generated ship headers and default fields.
Substitutions run once when queued. A message ID is unique per campaign.
The first fragment is included. Call `LogBook.Discover(message, 2)` and then
`LogBook.Discover(message, 3)` to remove the remaining corruption.

`LogBook.ShowNext()` opens the oldest pending message in the game reader.
Retry later if the reader is busy. Closing it raises `LogBook.Read` and records
the read count. Discovering another fragment returns the message to the queue.
`LogBook.History` lists previously read entries, most recently read first.
Use `LogBook.Show(message)` to reread one. Saved text survives provider removal.
