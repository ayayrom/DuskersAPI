# Load item definitions from a file

Use this when you want someone to change a value without rebuilding your
DLL. Here you'll put two tools in an XML file and read the number of
charges from the game terminal. For a usable drone upgrade, continue to
[the welder example](equipment.md).

## Load a file

**1. Create `tools.xml` beside `ShipNotes.dll`** in
`BepInEx/plugins/ShipNotes`. Save it as UTF-8.

```xml
<content schema="1">
  <entry id="spanner" charges="4" />
  <entry id="welder" charges="2" />
</content>
```

**2. Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).**
The registry maps each ID to a function that returns its charge count.
The function stays available to the command after setup finishes.

```csharp
var tools = new ContentRegistry<Func<int>>();
var path = Path.Combine(Path.GetDirectoryName(Info.Location), "tools.xml");
var schema = new ContentSchema().Integer("charges", 1, 20);
tools.Load(mod, path, schema, row => () => row.Integer("charges"));

var tool = tools.Reference(mod.ContentIdFor("spanner"), () => 0);
mod.Command("spanner", "Check spanner charges", "spanner", command =>
{
    if (tool.IsMissing) command.Alert("Spanner unavailable.");
    else command.Reply("Charges: " + tool.Value());
});
```

**3. Rebuild and restart.** In a mission, enter `spanner`. You should see
`Charges: 4`. Close Duskers, change the value to `6` and restart. This time
the reply should say `Charges: 6`. No rebuild is needed for the XML edit.

### If the command disappears

Check `BepInEx/LogOutput.log` for the path and line number. The entire load
fails if one entry is invalid. Check the filename, self-closing tags, unique
IDs, known fields and range of 1 through 20. The loader rejects DTDs and files
over 4 MiB. Keep the function that builds entries free of side effects.

[ContentSchema](reference/content.md#contentschema) also accepts `Text`,
`Flag`, `Number` and `Reference`. Fields are required unless you supply
defaults. Use a decimal point in numbers. A reference checks the shape of
an ID so the other plugin can load later.

## Define or override an item in code

To skip the file, replace the lines from `var path` through `tools.Load`
with `tools.Register(mod, "spanner", () => 4);`. Register each ID once.

The local name `spanner` becomes `org.example.shipnotes:spanner`. Share
the same registry through [a service](plugin-lifecycle.md#work-with-another-plugin)
if other mods should contribute tools. They can call
`tools.Override(mod, "org.example.shipnotes:spanner", () => 8, 10)` or
supply `<entry override="org.example.shipnotes:spanner" priority="10" charges="8" />`.

The highest priority wins. Ties use ordinal plugin ID order.
`tools.Providers(id)` shows the order. A reference resolves on every read.
If the original provider disappears, overrides wait for it to return.
`IsMissing` distinguishes a fallback from an actual value.

## Save custom state

Add this **after** the registry code in **Setup**. When a campaign opens,
it creates a record with three remaining charges if none exists. The log
shows the saved count and whether the tool definition is available.

```csharp
Campaign.MapReady.Subscribe(mod, player =>
{
    var store = mod.Storage(SaveScope.Campaign);
    var text = store.Read("slot1");
    if (text == null)
    {
        var slot = new ContentState(mod.ContentIdFor("spanner"));
        slot.Set("charges", 3);
        text = slot.Serialize();
        store.Write("slot1", text);
    }
    var saved = ContentState.Parse(text);
    var reference = saved.Resolve(tools, () => 0);
    Logger.LogInfo("Remaining: " + saved.Integer("charges") +
        ", missing: " + reference.IsMissing);
});
```

Keep the original ID and fields if a definition is missing so the item can
work again later. `ContentState` stores text, numbers and a schema version.
See [mod storage](storage.md) for migrations.

## Repeat a loot roll

Inside the `Campaign.MapReady` handler above, create a generator with
`var rolls = new System.Random(mod.Seed("loot", Campaign.UniverseSeed));`.
Calling `rolls.Next(1, 5)` yields one to four charges. The same plugin ID,
stream name and universe seed give you the same first roll. Save the result
if the player should keep it between visits.

[Content methods](reference/content.md) · [Guide index](README.md)
