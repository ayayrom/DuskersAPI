# Saves and plugin management

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Modded runs](../modded-runs.md) · [Save data for your mod](../storage.md)

[`ModdedRun`](#moddedrun) · [`ModProfiles`](#modprofiles) · [`ModInfo`](#modinfo) · [`ModSettings`](#modsettings) · [`ModDiagnostics`](#moddiagnostics) · [`ModStorage`](#modstorage) · [`SaveScope`](#savescope) · [`SaveEvent`](#saveevent)

## ModdedRun

DuskersAPI isolates the game profile automatically when it loads.

```csharp
public static class ModdedRun
{
    // Location of this launch's backup, or null if no backup was needed.
    public static string BackupDirectory { get; }
    public static string[] Backups { get; }
    // Missing plugins or version changes found before opening this profile.
    public static string CompatibilityWarning { get; }
    public static bool IsActive { get; }
    public static string PendingRestore { get; }
    // Null while BepInEx is loading plugins. Available in Start after compatibility checks.
    public static string ProfileDirectory { get; }
    public static string RestoredFrom { get; }
    // The modded launch directory, even during a temporary session.
    public static string RootDirectory { get; }

    // Snapshot the active modded profile. Returns the completed backup directory.
    public static string Backup();
    // Compatibility check for plugins written before automatic activation.
    public static void Enable();
    // Apply a completed backup on the next launch. Pass null to cancel.
    public static void ScheduleRestore(string backupName);
}
```

[ModdedRun.cs](../../src/Saves/ModdedRun.cs) · [ProfileSlot.cs](../../src/Saves/ProfileSlot.cs)

## ModProfiles

Named plugin selections. Changes take effect on restart and leave save profiles independent.

```csharp
public static class ModProfiles
{
    public static bool Available { get; }
    public static string Current { get; }
    public static string[] Installed { get; }
    public static string[] Names { get; }
    // Null loads all discovered plugins. The current selection can differ until restart.
    public static string Selected { get; }
    public static string Warning { get; }

    public static void Capture(string name);
    public static void Delete(string name);
    public static string[] Get(string name);
    public static string[] Resolve(string name);
    // Save explicit plugin IDs. The loader adds hard dependencies from installed manifests.
    public static void Save(string name, IEnumerable<string> pluginIds);
    public static void Select(string name);
}
```

[ModProfiles.cs](../../src/Runtime/ModProfiles.cs)

## ModInfo

A snapshot of a plugin loaded by BepInEx.

```csharp
public sealed class ModInfo
{
    public string Author { get; }
    public string[] Dependencies { get; }
    public string Description { get; }
    public string Id { get; }
    public string[] Issues { get; }
    public int LoadOrder { get; }
    public string Name { get; }
    public bool UsesApi { get; }
    public Version Version { get; }
}
```

[ModDiagnostics.cs](../../src/Runtime/ModDiagnostics.cs)

## ModSettings

Read and edit settings declared by a loaded BepInEx plugin.

```csharp
public static class ModSettings
{
    public static bool Changed(string pluginId);
    public static ConfigEntryBase[] Entries(string pluginId);
    public static ActionResult Set(string pluginId, ConfigEntryBase entry, string value);
}
```

[ModSettings.cs](../../src/Runtime/ModSettings.cs)

## ModDiagnostics

```csharp
public static class ModDiagnostics
{
    public static string[] LoaderErrors { get; }

    public static string[] PatchOwners(MethodBase method);
    // Lists plugins in component order on the loader object.
    public static ModInfo[] Plugins();
    public static string Report();
    // Report shared targets for investigation. Multiple patches can work together.
    public static string[] SharedTargets();
}
```

[ModDiagnostics.cs](../../src/Runtime/ModDiagnostics.cs)

## ModStorage

One loaded plugin's records in a specific profile, campaign or mission.

```csharp
public sealed class ModStorage
{
    public bool IsCurrent { get; }
    public string OwnerId { get; }
    public SaveScope Scope { get; }
    public string ScopeId { get; }

    // Open on the main thread from Start or later. Reopen after a scope change.
    public static ModStorage Open(string pluginId, SaveScope scope);
    // Read UTF-8 text or null when absent. Migrate one version per callback.
    public string Read(string key, int schema = 1, Func<int, string, string> migrate = null);
    public void Remove(string key);
    public void Write(string key, string value, int schema = 1);
}
```

[ModStorage.cs](../../src/Saves/ModStorage.cs)

## SaveScope

```csharp
public enum SaveScope
{
    Profile = 0,
    Campaign = 1,
    Mission = 2,
}
```

[ModStorage.cs](../../src/Saves/ModStorage.cs)

## SaveEvent

```csharp
public sealed class SaveEvent
{
    // GameSaveFile, UniverseSaveFile or GalaxySaveFile.
    public string Kind { get; }
    public string Path { get; }
}
```

[Campaign.cs](../../src/Saves/Campaign.cs)
