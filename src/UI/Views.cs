using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public static class Views
    {
        private static DroneManager Fleet => World.IsLoaded ? DroneManager.Instance : null;
        private static DroneHandle tracking;
        private static Vector2 offset;
        private static CameraMode? previous;
        public static GameEvent<Change<CameraMode>> Changed { get; } = new GameEvent<Change<CameraMode>>("view.changed");
        public static CameraMode? Mode => World.IsLoaded ? (CameraMode?)GlobalSettings.cameraMode : null;
        public static Camera Active => Fleet?.ActiveCamera;
        public static Camera Schematic => Fleet?.SchematicCamera;
        public static Camera DroneCamera => Fleet?.DroneCamera;
        public static Camera Hud => Fleet?.HUDCamera;
        public static DroneHandle Tracking => tracking?.IsCurrent == true ? tracking : null;
        public static SchematicViewShipPanel ShipPanel => World.IsLoaded ? SchematicViewShipPanel.Instance : null;
        public static SchematicViewDronePanel[] DronePanels => World.IsLoaded && SchematicViewCanvas.Instance != null &&
            SchematicViewCanvas.Instance.dronePanels != null ? (SchematicViewDronePanel[])SchematicViewCanvas.Instance.dronePanels.Clone()
            : new SchematicViewDronePanel[0];

        public static ActionResult Switch(CameraMode mode, DroneHandle drone = null) => GameActions.Run("view.switch", drone, () =>
        {
            if (Fleet == null || GameplayManager.Instance == null || DungeonManager.Instance.IsExiting ||
                !GlobalSettings.MissionStarted || GlobalSettings.GameIsOver)
                return World.Blocked("No active mission camera.");
            if (mode != CameraMode.Drone && mode != CameraMode.Schematic) return ActionResult.Reject("Choose drone or schematic.");
            if (drone != null)
            {
                var result = drone.Select();
                if (!result.Succeeded) return result;
            }
            if (mode == CameraMode.Drone && Fleet.CurrentDrone == null) return World.Blocked("No selected drone.");
            if (Mode != mode) Fleet.switchCameraView();
            return Mode == mode ? ActionResult.Success : World.Blocked("Camera change refused.");
        });

        /// <summary>Place the schematic at a world position. Zoom is the half-height in world units.</summary>
        public static ActionResult Pan(Vector2 center, float? zoom = null) => GameActions.Run("view.pan", null, () =>
        {
            if (Schematic == null) return World.Blocked("No schematic camera.");
            if (!World.Finite(center.x) || !World.Finite(center.y) || zoom.HasValue && !(zoom >= 1 && zoom <= 500))
                return ActionResult.Reject("Supply a finite center and zoom from 1 to 500.");
            tracking = null;
            Center(center);
            if (zoom.HasValue) Schematic.orthographicSize = zoom.Value;
            return ActionResult.Success;
        });

        public static ActionResult Track(DroneHandle drone, Vector2? displacement = null) => GameActions.Run("view.track", drone, () =>
        {
            if (Schematic == null || drone != null && !drone.IsCurrent) return World.Stale();
            var delta = displacement ?? Vector2.zero;
            if (!World.Finite(delta.x) || !World.Finite(delta.y)) return ActionResult.Reject("Use a finite offset.");
            tracking = drone;
            offset = delta;
            if (drone != null) Center((Vector2)drone.Position + delta);
            return ActionResult.Success;
        });

        private static void Center(Vector2 point)
        {
            var t = Schematic.transform;
            t.position = new Vector3(point.x, point.y, t.position.z);
        }

        /// <summary>Convert a world point to top-left screen pixels on the active display.</summary>
        public static bool Project(Vector3 world, out Vector2 pixels)
        {
            pixels = Vector2.zero;
            var camera = Active;
            if (camera == null || !camera.gameObject.activeInHierarchy || !World.Finite(world.x) ||
                !World.Finite(world.y) || !World.Finite(world.z)) return false;
            var point = camera.WorldToViewportPoint(world);
            if (point.z < 0 || !World.Finite(point.x) || !World.Finite(point.y)) return false;
            pixels = new Vector2(point.x * Screen.width, (1 - point.y) * Screen.height);
            return true;
        }

        public static ActionResult SetQuality(DroneManager.QualityEnum quality) => GameActions.Run("view.quality", null, () =>
        {
            if (Fleet == null || Fleet.CurrentDrone?.DVP == null) return World.Blocked("No drone view.");
            if (!Enum.IsDefined(typeof(DroneManager.QualityEnum), quality)) return ActionResult.Reject("Unknown quality.");
            if (Fleet.currentQuality != quality) Resize(Fleet, quality);
            return ActionResult.Success;
        });

        private static void Resize(DroneManager manager, DroneManager.QualityEnum quality)
        {
            // SetQuality rents new targets but CleanUpBeforeClose only returns the most recent set.
            var targets = new[] { "lightRT", "colorRT", "depthRT", "pixelRT", "staticRT" };
            var old = Array.ConvertAll(targets, key =>
                AccessTools.Field(typeof(DroneManager), key)?.GetValue(manager) as RenderTexture);
            manager.SetQuality(quality);
            var pending = new Dictionary<RenderTexture, RenderTexture>();
            for (int i = 0; i < old.Length; i++)
            {
                if (old[i] == null) continue;
                var current = AccessTools.Field(typeof(DroneManager), targets[i]).GetValue(manager) as RenderTexture;
                if (current != null && current != old[i]) pending[old[i]] = current;
            }
            if (pending.Count == 0) return;
            // The native refresh skips disabled filters. Rebind their masks before recycling.
            foreach (var filter in Filters<CameraEdgeDetectionAndColorEffect>())
            {
                Rebind(ref filter.lightMaskRT, pending);
                Rebind(ref filter.colorMaskRT, pending);
                Rebind(ref filter.pixelRT, pending);
            }
            foreach (var filter in Filters<CameraColorMaskEffect>()) Rebind(ref filter.lightMaskRT, pending);
            foreach (var filter in Filters<CameraReplacementTest>())
            {
                Rebind(ref filter.lightRT, pending);
                Rebind(ref filter.depthRT, pending);
                Rebind(ref filter.pixelRT, pending);
            }
            foreach (var camera in Resources.FindObjectsOfTypeAll<Camera>())
                if (camera != null && camera.targetTexture != null) pending.Remove(camera.targetTexture);
            foreach (var target in pending.Keys)
                if (target != RenderTexture.active) RenderTexture.ReleaseTemporary(target);
        }

        private static void Rebind(ref RenderTexture target, Dictionary<RenderTexture, RenderTexture> targets)
        {
            if (target != null && targets.TryGetValue(target, out var replacement)) target = replacement;
        }

        public static T[] Filters<T>() where T : Behaviour
        {
            var found = new List<T>();
            var manager = Fleet;
            if (manager == null) return found.ToArray();
            AddFilters(manager.SchematicCamera, found);
            AddFilters(manager.DroneCamera, found);
            AddFilters(manager.HUDCamera, found);
            AddFilters(manager.HUDOverlayCamera, found);
            if (manager.dvpCameras != null)
                foreach (var camera in manager.dvpCameras) AddFilters(camera, found);
            return found.ToArray();
        }

        private static void AddFilters<T>(Camera camera, List<T> list) where T : Behaviour
        {
            if (camera == null) return;
            foreach (var filter in camera.GetComponentsInChildren<T>(true))
                if (filter != null && !list.Contains(filter)) list.Add(filter);
        }

        public static ActionResult Effects(float distortion, float noise) => GameActions.Run("view.effects", null, () =>
        {
            if (Fleet == null) return World.Blocked("No mission cameras.");
            if (!(distortion >= 0 && distortion <= 1 && noise >= 0 && noise <= 1))
                return ActionResult.Reject("Set distortion and noise between zero and one.");
            int changed = 0;
            foreach (var filter in Filters<CameraDistortionScroller>()) { filter.DistortionStrength = distortion; changed++; }
            foreach (var filter in Filters<CameraDistortion>()) { filter.NoiseStrength = distortion; changed++; }
            foreach (var filter in Filters<CameraDigitalNoise>()) { filter.sensitivity = noise; changed++; }
            var hud = HUDCameraController.Instance;
            if (hud != null && hud.StaticShader != null) { hud.StaticShader.StrengthFactor = noise; changed++; }
            return changed == 0 ? World.Blocked("No matching effects on these cameras.") : ActionResult.Success;
        });

        internal static void Load() { previous = Mode; }
        internal static void Observe()
        {
            var current = Mode;
            var old = previous;
            previous = current;
            if (current.HasValue && old.HasValue && current != old)
                Changed.Raise(new Change<CameraMode>(old.Value, current.Value));
        }

        internal static void Update()
        {
            if (!World.IsLoaded) return;
            Observe();
            if (tracking != null)
            {
                if (tracking.IsCurrent && Schematic != null) Center((Vector2)tracking.Position + offset);
                else tracking = null;
            }
            VideoFeed.Update();
        }

        internal static void Unload()
        {
            previous = null;
            tracking = null;
            VideoFeed.Clear();
        }
    }

    [HarmonyPatch(typeof(DroneManager), "UpdateCameraView")]
    internal static class ViewPatch
    {
        private static void Postfix() => Views.Observe();
    }

    public sealed partial class DroneHandle
    {
        public DroneViewProcessor Vision => Native.DVP;

        public ActionResult SetVision(bool stale, int lifetime = 1, int lights = 40, float brightness = 1) =>
            Act("drone.vision", drone =>
            {
                var view = drone.DVP;
                if (view == null || view.cameraGroup == null) return World.Blocked("Drone has no vision processor.");
                if (lifetime < 1 || lifetime > 600 || lights < 1 || lights > 256 || !(brightness >= 0 && brightness <= 4))
                    return ActionResult.Reject("Use 1 to 600 seconds, 1 to 256 lights and brightness from 0 to 4.");
                view.staleData = stale;
                view.staleDataLifetimeSeconds = lifetime;
                view.staleDataMaxLights = lights;
                view.colorCameraBrightness = brightness;
                // Update publishes the per-drone settings. BringOnline also reseeds game randomness.
                if (DroneManager.Instance.CurrentDrone == drone) view.Update();
                return ActionResult.Success;
            });

        public ActionResult SetLight(Color color, float intensity, float range) => Act("drone.light", drone =>
        {
            var light = drone.spotlight;
            if (light == null) return World.Blocked("No spotlight.");
            if (!(intensity >= 0 && intensity <= 100 && range >= 0 && range <= 1000) ||
                !World.Finite(color.r) || !World.Finite(color.g) || !World.Finite(color.b))
                return ActionResult.Reject("Use a finite color, intensity up to 100 and range up to 1000.");
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            return ActionResult.Success;
        });
    }
}
