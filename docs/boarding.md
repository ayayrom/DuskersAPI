# Check a boarding party before departure

## Checks and warnings

Add this to [ShipNotes → Setup](starters.md#how-to-use-the-examples).
On a test campaign's boarding screen, leave one drone in a deployment
slot and press **Ready**. You'll see `Two drones required.` Move a second
drone into the crew to pass the check.

```csharp
Boarding.Checking.Subscribe(mod, check =>
{
    if (check.Roster.Length < 2) check.Cancel("Two drones required.");
    if (check.Target.Hull == HullIntegrity.Poor) check.Warn("Unstable hull.");
});
```

`Cancel` stops departure. `Warn` lets the player decide. Remove the first
line of the handler if you only want the hull warning. Otherwise a player
with one drone left can't board.

When your mod calls `Boarding.Ready()`, a warning returns a cancelled
result with the message. Show it to the player. If they agree, call
`Boarding.Ready(acknowledgeWarnings: true)`. The game reruns the checks,
including equipment, quarantine, previous visits and a working drone.
A hard refusal still blocks departure.

## Check the target before opening the roster

Add this to **Setup**. On the system map, select the derelict you're
docked at and press **Shift+F8**. You should see its name and hull condition.

```csharp
Controls.Bind(mod, "hull", KeyCode.F8, key =>
{
    var report = Derelicts.Inspect(Boarding.Target);
    Screens.Notify(mod, report == null
        ? "Select the derelict you're docked at."
        : report.Name + " | Hull: " + report.Hull);
}, InputLayer.Map, KeyModifiers.Shift);
```

Use `Boarding.Open()` to open the preparation screen. Once `Boarding.Preparing`
is true, `Boarding.Assign(member, 5)` moves a member of `Fleet.Members` to
reserve. An occupied slot swaps the drones. **Slots 1–4 deploy. Slots 5–7
stay aboard.** `Boarding.Roster` returns the deploying drones in slot order.
Use [Cargo.Equip](cargo.md#move-equipment) for their upgrades.

## Survey and changes

- `Derelicts.Inspect(ship)` also reports age, class, quarantine, transporter
  requirements and infestations. Generated ships have estimated scrap and
  wreck ranges. Difficulty and placement can change the totals. Handmade
  ships return null for these ranges.
- `Derelicts.Configure` saves changes to a ship's name, age, hull or
  quarantine status for that galaxy and ship ID. Omit fields you want to
  keep. Choose a [native ship class](generation.md#use-native-generation)
  before boarding.
- To customize initial drone positions, subscribe to `Boarding.Deploying`.
  Call `deployment.Place(drone, room, heading: 90)` inside that callback.
  Heading is optional and measured in degrees. The deployment object expires
  when the callback returns.

[Boarding methods](reference/boarding.md) · [Change airlocks](rooms-and-doors.md#doors-and-airlocks) · [Guide index](README.md)
