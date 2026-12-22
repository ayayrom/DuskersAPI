using System;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed class WindowAction
    {
        public string Label { get; }
        internal readonly Action Handler;
        public WindowAction(string label, Action selected)
        {
            if (string.IsNullOrEmpty(label) || selected == null) throw new ArgumentException("Supply a label and handler.");
            Label = label;
            Handler = selected;
        }
    }

    internal sealed class WindowPage : ModPage
    {
        internal sealed class Data
        {
            internal ModContext Owner;
            internal string Title;
            internal WindowAction[] Actions;
        }

        internal WindowPage(Data data) : base(data) { }

        protected override void Build()
        {
            var data = (Data)MenuData;
            ActiveText = data.Title;
            if (data.Owner.IsDisposed) { Row("Mod unavailable"); return; }
            Page(data.Actions, item => item.Label, item =>
            {
                if (!data.Owner.IsDisposed) data.Owner.Invoke("window.select", GameMenus.Run, item.Handler);
            });
        }
    }

    public sealed class LoadingProgress
    {
        public LoadingUI Native { get; }
        public string Status { get; set; }
        public float Fraction { get; }
        internal LoadingProgress(LoadingUI native, string text, float fraction)
        { Native = native; Status = text; Fraction = fraction; }
    }

    public static partial class Screens
    {
        public static GameEvent<BootScreen> Booting { get; } = new GameEvent<BootScreen>("screen.boot");
        public static GameEvent<BootScreen> BootFinished { get; } = new GameEvent<BootScreen>("screen.booted");
        public static GameEvent<LoadingProgress> Loading { get; } = new GameEvent<LoadingProgress>("screen.loading");
        public static BootScreen Boot { get; internal set; }
        public static float FractionLoaded { get; internal set; }
        public static BoardingConfigUi BoardingPanel => GameThread.IsCurrent ? BoardingConfigUi.Instance : null;
        public static TradeUI TradingPanel => GameThread.IsCurrent ? TradeUI.Instance : null;
        public static ModificationUI InventoryPanel => GameThread.IsCurrent ? ModificationUI.Instance : null;
        public static DroneSwapUi2 SwapPanel => GameThread.IsCurrent ? DroneSwapUi2.Instance : null;
        internal static bool Modal => GameMenus.Current is WindowPage;

        internal static void ObserveBoot(BootScreen boot)
        {
            if (boot == null || Boot == boot || !Api.IsReady) return;
            Boot = boot;
            Booting.Raise(boot);
        }

        public static ActionResult SkipBoot() => GameActions.Run("screen.skip-boot", null, () =>
        {
            var boot = Boot;
            if (boot == null || !boot.gameObject.activeInHierarchy || MainMenu.Instance != null)
                return World.Blocked("No active boot sequence.");
            AccessTools.Method(typeof(BootScreen), "PostScreen").Invoke(boot, null);
            return ActionResult.Success;
        });

        public static ActionResult Window(ModContext owner, string title, params WindowAction[] actions) =>
            GameActions.Run("screen.window", title, () =>
            {
                if (owner == null || owner.IsDisposed || string.IsNullOrEmpty(title) ||
                    actions == null || actions.Length == 0 || Array.Exists(actions, item => item == null))
                    return ActionResult.Reject("Supply a mod, title and selectable actions.");
                if (GameMenus.Current == null || Dialogs.Visible) return World.Blocked("Open a game menu first.");
                MenuPanelUI.Instance.Clear();
                new WindowPage(new WindowPage.Data { Owner = owner, Title = title, Actions = (WindowAction[])actions.Clone() });
                return ActionResult.Success;
            });

        public static ActionResult Inventory(bool open) => GameActions.Run("screen.inventory", open, () =>
        {
            var map = GalaxyMapManager.Instance;
            if (map == null || InventoryPanel == null || Travel.IsMoving || Dialogs.Visible)
                return World.Blocked("Open inventory at rest on the map.");
            if (InventoryPanel.IsShowing == open) return ActionResult.Success;
            if (open)
            {
                if (Controls.Focus != InputLayer.Map) return World.Blocked("Another panel has focus.");
                AccessTools.Method(typeof(GalaxyMapManager), "ModificationsButtonPressed").Invoke(map, null);
            }
            else AccessTools.Method(typeof(ModificationUI), "Close").Invoke(InventoryPanel, null);
            return InventoryPanel.IsShowing == open ? ActionResult.Success : World.Blocked("Inventory refused the change.");
        });

        public static ActionResult Status(string text, ConsoleMessageType type = ConsoleMessageType.Info) =>
            GameActions.Run("screen.status", text, () =>
            {
                if (!World.IsLoaded || SystemMessageManager.Instance == null) return World.Blocked("No mission status display.");
                if (string.IsNullOrEmpty(text) || !Enum.IsDefined(typeof(ConsoleMessageType), type))
                    return ActionResult.Reject("Use a message and a known severity.");
                SystemMessageManager.ShowSystemMessage(text, type);
                return ActionResult.Success;
            });
    }

    [HarmonyPatch(typeof(BootScreen), "Start")]
    internal static class BootPatch
    {
        private static void Postfix(BootScreen __instance) => Screens.ObserveBoot(__instance);
    }

    [HarmonyPatch(typeof(BootScreen), "PostScreen")]
    internal static class BootEndPatch
    {
        private static void Prefix(BootScreen __instance)
        {
            Screens.Boot = null;
            Screens.BootFinished.Raise(__instance);
        }
    }

    [HarmonyPatch(typeof(LoadingUI), "SetValue")]
    internal static class ProgressPatch
    {
        private static void Postfix(LoadingUI __instance, float __0)
        {
            Screens.FractionLoaded = Mathf.Clamp01(__0);
            if (Screens.Loading.Count == 0) return;
            string text = __instance.statusLabel.text;
            var progress = new LoadingProgress(__instance, text, Screens.FractionLoaded);
            Screens.Loading.Raise(progress);
            if (text != progress.Status) __instance.statusLabel.text = progress.Status ?? "";
        }
    }

    [HarmonyPatch(typeof(LoadingUI), "SetStatusText")]
    internal static class LoadingTextPatch
    {
        private static void Prefix(LoadingUI __instance, ref string __0)
        {
            if (Screens.Loading.Count == 0) return;
            var progress = new LoadingProgress(__instance, __0, Screens.FractionLoaded);
            Screens.Loading.Raise(progress);
            __0 = progress.Status ?? "";
        }
    }
}
