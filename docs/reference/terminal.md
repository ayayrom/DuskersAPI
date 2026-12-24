# Terminal commands

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Add a terminal command](../terminal-commands.md)

[`Terminal`](#terminal) · [`CommandContext`](#commandcontext) · [`CommandExecution`](#commandexecution) · [`CommandLine`](#commandline) · [`Aliases`](#aliases) · [`CommandAlias`](#commandalias) · [`Prediction`](#prediction)

## Terminal

Register once during plugin startup or on the main thread. Dispose on shutdown.

```csharp
public static class Terminal
{
    public static bool Available { get; }
    public static Rect Bounds { get; }
    public static bool Enlarged { get; }
    public static GameEvent<CommandExecution> Executed { get; }
    public static GameEvent<CommandExecution> Executing { get; }
    public static int FontSize { get; }
    public static string[] History { get; }
    public static string InputText { get; }
    public static GameEvent<TerminalOutput> Output { get; }
    public static string PendingConfirmation { get; }
    public static GameEvent<Prediction> Predicting { get; }
    public static string PredictionText { get; }
    public static Vector2 ScrollPosition { get; }
    public static GameEvent<CommandLine> Sending { get; }

    public static ActionResult CancelConfirmation();
    public static ActionResult Confirm();
    // Success means the native parser received the line. Queued actions can finish later.
    public static ActionResult Execute(string line);
    public static ActionResult Layout(bool enlarged, int fontSize, Vector2? position = null);
    public static string[] Predict(string prefix, bool forHelp = false);
    // Reserves a name across missions. Duplicate command names throw. A game command or player
    // alias takes precedence and suppresses the registration while in conflict. Keep availableWhen
    // fast. The console checks it during completion, help and execution.
    public static IDisposable Register(string ownerId, string name, string description,
        string example, Action<CommandContext> handler,
        Func<MissionSnapshot, bool> availableWhen = null);
    public static ActionResult Scroll(Vector2 normalized);
    public static ActionResult Sequence(params string[] commands);
    public static int Uses(string name);
}
```

[Terminal.cs](../../src/Commands/Terminal.cs) · [Prediction.cs](../../src/UI/Prediction.cs) · [TerminalControl.cs](../../src/UI/TerminalControl.cs) · [TerminalOutput.cs](../../src/UI/TerminalOutput.cs)

## CommandContext

Arguments and explicit drone targets as parsed by the native console.

```csharp
public sealed class CommandContext
{
    public ReadOnlyCollection<string> Arguments { get; }
    public ReadOnlyCollection<int> DroneNumbers { get; }
    public bool IsConfirmed { get; }
    public bool IsPartOfSequence { get; }
    public MissionSnapshot Mission { get; }
    public string Name { get; }
    public string RawCommandLine { get; }

    public void Alert(string message);
    // Check non-target arguments and show the command example on failure.
    public bool CheckArgumentCount(int minimum, int maximum);
    // Return false until the player repeats the same command and arguments outside a sequence.
    public bool Confirm(string question);
    public void Reply(string message);
    // Resolve all explicit targets, or the selected drone when none were given.
    public bool TryGetDrones(out ReadOnlyCollection<DroneInfo> drones);
}
```

[CommandContext.cs](../../src/Commands/CommandContext.cs)

## CommandExecution

```csharp
public sealed class CommandExecution : Cancellable
{
    public bool ConfirmationRequested { get; }
    public bool Confirmed { get; }
    public bool Handled { get; }
    public bool IsPartOfSequence { get; }
    public string Name { get; }
    public bool Queued { get; }
    public string Text { get; }
}
```

[TerminalControl.cs](../../src/UI/TerminalControl.cs)

## CommandLine

```csharp
public sealed class CommandLine : Cancellable
{
    public bool FromApi { get; }
    public string Original { get; }
    public string Text { get; set; }
}
```

[TerminalControl.cs](../../src/UI/TerminalControl.cs)

## Aliases

Runtime aliases owned by mods. Player aliases always win on collision.

```csharp
public static class Aliases
{
    public static CommandDefinition[] Player { get; }
    public static CommandAlias[] Registered { get; }

    public static CommandAlias Find(string name);
    public static ActionResult OpenEditor();
    public static CommandAlias Register(ModContext owner, string name, string template);
}
```

[Aliases.cs](../../src/Commands/Aliases.cs) · [TerminalControl.cs](../../src/UI/TerminalControl.cs)

## CommandAlias

```csharp
public sealed class CommandAlias : IDisposable
{
    public bool Active { get; }
    public string Name { get; }
    public string OwnerId { get; }
    public string Template { get; }

    public void Dispose();
    public void Set(string template);
}
```

[Aliases.cs](../../src/Commands/Aliases.cs)

## Prediction

```csharp
public sealed class Prediction
{
    public bool ForHelp { get; }
    public string Prefix { get; }

    public bool Suggest(string word);
}
```

[Prediction.cs](../../src/UI/Prediction.cs)
