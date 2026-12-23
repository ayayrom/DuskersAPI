# Warn the player about radiation

## Show a warning when a known room becomes dangerous

Add this in [ShipNotes → Setup](starters.md#how-to-use-the-examples).
When radiation starts spreading through a discovered room, a notice
such as `Radiation in r2` appears. The check against `Previous` avoids
a second alert when the same room changes from flooding to irradiated.

```csharp
const RoomHazard danger = RoomHazard.Irradiated | RoomHazard.Flooding;
Hazards.Changed.Subscribe(mod, change =>
{
    if ((change.Current & danger) == 0 || (change.Previous & danger) != 0) return;
    var room = change.Room;
    if (room.IsDiscovered && !string.IsNullOrEmpty(room.Label))
        Screens.Notify(mod, "Radiation in " + room.Label);
});
```

This only catches new radiation. If the player discovers an already dangerous
room, use [HazardWatch](../examples/HazardWatch/HazardWatch.cs). It also checks
rooms on discovery, draws a yellow outline and removes it when the danger clears.

## Test a timer without causing a leak

Add the following to **Setup**. Start a mission and wait ten simulation
seconds. You'll see the number of known contaminated rooms even when it's
zero. Pause the game to check that the timer pauses too.

```csharp
Api.MissionStarted.Subscribe(mod, mission =>
{
    Hazards.Schedule(mod, "radiationcheck", timer =>
    {
        int count = 0;
        foreach (var room in World.Rooms)
            if (room.IsDiscovered && room.IsContaminated) count++;
        Screens.Notify(mod, "Known contaminated rooms: " + count);
    }, delay: 10, interval: 30);
});
```

The check repeats every 30 seconds until mission exit or mod disposal.
Set `interval: 0` for a single attempt. `chance: 0.2f` gives each check a
20% chance. `cooldown` sets the minimum wait after a success. A slow frame
can run at most one check per timer. Inspect `Checks`, `Occurrences` and
`Remaining` to debug timing.

## Change the danger

Use a disposable mission for these actions. Venting and impacts can eject
drones or destroy items permanently.

| Goal | What to check |
| --- | --- |
| Start radiation | `room.Radiate("reactor leak", 0.5f)` creates a source. `Hazards.Radiating` can cancel it or change the factor. The game handles spread. |
| Contain and clean up | `room.Contain()` closes doors in sequence. Some can stay closed after failure. `Decontaminate()` starts cleanup. Watch `HazardsNow` for completion. |
| Vent a room | `room.Vent(airlock)` opens an undocked airlock. `Hazards.Ejecting` reports suction. Call `drone.CancelSuction()` before the drone leaves. |
| Simulate an impact | `room.Impact` takes percentages from 0 to 100. `SealBreach()` starts pressure recovery once other paths to space are closed. Lost equipment stays lost. |
| Change a game event | Pick from `Hazards.NativeEvents`. `Tune` adjusts its odds and timing. `Trigger` skips the random check. |

[Hazard methods](reference/hazards.md) · [Doors and airlocks](rooms-and-doors.md) ·
[Guide index](README.md)
