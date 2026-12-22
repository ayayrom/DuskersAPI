# Mission control

Subscribe to `Api.MissionLoaded` to set starting conditions for each
boarding attempt. The mission ID and live handles are ready. The baseline
for cargo changes is already recorded. `MissionControl.Scene` gives the
Unity scene name. Check the snapshot's `HasStarted` before calling
`MissionControl.Start()`. Pass `true` for transporter deployment.

```csharp
MissionControl.ExitRequested.Subscribe(mod, request =>
{
    if (request.Preview != null && request.Preview.StrandedDroneIds.Length > 0)
        request.Cancel("Return the fleet to the boarding ship.");
});
```

- `Preview()` lists drones outside the bay and equipment left aboard the
  derelict. It is conservative until the game chooses transporter and
  collector rescues. `Exiting` applies the actual rescue lists.
- `Extract()` asks the game to exit. It reports cancellation or a pending
  native warning if departure has not begun. Let the player resolve the
  prompt. Native exit commands also raise `ExitRequested` after initial
  warnings. Dispose the subscription to remove a restriction.
- `Pause()` and `Resume()` control an API pause. They leave the game's
  own menus in control. `SetTimer(seconds)` changes the mission clock.
  `SetSpeed(multiplier)` sets Unity time scale until the attempt ends.
- `Abort(reason)` goes to the main menu. `Restart()` reloads the same
  mission scene, resets transient state and issues a new mission ID.
  Neither operation rolls back writes to campaign files. A procedurally
  generated scene can generate a new layout.

`Completed` fires once per attempt. `MissionControl.Last` holds the
detached summary after unload. Check `Outcome` and `Reason` before using it.
`Changes` contains the native debrief descriptions. `ScrapCollected`,
`PropulsionCollected` and `JumpCollected` use the game's salvage counters.
`Change(Supply.Scrap)` gives the net change in stores including
expenditure and capacity limits. `CargoChange` counts inventory items.
An unexpected scene unload gives an interrupted report with the latest
available data.
