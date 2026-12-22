using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DuskersAPI
{
    /// <summary>A scene-local, click-through label and optional texture. Repositioned in LateUpdate.</summary>
    public sealed class ScreenMarker : IDisposable
    {
        private static readonly List<ScreenMarker> live = new List<ScreenMarker>();
        private readonly GameObject root;
        private readonly RectTransform panel;
        private readonly Func<Vector2?> project;
        private readonly IDisposable lease;

        public Text Label { get; }
        public RawImage Icon { get; }
        public Vector2 Offset { get; set; }
        public bool IsCurrent => root != null && !disposed;
        public bool Visible => IsCurrent && panel.gameObject.activeInHierarchy;
        public Vector2 Position { get; private set; }
        private bool disposed;

        internal ScreenMarker(ModContext mod, Func<Vector2?> project, string label, Texture icon)
        {
            if (mod == null || project == null) throw new ArgumentNullException();
            mod.Check();
            this.project = project;
            root = new GameObject(mod.Id + " marker", typeof(RectTransform), typeof(Canvas));
            try
            {
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 70;
                panel = Child(root.transform, "Position", 0, 0);
                Icon = Child(panel, "Icon", 20, 20).gameObject.AddComponent<RawImage>();
                Icon.raycastTarget = false;
                Icon.texture = icon;
                Icon.enabled = icon != null;
                Label = Child(panel, "Label", 240, 36).gameObject.AddComponent<Text>();
                Label.rectTransform.pivot = new Vector2(0, 0.5f);
                Label.rectTransform.anchoredPosition = new Vector2(13, 0);
                Label.raycastTarget = false;
                Label.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                Label.fontSize = 15;
                Label.supportRichText = false;
                Label.alignment = TextAnchor.MiddleLeft;
                Label.text = label ?? "";
                panel.gameObject.SetActive(false);
                lease = mod.OnDispose(Release);
                live.Add(this);
            }
            catch
            {
                Object.Destroy(root);
                throw;
            }
        }

        internal static RectTransform Child(Transform parent, string name, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        private void Release()
        {
            disposed = true;
            live.Remove(this);
            if (root != null) Object.Destroy(root);
        }

        public void Dispose() => lease.Dispose();

        internal static void Update()
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var marker = live[i];
                if (!marker.IsCurrent || marker.panel == null) { marker.Dispose(); continue; }
                var point = marker.project();
                var panel = marker.panel;
                if (panel.gameObject.activeSelf != point.HasValue) panel.gameObject.SetActive(point.HasValue);
                if (!point.HasValue) continue;
                marker.Position = point.Value + marker.Offset;
                panel.anchoredPosition = new Vector2(marker.Position.x, -marker.Position.y);
            }
        }
    }

    public static partial class Maps
    {
        public static ScreenMarker Mark(ModContext mod, object location, string label, Texture icon = null)
        {
            if (location == null || View == GalaxyMapState.None ||
                !(location is UniverseNode) && !(location is StarSystemInfo) && !(location is DungeonInfo))
                throw new ArgumentException("Select a galaxy, star system or a location on the map.");
            return new ScreenMarker(mod, () =>
                MapCanvas.Instance.Project(location, out var point) ? (Vector2?)point : null, label, icon);
        }
    }
}
