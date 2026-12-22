using HarmonyLib;

namespace DuskersAPI
{
    public static class Takeover
    {
        public static GameEvent<TakeoverCheck> Opened { get; } = new GameEvent<TakeoverCheck>("takeover.opened");
        public static GameEvent<TakeoverRequest> Confirming { get; } = new GameEvent<TakeoverRequest>("takeover.confirm");
        public static GameEvent<DungeonInfo> Cancelled { get; } = new GameEvent<DungeonInfo>("takeover.cancelled");
        public static GameEvent<ShipTransfer> Transferred { get; } = new GameEvent<ShipTransfer>("takeover.transferred");
        public static ShipTransfer Last { get; private set; }
        private static TakeoverRequest pending;
        private static bool checking;
        private static ActionResult approval;
        internal static bool Exiting => pending != null && GlobalSettings.CommandeeringShip;
        public static bool Reviewing => World.IsLoaded && GameplayManager.Instance != null &&
            GameplayManager.Instance.WindowState == GameWindowStates.ShowShipSwap;

        public static TakeoverCheck Inspect()
        {
            if (!World.IsLoaded || !Cargo.Available || DungeonManager.Instance.IsExiting ||
                Cargo.Player.CurrentDockedDungeon == null || EnemyManager.Instance == null) return null;
            return new TakeoverCheck(Cargo.Player.CurrentDockedDungeon);
        }

        public static ActionResult Review() => GameActions.Run("takeover.review", null, () =>
        {
            var report = Inspect();
            if (report == null || pending != null || CommandeerUI.Instance == null || GameplayManager.Instance == null ||
                MissionControl.IsPaused || BoardingShip.Instance.IsRedockingShip || !GlobalSettings.MissionStarted)
                return World.Blocked("Wait for an active, docked mission.");
            if (!report.Eligible) return World.Blocked(report.Reason);
            if (!Reviewing) GameplayManager.Instance.ShowShipSwapWindow();
            return Reviewing ? ActionResult.Success : World.Blocked("Could not open the takeover window.");
        });

        public static ActionResult Cancel() => GameActions.Run("takeover.cancel", null, () =>
        {
            if (!Reviewing || pending != null) return World.Blocked("No pending confirmation.");
            AccessTools.Method(typeof(CommandeerUI), "CancelButtonPressed").Invoke(CommandeerUI.Instance, null);
            return ActionResult.Success;
        });

        public static ActionResult Confirm() => GameActions.Run("takeover.confirm", null, () =>
        {
            if (!Reviewing || checking || pending != null || !Api.Supports("takeover"))
                return World.Blocked("Review takeover first.");
            approval = null;
            AccessTools.Method(typeof(CommandeerUI), "CommandeerButtonPressed").Invoke(CommandeerUI.Instance, null);
            return approval ?? World.Blocked("The game did not process the confirmation.");
        });

        internal static bool Approve()
        {
            if (checking || pending != null) return false;
            checking = true;
            try
            {
                var report = Inspect();
                if (report == null || !report.Eligible || BoardingShip.Instance.IsRedockingShip)
                {
                    approval = World.Blocked(report?.Reason ?? "Takeover no longer available.");
                    return false;
                }
                var request = new TakeoverRequest(report);
                Confirming.Raise(request);
                if (!request.IsCancelled)
                {
                    // The native command mutates both holds before it processes exit.
                    var exit = new ExitRequest(MissionControl.Preview());
                    MissionControl.ExitRequested.Raise(exit);
                    if (exit.IsCancelled) request.Cancel(exit.Reason);
                }
                if (request.IsCancelled)
                {
                    approval = ActionResult.Reject(request.Reason, ActionStatus.Cancelled);
                    ConsoleWindow3.SendConsoleResponse(request.Reason, ConsoleMessageType.Warning);
                    return false;
                }
                var now = Inspect();
                if (!Reviewing || now == null || now.Ship != report.Ship || !now.Eligible)
                {
                    approval = World.Blocked("Takeover conditions changed.");
                    return false;
                }
                pending = request;
                approval = ActionResult.Success;
                return true;
            }
            finally { checking = false; }
        }

        internal static void Complete(LocalPlayer player)
        {
            var request = pending;
            pending = null;
            if (request == null || player.MyShip == null || request.Check.Ship.InternalId != player.MyShip.InternalId) return;
            var equipment = Equipment.Current?.TransferShip(request.Current.ShipId, player.MyShip.InternalId,
                player.MyShip.ShipUpgradeSlots) ?? World.Blocked("Equipment unavailable.");
            Last = new ShipTransfer(request.Current, equipment);
            Transferred.Raise(Last);
        }

        internal static void Clear()
        {
            Last = null;
            pending = null;
            approval = null;
        }

        internal static void Unload()
        {
            if (MissionControl.Last?.Outcome != MissionOutcome.Commandeered) pending = null;
        }
    }

    [HarmonyPatch(typeof(CommandeerUI), "Show")]
    internal static class TakeoverReviewPatch
    {
        private static void Postfix()
        {
            if (Takeover.Opened.Count != 0) Takeover.Opened.Raise(Takeover.Inspect());
        }
    }

    [HarmonyPatch(typeof(CommandeerUI), "CommandeerButtonPressed")]
    internal static class TakeoverButtonPatch
    {
        private static bool Prefix() => Takeover.Approve();
    }

    [HarmonyPatch(typeof(CommandeerUI), "CancelButtonPressed")]
    internal static class TakeoverCancelPatch
    {
        private static void Postfix() => Takeover.Cancelled.Raise(Cargo.Player?.CurrentDockedDungeon);
    }
}
