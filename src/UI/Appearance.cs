using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DuskersAPI
{
    public sealed partial class AssetScope
    {
        // Preserve the original value when a lower layer is removed first. An intervening
        // game change takes precedence over restoration of a stale mod value.
        private sealed class Property<T, V> where T : Object
        {
            private sealed class Entry
            {
                internal T Target;
                internal V Before, Value;
            }

            private readonly List<Entry> entries = new List<Entry>();
            private readonly Func<T, V> get;
            private readonly Action<T, V> set;

            internal Property(Func<T, V> read, Action<T, V> write) { get = read; set = write; }

            internal void Apply(AssetScope scope, T target, V value)
            {
                var entry = new Entry { Target = target, Before = get(target), Value = value };
                set(target, value);
                entries.Add(entry);
                scope.releases.Add(() => Remove(entry));
            }

            private void Remove(Entry entry)
            {
                int index = entries.IndexOf(entry);
                entries.RemoveAt(index);
                if (entry.Target == null) return;
                var equality = EqualityComparer<V>.Default;
                for (int i = index; i < entries.Count; i++)
                {
                    var next = entries[i];
                    if (next.Target != entry.Target) continue;
                    if (equality.Equals(next.Before, entry.Value)) next.Before = entry.Before;
                    return;
                }
                if (equality.Equals(get(entry.Target), entry.Value)) set(entry.Target, entry.Before);
            }
        }

        private static readonly Property<Material, Texture> skin =
            new Property<Material, Texture>(m => m.mainTexture, (m, t) => m.mainTexture = t);
        private static readonly Property<Graphic, Color> tint =
            new Property<Graphic, Color>(g => g.color, (g, c) => g.color = c);
        private static readonly Property<Text, int> size =
            new Property<Text, int>(t => t.fontSize, (t, i) => t.fontSize = i);
        private static readonly Property<Text, Font> font =
            new Property<Text, Font>(t => t.font, (t, f) => t.font = f);

        /// <summary>Replace the healthy drone image. Native disabled, stunned and destroyed visuals take priority.</summary>
        public void Skin(DroneHandle drone, Texture texture, CameraMode? view = null)
        {
            Check();
            if (drone?.IsCurrent != true || texture == null ||
                view.HasValue && view != CameraMode.Drone && view != CameraMode.Schematic)
                throw new ArgumentException("Choose a live drone, texture and optional view.");
            var materials = new List<Material>();
            foreach (var field in view == CameraMode.Drone ? new[] { "startMtl" } :
                view == CameraMode.Schematic ? new[] { "startMtlSV" } : new[] { "startMtl", "startMtlSV" })
            {
                var material = AccessTools.Field(typeof(Drone), field)?.GetValue(drone.Native) as Material;
                if (material == null || !material.HasProperty("_MainTex"))
                    throw new InvalidOperationException("Drone skin unavailable for this view.");
                if (!materials.Contains(material)) materials.Add(material);
            }
            foreach (var material in materials) skin.Apply(this, material, texture);
        }

        /// <summary>Style UI text under one panel and optionally tint its background. Leaves layout untouched.</summary>
        public int Theme(GameObject panel, PanelStyle style, Graphic background = null)
        {
            Check();
            if (panel == null || style == null) throw new ArgumentNullException();
            var labels = panel.GetComponentsInChildren<Text>(true);
            foreach (var label in labels)
            {
                if (style.Font != null) font.Apply(this, label, style.Font);
                tint.Apply(this, label, style.Foreground);
                size.Apply(this, label, style.Size);
            }
            if (background != null) tint.Apply(this, background, style.Background);
            return labels.Length;
        }
    }
}
