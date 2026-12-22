using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DuskersAPI
{
    public enum CampaignOutcome { Active, Victory, Defeat }
    public enum CampaignReset { Player, Galaxy, Universe }

    public sealed class CampaignDecision
    {
        public CampaignOutcome Outcome { get; private set; }
        public string Reason { get; private set; }
        public int Days { get; } = Campaign.DaysAlive;
        public bool Conclude(CampaignOutcome outcome, string reason)
        {
            if (Outcome != CampaignOutcome.Active || string.IsNullOrEmpty(reason) ||
                outcome != CampaignOutcome.Victory && outcome != CampaignOutcome.Defeat) return false;
            Outcome = outcome;
            Reason = reason;
            return true;
        }
    }

    public sealed class ResetRequest : Cancellable
    {
        public CampaignReset Scope { get; }
        public int? Seed { get; }
        public string Backup { get; internal set; }
        internal ResetRequest(CampaignReset scope, int? seed) { Scope = scope; Seed = seed; }
    }

    public static partial class Campaign
    {
        public static GameEvent<LocalPlayer> Started { get; } = new GameEvent<LocalPlayer>("campaign.started");
        public static GameEvent<LocalPlayer> MapReady { get; } = new GameEvent<LocalPlayer>("campaign.map");
        public static GameEvent<Change<int>> DaysChanged { get; } = new GameEvent<Change<int>>("campaign.days");
        public static GameEvent<Change<int>> ThreatChanged { get; } = new GameEvent<Change<int>>("campaign.threat");
        public static GameEvent<DroneUpgradeType> Discovered { get; } = new GameEvent<DroneUpgradeType>("campaign.discovery");
        public static GameEvent<CampaignDecision> Evaluating { get; } = new GameEvent<CampaignDecision>("campaign.evaluate");
        public static GameEvent<CampaignDecision> Ended { get; } = new GameEvent<CampaignDecision>("campaign.ended");
        public static GameEvent<ResetRequest> Resetting { get; } = new GameEvent<ResetRequest>("campaign.reset");
        public static GameEvent<ResetRequest> ResetStarted { get; } = new GameEvent<ResetRequest>("campaign.reset-started");

        public static GameModeEnum Mode => GlobalSettings.gameMode;
        public static int DaysAlive => Cargo.Player?.DaysAlive ?? 0;
        public static int BestDays => GlobalSettings.BestDaysSurvived;
        public static int UniverseDays => Id == null ? 0 : GlobalSettings.UniverseDaysSurvived;
        public static int UniverseSeed => Id == null ? -1 : UniverseSaveFile.Get("UNIVERSE_SEED", -1);
        public static int GalaxySeed => !Cargo.Available ? -1 : GalaxySaveFile.Get("GALAXY_SEED", -1);
        public static int ThreatLevel => Id == null ? 0 : GalaxyProcessor.GetHighestUnlockedInfectionType();
        public static DifficultyPreset Difficulty => DifficultyPreset.Current;
        public static CampaignOutcome Outcome => Id == null ? CampaignOutcome.Active :
            (CampaignOutcome)UniverseSaveFile.Get("PLAYER", "DAPI_OUTCOME", 0);
        public static string EndReason => Id == null ? "" : UniverseSaveFile.Get("PLAYER", "DAPI_END", "");

        public static DroneUpgradeType[] KnownUpgrades
        {
            get
            {
                var types = new List<DroneUpgradeType>();
                if (GlobalSettings.DiscoveredUpgrades != null) types.AddRange(GlobalSettings.DiscoveredUpgrades);
                if (GlobalSettings.DiscoveredUpgrades_Exploring != null)
                    foreach (var type in GlobalSettings.DiscoveredUpgrades_Exploring)
                        if (!types.Contains(type)) types.Add(type);
                return types.ToArray();
            }
        }

        public static bool Knows(DroneUpgradeType type) => GlobalSettings.DiscoveredUpgrades?.Contains(type) == true ||
            GlobalSettings.DiscoveredUpgrades_Exploring?.Contains(type) == true;

        public static ActionResult Discover(DroneUpgradeType type) => GameActions.Run("campaign.discover", type, () =>
        {
            if (!Cargo.Available || !DroneAbilities.Available(type)) return World.Blocked("No campaign or upgrade.");
            Drone.MarkUpgradeAsFound(type);
            return Knows(type) ? ActionResult.Success : World.Blocked("Could not discover the upgrade.");
        });

        public static ActionResult IncreaseThreat() => GameActions.Run("campaign.threat", null, () =>
        {
            if (!Cargo.Available || ThreatLevel >= 4) return World.Blocked("No higher infestation tier available.");
            int before = ThreatLevel;
            GalaxyProcessor.UnlockNextInfestationType();
            return ThreatLevel > before ? ActionResult.Success : World.Blocked("No new infestation unlocked.");
        });
    }
}
