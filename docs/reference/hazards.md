# Environmental hazards

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Warn the player about radiation](../hazards.md)

[`Hazards`](#hazards) · [`HazardChange`](#hazardchange) · [`HazardTimer`](#hazardtimer) · [`RoomHazard`](#roomhazard) · [`RadiationRequest`](#radiationrequest)

## Hazards

```csharp
public static class Hazards
{
    public static GameEvent<HazardChange> Changed { get; }
    public static GameEvent<DroneHandle> Ejecting { get; }
    public static GameEvent<RoomHandle> Impact { get; }
    public static BaseGameEvent[] NativeEvents { get; }
    public static GameEvent<RadiationRequest> Radiating { get; }
    public static HazardTimer[] Scheduled { get; }

    public static ActionResult Debris(RoomHandle room, string model, Vector2 at, Vector2 velocity,
        out GameObject debris);
    // Read local resource names on demand. The game owns these assets.
    public static string[] DebrisModels();
    public static HazardTimer Schedule(ModContext owner, string name, Action<HazardTimer> execute,
        float delay, float interval = 0, float chance = 1, float cooldown = 0, int seed = 0);
    public static bool SupportsCheckpoint(Type nativeEvent);
    public static ActionResult Trigger(BaseGameEvent hazard);
    public static ActionResult Tune(BaseGameEvent hazard, float chance, float interval,
        float cooldown, bool once = false);
}
```

[HazardTimer.cs](../../src/Content/HazardTimer.cs) · [EnvironmentalEvents.cs](../../src/Gameplay/EnvironmentalEvents.cs) · [Hazards.cs](../../src/Gameplay/Hazards.cs) · [TimerCheckpoint.cs](../../src/Simulation/TimerCheckpoint.cs)

## HazardChange

```csharp
public sealed class HazardChange
{
    public RoomHazard Current { get; }
    public RoomHazard Previous { get; }
    public RoomHandle Room { get; }
}
```

[Hazards.cs](../../src/Gameplay/Hazards.cs)

## HazardTimer

One mod-owned event on the current mission's simulation clock.

```csharp
public sealed class HazardTimer : IDisposable
{
    public int Checks { get; }
    public string Id { get; }
    public bool IsCancelled { get; }
    public int Occurrences { get; }
    public float Remaining { get; }
    // One-based registration number for this content ID in the current mission.
    public int Sequence { get; }

    public void Dispose();
}
```

[HazardTimer.cs](../../src/Content/HazardTimer.cs)

## RoomHazard

```csharp
[Flags]
public enum RoomHazard
{
    None = 0,
    LosingPressure = 1,
    Vacuum = 2,
    RegainingPressure = 4,
    Punctured = 8,
    RadiationWarning = 16,
    Flooding = 32,
    Irradiated = 64,
    Venting = 128,
    Decontaminating = 256,
}
```

[Hazards.cs](../../src/Gameplay/Hazards.cs)

## RadiationRequest

```csharp
public sealed class RadiationRequest : Cancellable
{
    public float Factor { get; set; }
    public RoomHandle Room { get; }
    public string Source { get; }
}
```

[Hazards.cs](../../src/Gameplay/Hazards.cs)
