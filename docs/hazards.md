# Hazards

Schedule events from a loaded mission. Each timer belongs to the registering
mod and stops on mission unload or mod disposal. This example checks a sealed
room every ten simulation seconds after the first minute.

```csharp
Hazards.Schedule(mod, "leak", timer =>
{
    if (!room.IsCurrent || room.IsBoardingVessel) { timer.Dispose(); return; }
    if (!room.IsContaminated && room.RadiationContained)
        room.Radiate("reactor leak", 0.5f);
}, delay: 60, interval: 10, chance: 0.2f, cooldown: 45, seed: 17);
```

- An interval of zero makes a single attempt. Chance is 0–1 per check.
  The cooldown sets the minimum delay after a success. Pausing freezes time.
  A slow frame can cause one attempt per timer. Check `Checks`, `Occurrences`
  and `Remaining` to inspect a timer.
- Inspect `Hazards.NativeEvents` for the game's own events. `Tune` changes
  probability, check frequency, cooldown and one-shot behavior. `Trigger`
  calls the native event directly and skips its random check.
- Subscribe to `Hazards.Changed` for previous and current `RoomHazard` flags.
  `Hazards.Radiating` can cancel a radiation source or change its factor.
  The game handles spread and exposure. `Contain()` closes doors in order
  and can leave some closed on failure. `Decontaminate()` begins cleanup.
  Watch `room.HazardsNow` for completion.
- `room.Vent(airlock)` opens an undocked airlock to space. A drone in the room
  can be pulled toward the opening with `PullToward`. `Hazards.Ejecting`
  signals the start of suction. Use `CancelSuction()` before the drone leaves.
- `room.Impact(reason, breakChance, openChance, radiationOnlyChance)` takes
  percentages from 0 to 100. A breach can irreversibly destroy devices and
  eject contents. `SealBreach()` starts pressure recovery if all other paths
  to space are closed. It cannot restore lost equipment.
- Choose a name from `Hazards.DebrisModels()` and use `Hazards.Debris` with
  an in-room point and velocity for individual debris pieces. Destroy the
  returned scene object when your effect ends.
