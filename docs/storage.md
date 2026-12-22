# Mod storage

Open storage from `Start` or later on Unity’s main thread. Use your
BepInEx plugin GUID. Two plugins can use the same key independently.

```csharp
var settings = ModStorage.Open("example.salvage", SaveScope.Profile);
var units = settings.Read("units") ?? "metric";
settings.Write("units", "metric");

if (Campaign.Id != null)
{
    var run = ModStorage.Open("example.salvage", SaveScope.Campaign);
    run.Write("last-ship", shipName);
}
```

| Scope | Lifetime |
| --- | --- |
| Profile | Persists across campaigns and game modes. |
| Campaign | Persists with one seeded universe. Null campaign ID during training or before generation. |
| Mission | In memory from `Mission.Loaded` until unload. A restart gets an empty store. |

A new campaign gets a new `DUSKERSAPI_CAMPAIGN` ID in the modded
universe save, even if it reuses the seed. Backups include the ID and
the `ModData` records. A restored campaign can find its records again.
Check `store.IsCurrent` before reusing a handle. Reads and writes on
expired handles throw. Save anything needed after mission exit earlier
or use the ID on the final snapshot.

## Change a record format

Use one key per record. Store up to 4 MiB of UTF-8 text per key, for
example a serialized item with a namespaced type ID. Missing keys return
`null`. Empty strings round-trip. Call `Remove(key)` to forget a value.

```csharp
// Version 1 stored the cargo count alone. Version 2 adds the unit.
string cargo = run.Read("cargo", 2, (oldVersion, text) => text + " kg");
run.Write("cargo", "12 kg", 2);
```

The migration runs once per version step. Only the final value is
committed. A failed migration leaves the previous record intact. A newer
schema cannot be read or overwritten by an older writer.

The API checks each disk record before loading it. An interrupted write
can recover from the last valid generation or a complete pending file.
If all committed copies are corrupt, restore a [profile backup](modded-runs.md#restore-a-backup).
Keep backups of the whole folder. File names encode the owner, scope and key.

## Observe native saves

`Campaign.Loaded` and `Campaign.Saved` receive a `SaveEvent` with
`Kind` and `Path` after successful game, universe and galaxy file operations.
They run on the calling thread. Creating a new file can cause both events.
Nested notifications are suppressed. Avoid saving the game in these callbacks.
Mod storage writes commit independently of native saves.
