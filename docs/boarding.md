# Boarding

Select your current dock before calling `Boarding.Open()`. Check
`Boarding.Preparing` before changing the roster or pressing Ready.

```csharp
var target = Boarding.Target;
var report = Derelicts.Inspect(target);
if (report == null || !report.HasEquipment) return;
if (!Boarding.Open().Succeeded) return;
var members = Fleet.Members;
if (members.Length > 2) Boarding.Assign(members[2], 5);
```

Slots 1 through 4 deploy. Slots 5 through 7 stay on the ship.
Assigning an occupied slot swaps the two drones. Read `Boarding.Roster`
in slot order and use [Cargo.Equip](cargo.md) for native upgrades.

## Checks and warnings

```csharp
Boarding.Checking.Subscribe(mod, check =>
{
    if (check.Roster.Length < 2) check.Cancel("Two drones required.");
    if (check.Target.Hull == HullIntegrity.Poor) check.Warn("Unstable hull.");
});
```

The game shows warnings on its Ready button. API calls to `Boarding.Ready()`
return a cancelled result with the text. After player confirmation, call
`Boarding.Ready(acknowledgeWarnings: true)`. This reruns checks and honors
hard refusals. The API also checks equipment, quarantine, visits and
whether at least one selected drone can operate.

Use `Boarding.Deploying` to adjust initial positions. Inside the callback,
`deployment.Place(drone, room, heading: 90)` finds a safe position using
the native room. Heading is optional and in degrees. The deployment
object expires when the callback returns.

## Survey and changes

`Derelicts.Inspect(ship)` snapshots name, design, class, age, hull, quarantine,
transport requirements and infestation count. For generated ships it
reports base scrap and salvage drone ranges and the additional scrap
ratio per room. Placement, early-game and difficulty rules can change
the totals. Ranges are null for authored boards.

`Derelicts.Configure(ship, "Half Light", 428, HullIntegrity.Poor, true)`
changes the name, age, hull and quarantine status. Omit arguments to leave
fields unchanged. The changes reload with the same galaxy and ship ID.
Use [ShipGeneration.UseClass](generation.md) before boarding for a native
design and class. See [docking](rooms-and-doors.md) for airlock selection.
