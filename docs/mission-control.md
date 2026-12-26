# Check what you'll leave behind

## Preview an extraction

In a mission, move a drone out of the bay. Enter `shipnotes` with this code
in [Run](starters.md#how-to-use-the-examples). The preview leaves the
mission running. Bring the drone back and compare the counts.

```csharp
var preview = MissionControl.Preview();
if (preview == null) { command.Alert("No active mission."); return; }
command.Reply("Drones outside the bay: " + preview.StrandedDroneIds.Length);
command.Reply("Equipment left behind: " + preview.AbandonedEquipment.Length);
```

The preview can overestimate losses. The game decides transporter and
collector rescues later. `MissionControl.Exiting` includes those decisions.

## Stop an accidental departure

If you want to **block extraction** while a drone is outside, add this in
**Setup**. It also blocks departures where a transporter might have rescued
the drone. To allow those, use the preview alone.

```csharp
MissionControl.ExitRequested.Subscribe(mod, request =>
{
    if (request.Preview != null && request.Preview.StrandedDroneIds.Length > 0)
        request.Cancel("Return the fleet to the boarding ship.");
});
```

Try leaving with a drone outside. After the game's own warnings, the
request should be refused. Return all drones and try again.
`MissionControl.Extract()` can also return a pending native warning.
Let the player answer it. Keep and dispose the subscription to lift your rule.

## Read the debrief

Add this in **Setup**. After extraction, check `BepInEx/LogOutput.log`.

```csharp
MissionControl.Completed.Subscribe(mod, result =>
    Logger.LogInfo(result.Outcome + " | picked up " + result.ScrapCollected +
        " scrap | net change " + result.Change(Supply.Scrap)));
```

Collected scrap counts pickups. The net change includes spending and
storage limits. `Completed` fires once per attempt. `MissionControl.Last`
retains the report after unload. Check `Outcome` and `Reason` before
granting rewards. A scene can close early and produce an interrupted report.

## Control a test mission

| Goal | When and how |
| --- | --- |
| Set starting conditions | Use `Api.MissionLoaded`. The cargo baseline is already recorded. Check `HasStarted` before `MissionControl.Start()`. Pass `true` for a transporter. |
| Pause or speed up play | `Pause()` and `Resume()` manage the API pause. Game menus still control their own pause. `SetSpeed(multiplier)` accepts a finite value above zero through 100 for this attempt. `SetTimer(seconds)` accepts 0 through 10,000,000. |
| Leave or retry | `Abort(reason)` returns to the main menu. `Restart()` reloads the scene with a new mission ID and possibly a different generated layout. Campaign file writes survive both operations. |

[Mission report fields](reference/missions.md#missionsummary) ·
[Commandeering](takeover.md) · [Guide index](README.md)
