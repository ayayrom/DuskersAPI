using System;
using HarmonyLib;

namespace DuskersAPI
{
    public static partial class Campaign
    {
        private static bool evaluating;
        private static GalaxyMapManager leaving;

        /// <summary>Evaluate campaign rules now, in addition to the automatic map and travel checks.</summary>
        public static ActionResult Evaluate() => GameActions.Run("campaign.evaluate", null, () =>
        {
            if (!Cargo.Available || evaluating || Outcome != CampaignOutcome.Active)
                return World.Blocked("No active campaign to evaluate.");
            CheckOutcome(true);
            return ActionResult.Success;
        });

        internal static void CheckOutcome(bool explicitCheck = false, bool defeated = false)
        {
            if (!defeated && !explicitCheck && Evaluating.Count == 0) return;
            if (evaluating || !Cargo.Available || Outcome != CampaignOutcome.Active) return;
            evaluating = true;
            try
            {
                var decision = new CampaignDecision();
                if (defeated) decision.Conclude(CampaignOutcome.Defeat, "Game over.");
                else Evaluating.Raise(decision);
                if (decision.Outcome == CampaignOutcome.Active) return;
                UniverseSaveFile.BeginBatch();
                try
                {
                    UniverseSaveFile.Save("PLAYER", "DAPI_END", decision.Reason);
                    UniverseSaveFile.Save("PLAYER", "DAPI_OUTCOME", (int)decision.Outcome);
                }
                finally { UniverseSaveFile.EndBatch(); }
                GlobalSettings.SubmitBestDaysSurvived(decision.Days);
                Ended.Raise(decision);
            }
            finally { evaluating = false; }
        }

        private static bool Resettable(GalaxyMapManager map) => map != null && map == GalaxyMapManager.Instance &&
            map != leaving && !Travel.IsMoving && !World.IsLoaded && Cargo.Available && !evaluating &&
            Mode == GameModeEnum.Normal && map.CurrentMapState == GalaxyMapState.Dungeons &&
            GalaxyProcessor.universeMapManager != null;

        /// <summary>Start a fresh seeded universe from the main menu. Never replaces an existing universe.</summary>
        public static ActionResult StartSeeded(int seed) => GameActions.Run("campaign.start", seed, () =>
        {
            if (seed == -1) return ActionResult.Reject("The game reserves -1 for a random seed.");
            if (MainMenu.Instance == null || MenuPanelUI.Instance == null || UniverseSaveFile.Instance == null ||
                Mode != GameModeEnum.Normal || UniverseSaveFile.Get("UNIVERSE_SEED", -1) != -1)
                return World.Blocked("Start from a fresh normal profile. Use a universe reset for an existing run.");
            GalaxyMapManager.PreserveData = false;
            UniverseSaveFile.Save("UNIVERSE_SEED", seed);
            UniverseSaveFile.Save(SeededKey, true);
            MainMenu.LaunchGameFinal();
            return ActionResult.Success;
        });

        /// <summary>Back up the profile, then use the game's reset and scene reload paths.</summary>
        public static ActionResult Reset(CampaignReset scope, int? seed = null) =>
            GameActions.Run("campaign.reset", scope, () =>
            {
                if (!Enum.IsDefined(typeof(CampaignReset), scope) || seed == -1 ||
                    seed.HasValue && scope != CampaignReset.Universe)
                    return ActionResult.Reject("Only a universe reset accepts a replay seed other than -1.");
                var map = GalaxyMapManager.Instance;
                if (!Resettable(map)) return World.Blocked("Stop at a ship in normal mode on the system map.");
                var request = new ResetRequest(scope, seed);
                Resetting.Raise(request);
                if (request.IsCancelled) return ActionResult.Reject(request.Reason, ActionStatus.Cancelled);
                if (!Resettable(map)) return World.Stale();
                request.Backup = ModdedRun.Backup();
                leaving = map;
                try
                {
                    ResetStarted.Raise(request);
                    if (scope == CampaignReset.Player) AccessTools.Method(typeof(GalaxyMapManager), "PauseMenuReset").Invoke(map, null);
                    else if (scope == CampaignReset.Galaxy)
                    {
                        string layout = GalaxySaveFile.Get("DATA", "");
                        AccessTools.Method(typeof(GalaxyMapManager), "GalaxyReset").Invoke(map, null);
                        if (!string.IsNullOrEmpty(layout)) GalaxySaveFile.Save("DATA", layout);
                        GalaxyMapManager.PreserveData = true;
                        AccessTools.Method(typeof(GalaxyMapManager), "PauseMessageResetPressed").Invoke(map, new object[] { false });
                    }
                    else
                    {
                        // Use the new-run path. Reloading GalaxyMapScene directly leaves stale
                        // galaxy nodes pointing to deleted ship lists.
                        int replay = seed ?? UniverseSeed;
                        bool deterministic = seed.HasValue || Seeded;
                        GlobalSettings.SubmitBestDaysSurvived(DaysAlive);
                        map.enabled = false;
                        GalaxyProcessor.universeMapManager.Clear();
                        GalaxyProcessor.universeMapManager = null;
                        MainMenu.Reset();
                        GalaxyMapManager.PreserveData = false;
                        UniverseSaveFile.Save("UNIVERSE_SEED", replay);
                        if (deterministic) UniverseSaveFile.Save(SeededKey, true);
                        GlobalSettings.RetrySameInitialState = false;
                        GlobalSettings.IsGamePaused = false;
                        GlobalSettings.FirstTimeIn = true;
                        GameplayManager.ResetGameState();
                        UnityEngine.SceneManagement.SceneManager.LoadScene("UniverseSceneProcessor");
                    }
                }
                catch
                {
                    if (map != null) map.enabled = true;
                    leaving = null;
                    throw;
                }
                return ActionResult.Success;
            });

        internal static void Ready(bool started)
        {
            leaving = null;
            var player = Cargo.Player;
            if (player == null) return;
            Takeover.Complete(player);
            Challenges.OnMap();
            if (started) Started.Raise(player);
            MapReady.Raise(player);
            CheckOutcome();
        }
    }

    [HarmonyPatch(typeof(GalaxyMapManager), "Start")]
    internal static class CampaignMapPatch
    {
        private static void Prefix(GalaxyMapManager __instance, out bool __state) =>
            __state = (bool)AccessTools.Field(typeof(GalaxyMapManager), "_loadInitialUpgrades").GetValue(__instance);
        private static void Postfix(bool __state) => Campaign.Ready(__state);
    }

    [HarmonyPatch(typeof(LocalPlayer), "AddDaysTraveled")]
    internal static class SurvivalPatch
    {
        private static void Prefix(LocalPlayer __instance, out int __state) => __state = __instance.DaysAlive;
        private static void Postfix(LocalPlayer __instance, int __state)
        {
            if (Cargo.Player != __instance || __instance.DaysAlive == __state) return;
            Campaign.DaysChanged.Raise(new Change<int>(__state, __instance.DaysAlive));
            Campaign.CheckOutcome();
        }
    }

    [HarmonyPatch(typeof(GalaxyProcessor), "UnlockNextInfestationType")]
    internal static class ThreatPatch
    {
        private static void Prefix(out int __state) => __state = GalaxyProcessor.GetHighestUnlockedInfectionType();
        private static void Postfix(int __state)
        {
            int after = GalaxyProcessor.GetHighestUnlockedInfectionType();
            if (after != __state) Campaign.ThreatChanged.Raise(new Change<int>(__state, after));
        }
    }

    [HarmonyPatch(typeof(Drone), "MarkUpgradeAsFound")]
    internal static class DiscoveryPatch
    {
        private static void Prefix(DroneUpgradeType __0, out bool __state) => __state = Campaign.Knows(__0);
        private static void Postfix(DroneUpgradeType __0, bool __state)
        {
            if (!__state && Campaign.Knows(__0)) Campaign.Discovered.Raise(__0);
        }
    }
}
