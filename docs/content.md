# Register content

Use a shared `ContentRegistry<T>` for one kind of definition or C# behavior.
A mod registers a local name. Consumers use the full `plugin.id:name`.

```csharp
// Share this table with other plugins through a common library or Services.
var tools = new ContentRegistry<Func<int>>();
var registration = tools.Register(mod, "spanner", () => 4);
var tool = tools.Reference("example.tools:spanner", () => 0);
int charges = tool.Value();
```

References resolve on every read, including after a mod unloads.
Check `tool.IsMissing` to distinguish fallback behavior. Call
`registration.Dispose()` to remove the entry early.

## Load a file

```xml
<content schema="1">
  <entry id="spanner" charges="4" />
  <entry id="welder" charges="2" />
</content>
```

```csharp
var schema = new ContentSchema().Integer("charges", 1, 20);
var file = tools.Load(mod, path, schema, row => () => row.Integer("charges"));
```

Choose either the C# registration or the file for the same ID.
Entries are self-closing. Fields are required unless you supply defaults.
Use `Text`, `Flag`, `Integer`, `Number` and `Reference` to declare fields.
Read strings with `row["name"]`. Numbers use invariant culture.
A reference validates the ID format and allows the other plugin to load later.
The loader rejects unknown fields, duplicate IDs, DTDs and files over 4 MiB.
Errors include the path and position. Registration failure rolls back all
entries from that load. Keep the factory free of side effects.

Another mod can call `tools.Override(mod, "example.tools:spanner", () => 8, 10)`
or load `<entry override="example.tools:spanner" priority="10" charges="8" />`.
The highest priority wins. Equal priorities use ordinal plugin ID order.
Overrides remain dormant when the base definition is absent.
Use `tools.Providers(id)` to inspect precedence.

## Save custom state

```csharp
var slot = new ContentState("example.tools:spanner");
slot.Set("charges", 3);
var run = mod.Storage(SaveScope.Campaign);
run.Write("slot1", slot.Serialize());

var saved = ContentState.Parse(run.Read("slot1"));
var restored = saved.Resolve(tools, () => 0);
```

Keep the original ID and fields when a definition is unavailable. The
reference works again when the provider returns. The serializer stores
text, numbers and an explicit schema. It never loads code from a save.
See [mod storage](storage.md) for migrations.

Use `new System.Random(mod.Seed("loot", worldSeed))` for a reproducible
stream independent of other mods and Unity's random state.
