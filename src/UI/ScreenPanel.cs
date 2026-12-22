using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DuskersAPI
{
    /// <summary>Colors, font and pixel scale for a mod surface. Does not edit game preferences.</summary>
    public sealed class PanelStyle
    {
        public Color Background { get; }
        public Color Foreground { get; }
        public int Size { get; }
        public float Scale { get; }
        public Font Font { get; }
        public static PanelStyle Default { get; } = new PanelStyle(new Color(0.03f, 0.07f, 0.09f, 0.94f),
            new Color(0.7f, 1, 0.86f));
        public static PanelStyle HighContrast { get; } = new PanelStyle(Color.black, Color.white, 19, 1.25f);

        public PanelStyle(Color background, Color foreground, int size = 15, float scale = 1, Font font = null)
        {
            if (!(scale >= 0.5f && scale <= 4f) || size < 8 || size > 96)
                throw new ArgumentException("Choose a font size of 8 to 96 and a scale from 0.5 to 4.");
            Background = background;
            Foreground = foreground;
            Size = size;
            Scale = scale;
            Font = font;
        }
    }

    /// <summary>Non-interactive, scene-local Unity UI. Screen rectangles use top-left coordinates.</summary>
    public sealed class ScreenPanel : IDisposable
    {
        private static readonly List<ScreenPanel> live = new List<ScreenPanel>();
        private readonly GameObject root;
        private readonly IDisposable lease;
        private readonly InputLayer layers;
        private readonly Rect? hover;
        private readonly float expires;
        private readonly RectTransform area;
        private PanelStyle style;
        private string textId, fallback;
        private int revision;
        private Rect bounds;
        public Text Label { get; }
        public Image Background { get; }
        public bool IsCurrent => root != null && area != null && !disposed;
        public bool Visible => IsCurrent && area.gameObject.activeInHierarchy;
        public bool Enabled { get; set; } = true;
        public CameraMode? View { get; set; }
        private bool disposed;
        public Rect Bounds
        {
            get => bounds;
            set
            {
                if (!(value.width > 12 && value.height > 8 && value.width <= 16384 && value.height <= 16384 &&
                    Mathf.Abs(value.x) < float.MaxValue && Mathf.Abs(value.y) < float.MaxValue))
                    throw new ArgumentException("Supply finite bounds with space for text.");
                bounds = value;
                area.anchoredPosition = new Vector2(value.x, -value.y);
                area.sizeDelta = value.size;
                Label.rectTransform.sizeDelta = new Vector2(value.width - 12, value.height - 8);
            }
        }

        public PanelStyle Style
        {
            get => style;
            set
            {
                style = value ?? PanelStyle.Default;
                Background.color = style.Background;
                Label.font = style.Font != null ? style.Font : Resources.GetBuiltinResource<Font>("Arial.ttf");
                Label.fontSize = style.Size;
                Label.color = style.Foreground;
                area.localScale = new Vector3(style.Scale, style.Scale, 1);
            }
        }

        public string Text
        {
            get => Label.text;
            set { textId = null; Label.text = value ?? ""; }
        }

        public void Translate(string id, string missing = null)
        {
            if (!ContentId.IsValid(id)) throw new ArgumentException("Supply a namespaced translation ID.");
            textId = id;
            fallback = missing;
            revision = Localization.Revision;
            Label.text = Localization.Text(id, missing);
        }

        internal ScreenPanel(ModContext owner, InputLayer layers, Rect rect, string text, PanelStyle style, Rect? hover, float timeout)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            owner.Check();
            if (!Api.IsReady) throw new InvalidOperationException("Create panels after startup.");
            this.hover = hover;
            this.layers = layers;
            expires = timeout <= 0 ? 0 : Time.realtimeSinceStartup + timeout;
            root = new GameObject(owner.Id + " panel", typeof(RectTransform), typeof(Canvas));
            try
            {
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = timeout > 0 || hover.HasValue ? 86 : 72;
                area = ScreenMarker.Child(root.transform, "Panel", rect.width, rect.height);
                area.pivot = new Vector2(0, 1);
                Background = area.gameObject.AddComponent<Image>();
                Background.raycastTarget = false;
                Label = ScreenMarker.Child(area, "Body", 0, 0).gameObject.AddComponent<Text>();
                Label.rectTransform.pivot = new Vector2(0, 1);
                Label.rectTransform.anchoredPosition = new Vector2(6, -4);
                Label.alignment = TextAnchor.MiddleLeft;
                Label.supportRichText = false;
                Label.raycastTarget = false;
                Bounds = rect;
                Style = style;
                Text = text;
                area.gameObject.SetActive(false);
                lease = owner.OnDispose(Release);
                live.Add(this);
            }
            catch
            {
                Object.Destroy(root);
                throw;
            }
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
            if (live.Count == 0) return;
            var focus = Controls.Focus;
            var pointer = Input.mousePosition;
            var point = new Vector2(pointer.x, Screen.height - pointer.y);
            float noticeY = 10;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var panel = live[i];
                if (!panel.IsCurrent || panel.expires > 0 && Time.realtimeSinceStartup >= panel.expires)
                {
                    panel.Dispose();
                    continue;
                }
                bool show = panel.Enabled && (panel.layers == InputLayer.None || (panel.layers & focus) != 0) &&
                    (!panel.View.HasValue || panel.View == Views.Mode) &&
                    (!panel.hover.HasValue || panel.hover.Value.Contains(point));
                if (show && panel.expires > 0)
                {
                    var rect = panel.bounds;
                    show = noticeY + rect.height * panel.style.Scale <= Screen.height || noticeY == 10;
                    if (rect.y != noticeY)
                    {
                        rect.y = noticeY;
                        panel.Bounds = rect;
                    }
                    noticeY += rect.height * panel.style.Scale + 4;
                }
                if (show && panel.textId != null && panel.revision != Localization.Revision)
                    panel.Translate(panel.textId, panel.fallback);
                if (panel.area.gameObject.activeSelf != show) panel.area.gameObject.SetActive(show);
            }
        }
    }

    public static partial class Screens
    {
        public static ScreenPanel Panel(ModContext owner, InputLayer layers, Rect bounds, string text, PanelStyle style = null)
            => new ScreenPanel(owner, layers, bounds, text, style, null, 0);

        public static ScreenPanel Tooltip(ModContext owner, InputLayer layers, Rect trigger, Rect bounds, string text,
            PanelStyle style = null) => new ScreenPanel(owner, layers, bounds, text, style, trigger, 0);

        public static ScreenPanel Notify(ModContext owner, string text, float seconds = 4, PanelStyle style = null)
        {
            if (!(seconds > 0 && seconds <= 600)) throw new ArgumentOutOfRangeException(nameof(seconds));
            float width = Mathf.Min(420, Mathf.Max(150, Screen.width / (style?.Scale ?? 1f) - 20));
            return new ScreenPanel(owner, InputLayer.None, new Rect(10, 10, width, 62), text, style, null, seconds);
        }
    }
}
