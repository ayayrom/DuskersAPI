using System;
using DuskersAPI;
using UnityEngine;

public sealed partial class Probe
{
    private DroneHandle operatorDrone;
    private int switches, lost, online, signalWarnings;
    private int viewPilot;
    private SchematicLine routeLine, border, warningBorder;
    private ScreenMarker droneMarker;
    private ScreenPanel droneHud, shipHud;
    private void StartViews()
    {
        Check(Api.Supports("views"), "view patches");
        Views.Changed.Subscribe(mod, e => switches++);
        operatorDrone = World.FindDrone(1);
        var drone = operatorDrone;
        Log("view " + Views.Mode + " drone " + drone?.Name + " camera " + Views.Active?.name +
            " filters " + Views.Filters<CameraDistortionScroller>().Length + " noise " +
            Views.Filters<CameraDigitalNoise>().Length + " DVP " + drone?.Vision?.dvpName + " quality " + DroneManager.Instance.currentQuality);
        Ok(Views.Switch(CameraMode.Drone, drone), "drone view");
        Ok(Views.Switch(CameraMode.Schematic), "schematic");
        Check(Views.Active == Views.Schematic && Views.ShipPanel != null && Views.DronePanels.Length >= 2, "native HUD");
        Check(!Views.Pan(Vector2.zero, float.NaN).Succeeded, "zoom bounds");
        Ok(Views.Pan(drone.Position, 15), "pan");
        Ok(Views.Track(drone, Vector2.right), "follow");
        var room = Array.Find(World.Rooms, r => !r.IsBoardingVessel && r.IsCurrent);
        Check(room != null && drone.Room != null, "overlay targets");
        Log("room " + room.Label + " drone room " + drone.Room.Label);
        routeLine = Schematic.Route(mod, new[] { drone.Position, room.Center }, Color.green);
        border = Schematic.Outline(mod, drone.Room, Color.white);
        warningBorder = Schematic.Outline(mod, room, Color.red, RoomHazard.Irradiated | RoomHazard.Flooding);
        if (!room.IsContaminated) Ok(room.Radiate("view probe"), "hazard overlay");
        droneMarker = Schematic.Mark(mod, drone, "Pilot", Texture2D.whiteTexture);
        var box = new Rect(20, 60, 180, 36);
        droneHud = Screens.Panel(mod, InputLayer.Mission, box, "Drone");
        droneHud.View = CameraMode.Drone;
        shipHud = Screens.Panel(mod, InputLayer.Mission, box, "Ship");
        shipHud.View = CameraMode.Schematic;
        Log("schematic " + Views.Active.name + " ship " + VideoFeed.Ship?.State + " drone " + drone.Video.State);
    }

    private void CheckViews()
    {
        var drone = operatorDrone;
        Log("overlays " + border.Visible + " route " + routeLine.Visible + " hazard " + warningBorder.Visible +
            " icon " + droneMarker.Visible + " HUD " + shipHud.Visible + " layer " + Controls.Focus);
        Check(border.Visible && routeLine.Visible && warningBorder.Visible && droneMarker.Visible && shipHud.Visible &&
            !droneHud.Visible && border.Count == 5 && border.Point(0) == border.Point(4), "schematic overlays");
        Check(Views.Tracking == drone && Views.Schematic.orthographicSize == 15 &&
            Vector2.Distance(Views.Schematic.transform.position, (Vector2)drone.Position + Vector2.right) < 0.05f &&
            Views.Project(drone.Position, out var point), "view tracking and projection");
        Ok(Views.Track(null), "release tracking");
        Ok(Views.Switch(CameraMode.Drone), "return to drone");
        Check(switches >= 2, "camera events");
        Log("drone light " + (drone.Native.spotlight != null) + " group " + drone.Vision?.cameraGroup?.name +
            " effects " + Views.Filters<CameraDistortion>().Length + " static " + (HUDCameraController.Instance?.StaticShader != null));
        Ok(drone.SetLight(Color.yellow, 1.3f, 18f), "drone light");
        Ok(drone.SetVision(true, 4, 16, 0.8f), "stale vision");
        Log("vision " + drone.Vision.staleData + " time " + DroneManager.Instance.StaleDataLifetimeSeconds +
            " light " + drone.Native.spotlight.color);
        Check(drone.Vision.staleData && DroneManager.Instance.StaleDataLifetimeSeconds == 4 &&
            drone.Native.spotlight.color == Color.yellow, "native vision settings");
        Ok(Views.Effects(0.2f, 0.4f), "effects");
        foreach (var filter in Views.Filters<CameraDistortionScroller>()) Check(filter.DistortionStrength == 0.2f, "distortion");
        var overlay = DroneManager.Instance.HUDOverlayCamera;
        foreach (var quality in new[] { DroneManager.QualityEnum.Low, DroneManager.QualityEnum.Medium, DroneManager.QualityEnum.Low })
        {
            Ok(Views.SetQuality(quality), "quality");
            Check(DroneManager.Instance.currentQuality == quality && overlay.targetTexture != null &&
                overlay.targetTexture.width == (quality == DroneManager.QualityEnum.Low ? 1024 : 2048), "render quality");
        }
        var target = overlay.targetTexture;
        Ok(Views.SetQuality(DroneManager.QualityEnum.Low), "same quality");
        Check(overlay.targetTexture == target, "reallocated unchanged render target");
        VideoFeed.Changed.Subscribe(mod, feed =>
        {
            Log("signal " + feed.State + " drone " + feed.Drone?.Number);
            switch (feed.State)
            {
                case SignalState.Warning: signalWarnings++; break;
                case SignalState.Lost: lost++; break;
                case SignalState.Online: online++; break;
            }
        });
        Ok(drone.Video.Schedule(0.45f, 1.25f, 0.35f), "delayed outage");
    }

    private void CheckLoss()
    {
        Check(!border.Visible && !routeLine.Visible && !warningBorder.Visible && !droneMarker.Visible && !shipHud.Visible &&
            droneHud.Visible, "overlays switched");
        Check(operatorDrone.Native.VideoSignalLost && signalWarnings == 1 && lost == 1 &&
            GameplayManager.Instance.videoSignalMissingObject.activeSelf, "lost drone signal");
        Log("visible signal loss");
    }

    private void CheckSignalReturn()
    {
        Check(!operatorDrone.Native.VideoSignalLost && !GameplayManager.Instance.videoSignalMissingObject.activeSelf &&
            online == 1 && !operatorDrone.Video.Scheduled, "drone recovery");
        Ok(Views.Switch(CameraMode.Schematic), "ship view");
        Ok(VideoFeed.Ship.Schedule(0, 5), "ship outage");
        Check(VideoFeed.Ship.State == SignalState.Lost, "lost ship signal");
        Ok(VideoFeed.Ship.Restore(), "ship restore");
        Check(online == 2 && lost == 2, "ship recovery events");
        Log("views, signal timers and recovery passed");
        viewPilot = operatorDrone.PersistentId;
        Ok(operatorDrone.Video.Schedule(0, 1000), "outage during extraction");
        var result = MissionControl.Extract();
        if (!result.Succeeded) Ok(MissionControl.Extract(), "extract in outage");
    }

    private void VerifyViewUnload()
    {
        var pilot = Array.Find(Fleet.Members, item => item.InternalID == viewPilot);
        Check(pilot != null && !((IHasVideoThatCanFail)pilot).VideoSignalLost, "scripted outage persisted");
        Check(!operatorDrone.IsCurrent && Views.Tracking == null && !border.IsCurrent && !droneMarker.IsCurrent &&
            !shipHud.IsCurrent, "view teardown");
        Log("outage restored before campaign sync and overlays released");
    }
}
