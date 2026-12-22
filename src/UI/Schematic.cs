using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DuskersAPI
{
    /// <summary>Scene-owned route or room boundary in world coordinates.</summary>
    public sealed class SchematicLine : IDisposable
    {
        private static readonly List<SchematicLine> live = new List<SchematicLine>();
        private readonly GameObject root;
        private readonly Image[] segments;
        private readonly Vector3[] points;
        private readonly RoomHandle room;
        private readonly string mission;
        private readonly IDisposable lease;
        private readonly float width;
        private bool disposed;
        public Color Color { get; set; }
        public RoomHazard When { get; set; }
        public bool IsCurrent => !disposed && root != null && mission == Mission.Id && (room == null || room.IsCurrent);
        public bool Visible => IsCurrent && root.activeInHierarchy;
        public int Count => points.Length;

        internal SchematicLine(ModContext owner, Vector3[] path, RoomHandle room, Color color, float width)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            owner.Check();
            if (!World.IsLoaded || room != null && !room.IsCurrent) throw new InvalidOperationException("No live target.");
            if (!(width > 0 && width <= 100) || path == null || path.Length < 2 || path.Length > 512 ||
                Array.Exists(path, point => !Valid(point))) throw new ArgumentException("Use a positive width and 2 to 512 finite points.");
            mission = Mission.Id;
            this.width = width;
            this.room = room;
            points = (Vector3[])path.Clone();
            Color = color;
            segments = new Image[path.Length - 1];
            root = new GameObject(owner.Id + " schematic", typeof(RectTransform), typeof(Canvas));
            try
            {
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 65;
                for (int i = 0; i < segments.Length; i++)
                {
                    var rect = ScreenMarker.Child(root.transform, "Segment", 0, width);
                    rect.pivot = new Vector2(0, 0.5f);
                    var image = segments[i] = rect.gameObject.AddComponent<Image>();
                    image.raycastTarget = false;
                }
                root.SetActive(false);
                lease = owner.OnDispose(Release);
                live.Add(this);
            }
            catch
            {
                Object.Destroy(root);
                throw;
            }
        }

        private static bool Valid(Vector3 p) => World.Finite(p.x) && World.Finite(p.y) && World.Finite(p.z);

        public void MovePoint(int index, Vector3 world)
        {
            if (!IsCurrent || room != null) throw new InvalidOperationException("Edit a live route.");
            if (!Valid(world)) throw new ArgumentException("Supply a finite position.");
            points[index] = world;
        }

        public Vector3 Point(int index) => points[index];

        private bool Project()
        {
            if (room != null)
            {
                if (When != RoomHazard.None && (room.HazardsNow & When) == 0) return false;
                var bounds = room.Bounds;
                var lo = bounds.min;
                var hi = bounds.max;
                float z = bounds.center.z;
                points[0] = points[4] = new Vector3(lo.x, lo.y, z);
                points[1] = new Vector3(hi.x, lo.y, z);
                points[2] = new Vector3(hi.x, hi.y, z);
                points[3] = new Vector3(lo.x, hi.y, z);
            }
            if (!Views.Project(points[0], out var previous)) return false;
            for (int i = 0; i < segments.Length; i++)
            {
                if (!Views.Project(points[i + 1], out var end)) return false;
                var image = segments[i];
                if (image == null) return false;
                var delta = end - previous;
                var rect = image.rectTransform;
                image.color = Color;
                rect.anchoredPosition = new Vector2(previous.x, -previous.y);
                rect.sizeDelta = new Vector2(delta.magnitude, width);
                rect.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-delta.y, delta.x) * Mathf.Rad2Deg);
                previous = end;
            }
            return true;
        }

        internal static void Update()
        {
            if (live.Count == 0) return;
            bool active = Schematic.Visible;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var line = live[i];
                if (!line.IsCurrent) { line.Dispose(); continue; }
                bool show = active && line.Project();
                if (show != line.root.activeSelf) line.root.SetActive(show);
            }
        }

        private void Release()
        {
            disposed = true;
            live.Remove(this);
            if (root != null) Object.Destroy(root);
        }
        public void Dispose() => lease.Dispose();
    }

    public static class Schematic
    {
        public static bool Visible => Views.Mode == CameraMode.Schematic && Views.Schematic != null &&
            Views.Schematic.gameObject.activeInHierarchy && VideoFeed.Ship?.State != SignalState.Lost;

        public static ScreenMarker Mark(ModContext owner, Vector3 location, string label, Texture icon = null)
        {
            if (!World.IsLoaded) throw new InvalidOperationException("Create a schematic marker during a mission.");
            string mission = Mission.Id;
            return new ScreenMarker(owner, () => mission == Mission.Id && Visible && Views.Project(location, out var point) ?
                (Vector2?)point : null, label, icon);
        }

        public static ScreenMarker Mark(ModContext owner, DroneHandle drone, string label, Texture icon = null)
        {
            if (drone?.IsCurrent != true) throw new ArgumentException("Choose a live drone.");
            return new ScreenMarker(owner, () => drone.IsCurrent && Visible && Views.Project(drone.Position, out var point) ?
                (Vector2?)point : null, label, icon);
        }

        public static SchematicLine Route(ModContext owner, Vector3[] points, Color color, float width = 2) =>
            new SchematicLine(owner, points, null, color, width);

        /// <summary>Combine hazard flags to draw while any match. None means always.</summary>
        public static SchematicLine Outline(ModContext owner, RoomHandle room, Color color,
            RoomHazard when = RoomHazard.None, float width = 2)
        {
            if (room?.IsCurrent != true) throw new ArgumentException("Choose a live room.");
            return new SchematicLine(owner, new Vector3[5], room, color, width) { When = when };
        }
    }
}
