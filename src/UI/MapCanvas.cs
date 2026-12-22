using UnityEngine;

namespace DuskersAPI
{
    /// <summary>Draw IMGUI icons and labels during Maps.Drawing, using top-left screen coordinates.</summary>
    public sealed class MapCanvas
    {
        internal static readonly MapCanvas Instance = new MapCanvas();
        private MapCanvas() { }
        public GalaxyMapState View => Maps.View;

        public bool Project(object location, out Vector2 screen)
        {
            screen = Vector2.zero;
            var map = GalaxyMapManager.Instance;
            if (map == null || map.mainCamera == null) return false;
            GameObject visual;
            if (location is UniverseNode galaxy && View == GalaxyMapState.Universe) visual = galaxy.gameObject;
            else if (location is StarSystemInfo system && View == GalaxyMapState.StarSystems && Maps.Contains(system) &&
                system.galaxyNode != null) visual = system.galaxyNode.gameObject;
            else if (location is DungeonInfo ship && View == GalaxyMapState.Dungeons && Maps.Contains(ship))
            {
                var node = map.GetNodeFromDungeonInfo(ship);
                visual = node == null ? null : node.gameObject;
            }
            else return false;
            if (visual == null || !visual.activeInHierarchy) return false;
            var projected = map.mainCamera.WorldToScreenPoint(visual.transform.position);
            if (projected.z <= 0) return false;
            screen = new Vector2(projected.x, Screen.height - projected.y);
            return true;
        }

        public bool Pin(object location, string label, Color tint, Texture icon = null)
        {
            if (!Project(location, out var point)) return false;
            Color prior = GUI.color;
            try
            {
                GUI.color = tint;
                if (icon != null) GUI.DrawTexture(new Rect(point.x - 10, point.y - 32, 20, 20), icon, ScaleMode.ScaleToFit);
                if (!string.IsNullOrEmpty(label)) GUI.Label(new Rect(point.x + 12, point.y - 16, 200, 30), label);
            }
            finally { GUI.color = prior; }
            return true;
        }
    }

    public sealed partial class Plugin
    {
        private void OnGUI()
        {
            if (!Api.IsReady || !ModdedRun.IsActive || Event.current.type != EventType.Repaint) return;
            if (Maps.Drawing.Count > 0 && Maps.View != GalaxyMapState.None) Maps.Drawing.Raise(MapCanvas.Instance);
        }
    }
}
