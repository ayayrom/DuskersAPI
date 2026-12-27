# Save data for your mod

## Remember how often the player used a command

Put this in [ShipNotes → Run](starters.md#how-to-use-the-examples).
Enter `shipnotes` twice in a fresh mission. The second reply should say
`Uses this mission: 2`. Restart the mission and try again. The count
starts over.

```csharp
var store = mod.Storage(SaveScope.Mission);
int.TryParse(store.Read("calls"), out int calls);
calls++;
store.Write("calls", calls.ToString());
command.Reply("Uses this mission: " + calls);
```

## Pick how long the value should last

| I need to remember… | Scope | When to open it |
| --- | --- | --- |
| A setting across campaigns and modes | `SaveScope.Profile` | In `Setup` or later. |
| A quest or drone in this universe | `SaveScope.Campaign` | Once `Campaign.Id` is available. Training has no campaign. |
| A counter for this boarding attempt | `SaveScope.Mission` | From mission load until unload. This store lives in memory. |

Try changing `Mission` to `Profile` and update the reply text. The count
now survives a game restart. Keys belong to the plugin ID, so two mods can
both use `calls`. Keep the ID stable between releases.

Open storage on Unity's main thread. For a cached store, check `IsCurrent`
before using it again. Reads and writes on expired handles throw. Save
mission data you want to keep before unloading.

A new universe receives its own campaign ID even if it reuses a seed.
When [moving a campaign](modded-runs.md#restore-a-backup), keep that ID
and the `ModData` folder together so the campaign can find its records.

## Change a record format

Suppose version 1 wrote `12` and version 2 needs `12 kg`. Use the following
in `Run` to read either format. For a new key, the example writes `0 kg`.

```csharp
var store = mod.Storage(SaveScope.Profile);
var cargo = store.Read("cargo", 2, (oldVersion, text) => text + " kg");
if (cargo == null) store.Write("cargo", "0 kg", 2);
command.Reply(store.Read("cargo", 2));
```

The callback runs once per version step. Only the final result is saved.
A failed migration leaves the old record intact. An older plugin cannot
read or overwrite a newer format.

## Storage limits and recovery

- Each key holds up to 4 MiB of UTF-8 text. A missing key returns `null`.
  An empty string stays empty. Use `store.Remove("cargo")` to forget it.
- After an interrupted write, the API tries the last valid copy or a
  complete pending file. If all copies are corrupt, restore the whole profile.
  The filenames encode the mod, scope and key.
- On Windows, if a file lock blocks a replacement, the API waits 25, 50
  and 75 ms before successive retries. A persistent failure still throws.
  Handle the error before reporting success or spending resources.

## Observe native saves

To log where Duskers wrote a file, add this to `Setup` and play through
a normal save. Look for the file type and path in `BepInEx/LogOutput.log`.

```csharp
Action<SaveEvent> logSave = save => Logger.LogInfo(save.Kind + " " + save.Path);
Campaign.Saved += logSave;
mod.OnDispose(() => Campaign.Saved -= logSave);
```

`Campaign.Loaded` and `Campaign.Saved` report successful game, universe
and galaxy file operations on the thread that performed them. Creating
a file can trigger both. Avoid saving again in the callback. Nested
notifications are suppressed. Mod records save independently.

[Storage methods](reference/profiles.md#modstorage) · [Custom items](equipment.md) · [Guide index](README.md)
