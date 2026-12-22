using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    /// <summary>In-game manual pages. Each entry is removed with the mod that registered it.</summary>
    public static class HelpTopics
    {
        private const string Key = "DuskersAPI.Manual";
        private static readonly SortedList<string, HelpManualMenuItem> topics =
            new SortedList<string, HelpManualMenuItem>(StringComparer.OrdinalIgnoreCase);
        private static HelpManualMenu root;

        public static IDisposable Add(ModContext owner, string name, string body, bool command = false)
        {
            if (owner == null || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(body))
                throw new ArgumentException("Supply an owner, topic name and help text.");
            owner.Check();
            topics.Add(name, new HelpManualMenuItem(name, body, command));
            Refresh(root);
            return owner.OnDispose(() =>
            {
                topics.Remove(name);
                Refresh(root);
            });
        }

        internal static void Refresh(HelpManualMenu menu)
        {
            if (menu == null) return;
            root = menu;
            if (topics.Count == 0) { menu.MenuItems.Remove(Key); return; }
            var section = new HelpManualMenu("Mods");
            foreach (var pair in topics) section.MenuItems.Add(pair.Key, pair.Value);
            menu.MenuItems[Key] = new HelpManualMenuItem(section);
        }
    }

    [HarmonyPatch(typeof(HelpManualMenuHelper), "GetFirstMenu")]
    internal static class ManualPatch
    {
        private static void Postfix(HelpManualMenu __result) => HelpTopics.Refresh(__result);
    }

    public static class Hints
    {
        private sealed class Tip : BaseMessageHint
        {
            internal Tip(string text, float seconds, Color? color)
                : base(text, null, seconds, color.HasValue, color ?? Color.white) { }
        }

        public static GameEvent<IHint> Started { get; } = new GameEvent<IHint>("hint.started");
        public static IHint Current => GameThread.IsCurrent ? HintManager.currentHint : null;
        public static bool IsCustom(IHint hint) => hint is Tip;
        public static bool Enabled => GameThread.IsCurrent && GameSaveFile.Instance != null && !GameSaveFile.Get("HNT_DISABLE", false);

        public static ActionResult Show(string text, float seconds = 5f, Color? color = null) =>
            GameActions.Run("hint.show", text, () =>
            {
                if (string.IsNullOrEmpty(text) || !(seconds > 0 && seconds <= 600))
                    return ActionResult.Reject("Supply a message and duration up to ten minutes.");
                if (HintManager.HintPanelGameObject == null || Current is Tip || !Enabled || Training.Active)
                    return World.Blocked("Hints disabled, busy or reserved for training.");
                HintManager.PushHint(new Tip(text, seconds, color), false, false);
                return ActionResult.Success;
            });

        public static IDisposable On<T>(ModContext owner, GameEvent<T> source, Func<T, string> message,
            float seconds = 5f, Color? color = null)
        {
            if (source == null || message == null) throw new ArgumentException("Supply an event and a message builder.");
            return source.Subscribe(owner, e =>
            {
                string text = message(e);
                if (!string.IsNullOrEmpty(text)) Show(text, seconds, color);
            });
        }

        public static void Dismiss()
        {
            GameThread.Require();
            HintManager.HintCanceled(typeof(Tip));
        }
    }

    [HarmonyPatch(typeof(HintManager), "StartHint")]
    internal static class HintStartPatch
    {
        private static void Postfix(IHint __0)
        {
            if (__0 != null && HintManager.currentHint == __0) Hints.Started.Raise(__0);
        }
    }
}
