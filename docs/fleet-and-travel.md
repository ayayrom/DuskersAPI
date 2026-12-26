# Remember a drone between missions

## Attach a note to the selected drone

Put this in [ShipNotes → Run](starters.md#how-to-use-the-examples).
In a campaign mission, select a drone and type `shipnotes` to read its
note. Enter `shipnotes tag` to save the example reminder. This replaces
any existing API note for that drone.

```csharp
var drone = World.SelectedDrone;
if (drone == null || drone.PersistentId <= 0 || Campaign.Id == null)
{
    command.Alert("Select a fleet drone in a campaign.");
    return;
}
if (!command.CheckArgumentCount(0, 1)) return;
if (command.Arguments.Count == 1)
{
    if (command.Arguments[0] != "tag") { command.Alert("Use shipnotes tag"); return; }
    var saved = drone.SetNote("Keep the spare sensor here");
    if (!saved.Succeeded) { command.Alert(saved.Reason); return; }
}
command.Reply(drone.Name + " | " + (string.IsNullOrEmpty(drone.Note) ? "No note" : drone.Note));
```

On the next mission, select the same drone and enter `shipnotes` again.
The note follows the drone even if you rename or renumber it. Clear it
with `drone.SetNote("")`. The game's own name field is separate.

On the campaign map, a member of `Fleet.Members` has an `InternalID`.
In a mission, the matching drone calls it `PersistentId`. Use that ID with
`Fleet.Note(id)` or `Fleet.History(id)` across scenes. The journal starts
when the API loads the campaign. Filter by `Kind` and `Outcome` before
counting successes because restarts are recorded too.

## Travel

To list destinations you can afford, add this to **Setup**. On map load
look in `BepInEx/LogOutput.log` for the destination, time and fuel cost.
After a trip, compare the estimate with the arrival record.

```csharp
Campaign.MapReady.Subscribe(mod, player =>
{
    var routes = Travel.Routes(systems: false, reachableOnly: true);
    Logger.LogInfo("Reachable stops: " + routes.Length);
    foreach (var route in routes)
        Logger.LogInfo(route.Destination.Name + " | days " + route.Days + " | fuel " + route.Fuel);
});
Travel.Arrived.Subscribe(mod, trip =>
    Logger.LogInfo("Travelled " + trip.DaysSpent + " days, spent " + trip.FuelSpent + " fuel"));
```

| Where to go | Request | Cost |
| --- | --- | --- |
| Ship in this system | `Travel.Visit(ship)` on the local map | One propulsion per day. |
| Another star system | `Travel.Jump(system)` on the star map. Use `Routes(systems: true)` to plan. | One jump cell per 15 days, rounded up. Recharges propulsion. |
| Connected gates | `Travel.RequestGate()` when docked at a gate | A link between two visited gates costs no fuel or days. The repair step still runs. |

`Departing` runs before charging. A handler can cancel or change `Days`,
which affects both time and fuel. `Departed` means the game accepted
the trip. Only `Arrived` adds a travel record. If the game asks for
confirmation, wait for the player's choice. `Interrupted` includes pending
prompts, cancellations and abandoned transitions.

Check the result of `Visit`, `Jump` or `RequestGate` even when the
destination is highlighted. A `NativeActions.Navigating` listener can
veto selection before a travel plan exists. In that case the call returns
`ActionStatus.Cancelled` without a departure or a fuel charge.
`RequestGate()` opens destination selection. The player still chooses
and confirms the trip. Keep map changes out of `Repairing` while
the game resolves travel costs.

`Travel.Recharge()` invokes a propulsion recharge. `Travel.Repair(days)`
runs daily repairs without moving. It can restore repairable drones,
recharge upgrades and clear video loss. `Repairing` lets you adjust or
cancel the duration.

[Fleet methods](reference/campaign.md#fleet) · [Maps](maps.md) · [Guide index](README.md)
