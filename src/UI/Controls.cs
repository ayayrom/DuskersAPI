using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DuskersAPI
{
    [Flags]
    public enum InputLayer
    {
        None = 0, Boot = 1, Loading = 2, MainMenu = 4, Pause = 8, Options = 16, Menu = 32,
        Map = 64, Mission = 128, Boarding = 256, Trade = 512, Inventory = 1024, Dialog = 2048,
        Text = 4096, Overlay = 8192, Window = 16384,
        Gameplay = Mission | Map, Menus = MainMenu | Pause | Options | Menu
    }

    [Flags]
    public enum KeyModifiers { None = 0, Shift = 1, Control = 2, Alt = 4, Command = 8 }

    public sealed class Shortcut : IDisposable
    {
        internal readonly ModContext Owner;
        internal readonly Action<Shortcut> Callback;
        private IDisposable lease;
        public string Id { get; }
        public KeyCode Key { get; private set; }
        public KeyModifiers Modifiers { get; private set; }
        public InputLayer Layers { get; }
        public int Priority { get; }
        public bool Enabled { get; set; } = true;
        public bool Registered => lease != null;
        public Shortcut[] Conflicts => Controls.Conflicts(this);

        internal Shortcut(ModContext owner, string name, KeyCode key, KeyModifiers modifiers, InputLayer layers,
            int priority, Action<Shortcut> callback)
        {
            Owner = owner;
            Id = owner.ContentIdFor(name);
            Callback = callback;
            Layers = layers;
            Priority = priority;
            Set(key, modifiers);
            lease = owner.OnDispose(() =>
            {
                Controls.Remove(this);
                lease = null;
            });
        }

        private void Set(KeyCode key, KeyModifiers modifiers)
        {
            if (key == KeyCode.None || !Enum.IsDefined(typeof(KeyCode), key) || ((int)modifiers & ~15) != 0)
                throw new ArgumentException("Supply a Unity key or joystick button with valid modifiers.");
            Key = key;
            Modifiers = modifiers;
        }

        public void Rebind(KeyCode key, KeyModifiers modifiers = KeyModifiers.None)
        {
            Owner.Check();
            if (!Registered) throw new ObjectDisposedException(Id);
            Set(key, modifiers);
        }

        public void Dispose() => lease?.Dispose();
    }

    public static class Controls
    {
        private static Shortcut[] bindings = new Shortcut[0];
        private static ModContext capture;
        private static InputLayer last;
        public static Shortcut[] Bindings => (Shortcut[])bindings.Clone();
        public static string CapturedBy => capture?.Id;
        public static GameEvent<Change<InputLayer>> FocusChanged { get; } = new GameEvent<Change<InputLayer>>("input.focus");
        public static InputLayer Focus
        {
            get
            {
                if (!GameThread.IsCurrent || !Api.IsReady) return InputLayer.None;
                if (Dialogs.Visible) return InputLayer.Dialog;
                if (AliasUI.Instance != null && AliasUI.Instance.IsShowing) return InputLayer.Text;
                var selected = EventSystem.current == null ? null : EventSystem.current.currentSelectedGameObject;
                if (selected != null && selected.GetComponent<InputField>()?.isFocused == true) return InputLayer.Text;
                if (Screens.Modal) return InputLayer.Window;
                if (LogUI.Instance != null && LogUI.Instance.IsShowing || ObjectivesUI.Instance != null && ObjectivesUI.Instance.IsShowing ||
                    Manual.IsVisible) return InputLayer.Overlay;
                switch (GameMenus.Kind)
                {
                    case MenuKind.Main: return InputLayer.MainMenu;
                    case MenuKind.Pause: return InputLayer.Pause;
                    case MenuKind.Options: return InputLayer.Options;
                    case MenuKind.Other: return InputLayer.Menu;
                }
                if (TradeUI.Instance != null && TradeUI.Instance.IsShowing) return InputLayer.Trade;
                if (ModificationUI.Instance != null && ModificationUI.Instance.IsShowing ||
                    DroneSwapUi2.Instance != null && DroneSwapUi2.Instance.IsVisible) return InputLayer.Inventory;
                if (BoardingConfigUi.Instance != null && BoardingConfigUi.Instance.IsVisible) return InputLayer.Boarding;
                if (GlobalSettings.ShowingGameOverlayWindow) return InputLayer.Overlay;
                if (World.IsLoaded)
                {
                    if (Terminal.Window != null && Terminal.Window.CommandBeingEntered) return InputLayer.Text;
                    if (GlobalSettings.IsGamePaused) return InputLayer.Pause;
                    return InputLayer.Mission;
                }
                if (GalaxyMapManager.Instance != null) return InputLayer.Map;
                if (LoadingUI.Instance != null && LoadingUI.Instance.gameObject.activeInHierarchy) return InputLayer.Loading;
                return Screens.Boot == null ? InputLayer.None : InputLayer.Boot;
            }
        }

        public static Shortcut Bind(ModContext owner, string name, KeyCode key, Action<Shortcut> pressed,
            InputLayer layers = InputLayer.Gameplay, KeyModifiers modifiers = KeyModifiers.None, int priority = 0)
        {
            if (owner == null || pressed == null || layers == InputLayer.None || ((int)layers & ~32767) != 0)
                throw new ArgumentException("Supply an owner, callback and input layers.");
            owner.Check();
            string id = owner.ContentIdFor(name);
            int index = 0;
            foreach (var binding in bindings)
            {
                if (binding.Id == id) throw new InvalidOperationException("Shortcut already registered.");
                if (binding.Priority >= priority) index++;
            }
            var entry = new Shortcut(owner, name, key, modifiers, layers, priority, pressed);
            var next = new List<Shortcut>(bindings);
            next.Insert(index, entry);
            bindings = next.ToArray();
            return entry;
        }

        internal static void Remove(Shortcut item)
        {
            var next = new List<Shortcut>(bindings);
            next.Remove(item);
            bindings = next.ToArray();
        }

        internal static Shortcut[] Conflicts(Shortcut item) => Array.FindAll(bindings, binding =>
            binding != item && binding.Key == item.Key && binding.Modifiers == item.Modifiers &&
            (binding.Layers & item.Layers) != 0);

        /// <summary>Limit mod shortcuts to one owner until disposal. Native controls keep their normal behavior.</summary>
        public static IDisposable Capture(ModContext owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            owner.Check();
            if (capture != null) throw new InvalidOperationException("Input already captured by " + capture.Id);
            capture = owner;
            return owner.OnDispose(() => capture = null);
        }

        /// <summary>Feed a press from another input device through the same routing as Unity buttons.</summary>
        public static bool Press(KeyCode key, KeyModifiers modifiers = KeyModifiers.None)
        {
            if (!GameThread.IsCurrent || !Api.IsReady || sending) return false;
            var layer = Focus;
            if ((layer & (InputLayer.Menus | InputLayer.Window)) != 0 &&
                modifiers == KeyModifiers.None && GameMenus.Uses(key)) return false;
            foreach (var binding in bindings)
            {
                if (!binding.Registered || !binding.Enabled || binding.Owner.IsDisposed ||
                    capture != null && capture != binding.Owner || (binding.Layers & layer) == 0 ||
                    binding.Key != key || binding.Modifiers != modifiers) continue;
                sending = true;
                try { return binding.Owner.Invoke("input." + binding.Id, binding.Callback, binding); }
                finally { sending = false; }
            }
            return false;
        }

        private static bool sending;
        private static readonly HashSet<KeyCode> down = new HashSet<KeyCode>();
        internal static void Update()
        {
            if (FocusChanged.Count != 0)
            {
                var layer = Focus;
                if (layer != last)
                {
                    var before = last;
                    last = layer;
                    FocusChanged.Raise(new Change<InputLayer>(before, layer));
                }
            }
            if (bindings.Length == 0 || !Input.anyKeyDown) return;
            KeyModifiers modifiers = KeyModifiers.None;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) modifiers |= KeyModifiers.Shift;
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) modifiers |= KeyModifiers.Alt;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) modifiers |= KeyModifiers.Control;
            if (Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand)) modifiers |= KeyModifiers.Command;
            down.Clear();
            foreach (var binding in bindings)
                if (binding.Enabled && binding.Modifiers == modifiers && Input.GetKeyDown(binding.Key) && down.Add(binding.Key))
                    Press(binding.Key, modifiers);
        }
    }
}
