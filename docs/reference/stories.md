# Story, logs and training

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Write a story with a player choice](../stories.md) · [Teach the player a new control](../training.md)

[`Stories`](#stories) · [`InvestigationProgress`](#investigationprogress) · [`StoryArc`](#storyarc) · [`StoryObjective`](#storyobjective) · [`StoryProgress`](#storyprogress) · [`StoryRequest`](#storyrequest) · [`LogBook`](#logbook) · [`LogEntry`](#logentry) · [`LogHeader`](#logheader) · [`LogTemplate`](#logtemplate) · [`MessageKind`](#messagekind) · [`Training`](#training) · [`TrainingPlan`](#trainingplan) · [`HelpTopics`](#helptopics) · [`Hints`](#hints) · [`ChallengeLevel`](#challengelevel) · [`DifficultyPreset`](#difficultypreset)

## Stories

```csharp
public static class Stories
{
    public static StoryProgress[] All { get; }
    public static ContentRegistry<StoryArc> Arcs { get; }
    public static GameEvent<StoryProgress> Changed { get; }
    public static GameEvent<StoryRequest> Changing { get; }
    public static GameEvent<StoryProgress> Completed { get; }
    // Individual step or note writes in the active log. Loading a profile does not replay progress.
    public static GameEvent<Change<InvestigationProgress>> InvestigationChanged { get; }
    // Empty until the game has opened the current log data.
    public static InvestigationProgress[] Investigations { get; }
    public static GameEvent<StoryProgress> ObjectiveCompleted { get; }

    public static ActionResult Advance(string id, int amount = 1);
    public static ActionResult Choose(string id, string key);
    // Count matching events only while this objective is active.
    public static IDisposable Count<T>(ModContext owner, GameEvent<T> source, string id, string key,
        Predicate<T> filter = null);
    public static StoryProgress Get(string id);
    public static InvestigationProgress Investigation(StorylineId id);
    public static ActionResult Start(string id);
}
```

[SharedContent.cs](../../src/Content/SharedContent.cs) · [Stories.cs](../../src/Content/Stories.cs) · [Investigations.cs](../../src/Gameplay/Investigations.cs) · [Journal.cs](../../src/Gameplay/Journal.cs)

## InvestigationProgress

Native investigation status in save order. Index zero is step A or note A.

```csharp
public sealed class InvestigationProgress
{
    public bool AllNotesComplete { get; }
    public StorylineId Id { get; }
    public bool IsComplete { get; }
    public string Key { get; }
    public ReadOnlyCollection<ObjectiveManual.StepStateEnum> Notes { get; }
    public ReadOnlyCollection<ObjectiveManual.StepStateEnum> Steps { get; }
}
```

[Investigations.cs](../../src/Gameplay/Investigations.cs)

## StoryArc

```csharp
public sealed class StoryArc
{
    public StoryArc(string title, params StoryObjective[] steps);

    public StoryObjective First { get; }
    public string Title { get; }

    public StoryObjective Find(string key);
}
```

[StoryArc.cs](../../src/Content/StoryArc.cs)

## StoryObjective

```csharp
public sealed class StoryObjective
{
    public StoryObjective(string key, string title, string text, int goal = 1,
        params string[] next);

    public int Goal { get; }
    public string Key { get; }
    public string[] Next { get; }
    public string Text { get; }
    public string Title { get; }
}
```

[StoryArc.cs](../../src/Content/StoryArc.cs)

## StoryProgress

An immutable snapshot. The definition resolves again if its provider returns.

```csharp
public sealed class StoryProgress
{
    public StoryArc Arc { get; }
    public bool AwaitingChoice { get; }
    public string[] Choices { get; }
    public int Count { get; }
    public StoryObjective Current { get; }
    public string[] History { get; }
    public string Id { get; }
    public bool IsComplete { get; }
    public string Key { get; }

    public bool Finished(string key);
}
```

[StoryArc.cs](../../src/Content/StoryArc.cs)

## StoryRequest

```csharp
public sealed class StoryRequest : Cancellable
{
    public bool Entering { get; }
    public StoryProgress Previous { get; }
    public StoryProgress Proposed { get; }
}
```

[StoryArc.cs](../../src/Content/StoryArc.cs)

## LogBook

Each distinct message is keyed by a namespaced content ID. Reading is explicit.

```csharp
public static class LogBook
{
    public static GameEvent<LogHeader> Describing { get; }
    public static LogEntry[] History { get; }
    public static LogEntry[] Queue { get; }
    public static GameEvent<LogEntry> Queued { get; }
    public static GameEvent<LogEntry> Read { get; }
    public static GameEvent<LogEntry> Revealed { get; }

    public static ActionResult Discover(string id, int fragment);
    public static ActionResult Enqueue(string id, LogTemplate template, int seed = 0,
        IDictionary<string, string> fields = null, int fragments = 1);
    public static Dictionary<string, string> Fields();
    public static LogEntry Get(string id);
    public static ActionResult Show(string id);
    public static ActionResult ShowNext();
}
```

[LogBook.cs](../../src/Gameplay/LogBook.cs)

## LogEntry

```csharp
public sealed class LogEntry
{
    public bool Corrupted { get; }
    public int Found { get; }
    public int Fragments { get; }
    public string Id { get; }
    public MessageKind Kind { get; }
    public int LastRead { get; }
    public int Order { get; }
    public bool Pending { get; }
    public int ReadCount { get; }
    public string Text { get; }
    public string Title { get; }

    public bool Has(int fragment);
}
```

[LogTemplate.cs](../../src/Content/LogTemplate.cs)

## LogHeader

Set any supplied fields to customize the current ship's generated log header.

```csharp
public sealed class LogHeader
{
    public string Cargo { get; set; }
    public string Directive { get; set; }
    public string Name { get; set; }
    public DungeonInfo Ship { get; }
}
```

[LogBook.cs](../../src/Gameplay/LogBook.cs)

## LogTemplate

Substitution is single pass. Unknown tokens stay literal.

```csharp
public sealed class LogTemplate
{
    public LogTemplate(string title, MessageKind kind, params string[] variants);

    public MessageKind Kind { get; }
    public string Title { get; }

    public string Generate(int seed, IDictionary<string, string> fields = null);
}
```

[LogTemplate.cs](../../src/Content/LogTemplate.cs)

## MessageKind

```csharp
public enum MessageKind
{
    ShipLog = 0,
    Transmission = 1,
}
```

[LogTemplate.cs](../../src/Content/LogTemplate.cs)

## Training

```csharp
public static class Training
{
    public static bool Active { get; }
    public static TutorialStep Current { get; }
    public static GameEvent<TutorialStep> Ended { get; }
    public static GameEvent<TrainingPlan> Preparing { get; }
    public static GameEvent<TutorialStep> Started { get; }

    public static ActionResult Launch();
}
```

[Training.cs](../../src/Gameplay/Training.cs)

## TrainingPlan

Only open during Training.Preparing. Index zero runs first.

```csharp
public sealed class TrainingPlan
{
    public int Count { get; }
    public TutorialStep this[int index] { get; }

    public void Insert(ModContext owner, int index, string text, Func<bool> completed,
        bool allowJumpAhead = false);
    public void RemoveAt(int index);
}
```

[Training.cs](../../src/Gameplay/Training.cs)

## HelpTopics

In-game manual pages. Each entry is removed with the mod that registered it.

```csharp
public static class HelpTopics
{
    public static IDisposable Add(ModContext owner, string name, string body, bool command = false);
}
```

[Guidance.cs](../../src/UI/Guidance.cs)

## Hints

```csharp
public static class Hints
{
    public static IHint Current { get; }
    public static bool Enabled { get; }
    public static GameEvent<IHint> Started { get; }

    public static void Dismiss();
    public static bool IsCustom(IHint hint);
    public static IDisposable On<T>(ModContext owner, GameEvent<T> source, Func<T, string> message,
        float seconds = 5f, Color? color = null);
    public static ActionResult Show(string text, float seconds = 5f, Color? color = null);
}
```

[Guidance.cs](../../src/UI/Guidance.cs)

## ChallengeLevel

```csharp
public enum ChallengeLevel
{
    Normal = 0,
    Easy = 1,
    Hard = 2,
}
```

[Difficulty.cs](../../src/Gameplay/Difficulty.cs)

## DifficultyPreset

Native difficulty settings in the modded profile. Apply before generation.

```csharp
public sealed class DifficultyPreset
{
    public DifficultyPreset();

    public bool AbnormalRevisits { get; set; }
    public bool AirlockWarnings { get; set; }
    public static GameEvent<DifficultyPreset> Applied { get; }
    public bool BlockingDrones { get; set; }
    public static DifficultyPreset Current { get; }
    public bool EasyFirstGalaxy { get; set; }
    public bool EnemyReticles { get; set; }
    public bool ObstaclesInOtherRooms { get; set; }
    public bool ObstaclesInStartRoom { get; set; }
    public static ContentRegistry<DifficultyPreset> Presets { get; }
    public bool Radiation { get; set; }
    public bool ResetEnemies { get; set; }
    public ChallengeLevel Scrap { get; set; }
    public SlimeDifficulty Slime { get; set; }
    public ChallengeLevel UpgradeWear { get; set; }
    public bool Vents { get; set; }

    public ActionResult Apply();
}
```

[Difficulty.cs](../../src/Gameplay/Difficulty.cs)
