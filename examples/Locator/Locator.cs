using BepInEx;
using DuskersAPI;

[BepInPlugin("example.locator", "Locator", "1.0.0")]
[BepInDependency(DuskersAPI.Plugin.PluginId, "1.0.0")]
public sealed class Locator : BaseUnityPlugin
{
    private ModContext mod;

    private void Awake()
    {
        mod = Mods.Register(this, description: "Show drone locations with whereis.");
        mod.Command("whereis", "Show drone locations", "whereis 1 2", ShowLocations,
            mission => mission.HasStarted && !mission.IsExiting);
    }

    private static void ShowLocations(CommandContext command)
    {
        if (!command.CheckArgumentCount(0, 0) || !command.TryGetDrones(out var drones)) return;
        foreach (var drone in drones)
            command.Reply(drone.Name + " " + (drone.RoomLabel ?? "in transit"));
    }

    private void OnDestroy() => mod?.Dispose();
}
