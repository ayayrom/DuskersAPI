# Fleet notes, flight history and travel

Use `Fleet.Members` on the campaign map. An `IDrone.InternalID` and a
mission `DroneHandle.PersistentId` identify the same drone across scenes.
Names and selection numbers can change. The game uses its own drone note
field for a display name. The API stores free text in the campaign profile.

```csharp
Fleet.SetNote(id, "Leave the spare sensor on this drone");
string note = Fleet.Note(id);
FlightRecord[] flights = Fleet.History(id);
```

Null or empty text clears the note. Subscribe to `Fleet.NoteChanged` and
`Fleet.Recorded`. On a live drone, use `Note`, `SetNote`, `History`,
`DaysDisabled` and `MissionSeconds`. `Fleet.History()` returns all records
in chronological order, including mission restarts. Filter by `Kind` and
`Outcome` before counting successes. The journal starts when the API loads
the campaign. A failed journal read preserves the stored record.

## Travel

- `Travel.Routes(systems: false, reachableOnly: true)` lists destinations in
  the current system. Use `systems: true` for star systems. Read `Distance`,
  `Days`, `Fuel`, `Reachable`, `Destination` and `System` on a plan.
- Call `Travel.Visit(ship)` on the local map or `Travel.Jump(system)` on
  the star map. The game can ask for confirmation. A pending confirmation
  returns an unavailable result. `Travel.RequestGate()` opens the game's
  gate flow when docked at a stargate.
- `Travel.Departing` runs before charges. Cancel the plan or adjust its
  `Days` to change both fuel and time. Local travel costs one propulsion
  unit per day. A system jump costs one jump unit per 15 days rounded up
  and recharges propulsion. The link between two visited gates costs no
  fuel or elapsed days. The game still runs its repair step.
- `Departed` means the game accepted the trip. `Arrived` fires after
  movement ends. Read `DaysSpent` and `FuelSpent` on the returned plan.
  `Interrupted` covers cancellations, pending confirmation and abandoned
  transitions. Only arrivals add a travel record.
- `Travel.Recharge()` invokes native propulsion recharge. `Travel.Repair(days)`
  applies the native daily repair process without moving. That process
  restores repairable disabled drones, recharges eligible upgrades and
  clears video loss. `Travel.Repairing` can change its duration or cancel it.

Run the isolated game checks with `--campaign-only --travel` for trips or
`--campaign-only --restore-campaign` for note and history restoration.
