# Custom content

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Load item definitions from a file](../content.md)

[`ContentId`](#contentid) · [`ContentRef`](#contentref) · [`ContentRegistry`](#contentregistry) · [`ContentRow`](#contentrow) · [`ContentSchema`](#contentschema) · [`ContentState`](#contentstate)

## ContentId

```csharp
public static class ContentId
{
    public static string Create(string pluginId, string name);
    public static bool IsValid(string id);
}
```

[ContentRegistry.cs](../../src/Content/ContentRegistry.cs)

## ContentRef

Resolves on demand, including when a provider was removed or an override was withdrawn.

```csharp
public sealed class ContentRef<T> where T : class
{
    public string Id { get; }
    public bool IsMissing { get; }
    public T Value { get; }
}
```

[ContentRegistry.cs](../../src/Content/ContentRegistry.cs)

## ContentRegistry

A namespaced table for definitions, behaviors or other mod resources.

```csharp
public sealed class ContentRegistry<T> where T : class
{
    public ContentRegistry();

    public string[] Ids { get; }

    public T Get(string id);
    // Parse and validate a whole file. Roll back the batch if registration fails.
    public IDisposable Load(ModContext owner, string path, ContentSchema schema,
        Func<ContentRow, T> create);
    public IDisposable Override(ModContext owner, string id, T value, int priority = 0);
    // List providers in precedence order, including dormant overrides.
    public string[] Providers(string id);
    public ContentRef<T> Reference(string id, T fallback = null);
    public IDisposable Register(ModContext owner, string name, T value);
}
```

[ContentRegistry.cs](../../src/Content/ContentRegistry.cs)

## ContentRow

```csharp
public sealed class ContentRow
{
    public int Column { get; }
    public int Line { get; }
    public string Name { get; }
    public string OverrideId { get; }
    public string Path { get; }
    public int Priority { get; }
    public string this[string key] { get; }

    public bool Flag(string key);
    public int Integer(string key);
    public float Number(string key);
}
```

[ContentSchema.cs](../../src/Content/ContentSchema.cs)

## ContentSchema

Validate flat XML definitions. Missing fields without defaults are required.

```csharp
public sealed class ContentSchema
{
    public ContentSchema(int version = 1);

    public ContentSchema Flag(string name, bool? fallback = null);
    public ContentSchema Integer(string name, int min, int max, int? fallback = null);
    public ContentSchema Number(string name, float min, float max, float? fallback = null);
    public ContentRow[] Read(string path);
    public ContentSchema Reference(string name, string fallback = null);
    public ContentSchema Text(string name, string fallback = null);
}
```

[ContentSchema.cs](../../src/Content/ContentSchema.cs)

## ContentState

Portable, inert state. Store namespaced IDs instead of assembly or Unity object references.

```csharp
public sealed class ContentState
{
    public ContentState(string id, int schema = 1);

    public string Id { get; }
    public string[] Keys { get; }
    public int Schema { get; }
    public string this[string key] { get; set; }

    public int Integer(string key, int missing = 0);
    public float Number(string key, float missing = 0);
    public static ContentState Parse(string text);
    public ContentRef<T> Resolve<T>(ContentRegistry<T> registry, T fallback = null) where T : class;
    public string Serialize();
    public void Set(string key, float value);
    public void Set(string key, int value);
}
```

[ContentState.cs](../../src/Content/ContentState.cs)
