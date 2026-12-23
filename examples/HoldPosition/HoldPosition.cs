using BepInEx;
using DuskersAPI;
using UnityEngine;

[BepInPlugin("example.holdposition", "HoldPosition", "1.0.0")]
[BepInDependency(DuskersAPI.Plugin.PluginId, "1.0.0")]
public sealed class HoldPosition : BaseUnityPlugin
{
    private ModContext mod;

    private void Awake()
    {
        mod = Mods.Register(this, description: "Press Shift+F7 to stop the selected drone.");
        Controls.Bind(mod, "hold", KeyCode.F7, StopDrone, InputLayer.Mission, KeyModifiers.Shift);
    }

    private void StopDrone(Shortcut binding)
    {
        var drone = World.SelectedDrone;
        if (drone == null || Mission.Current?.HasStarted != true)
        {
            Screens.Notify(mod, "Select a deployed drone first.");
            return;
        }
        var result = drone.CancelMovement();
        Screens.Notify(mod, result.Succeeded ? drone.Name + " stopped" : result.Reason);
    }

    private void OnDestroy() => mod?.Dispose();
}
