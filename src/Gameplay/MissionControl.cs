using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DuskersAPI
{
    public enum MissionOutcome { Active, Extracted, Commandeered, Defeated, Aborted, Restarted, Interrupted }

    public sealed class ExitRequest : Cancellable
    {
        public MissionSummary Preview { get; }
        internal ExitRequest(MissionSummary preview) { Preview = preview; }
    }

    public static class MissionControl
    {
        internal const float MaxSeconds = 10000000, MaxSpeed = 100;
        private static MissionRecord record;
        private static bool pausedHere, speedChanged;
        private static float initialSpeed;
        internal static bool CallingExit;
        /// <summary>Cancel generation to display a briefing supplied by the host.
        /// When rebuilding an already running mission, call CompleteBriefing instead of displaying another log.</summary>
        public static GameEvent<Cancellable> GeneratingBriefing { get; } = new GameEvent<Cancellable>("mission.briefing");
        public static GameEvent<ExitRequest> ExitRequested { get; } = new GameEvent<ExitRequest>("mission.exit-request");
        public static GameEvent<MissionSummary> Exiting { get; } = new GameEvent<MissionSummary>("mission.exiting");
        public static GameEvent<MissionSummary> Completed { get; } = new GameEvent<MissionSummary>("mission.completed");

        public static MissionSummary Last { get; private set; }
        public static string Scene => SceneManager.GetActiveScene().name;
        public static bool IsPaused => World.IsLoaded && GlobalSettings.IsGamePaused;
        public static float Seconds => World.IsLoaded ? GlobalSettings.MissionTime : 0f;
        public static float Speed => Time.timeScale;

        /// <summary>Preview potential losses and cargo changes without starting an exit.</summary>
        public static MissionSummary Preview() => World.IsLoaded ? record?.Snapshot() : null;

        /// <summary>Finish the opening overlay after skipping log generation. Refuses visible logs and unrelated menus.</summary>
        public static ActionResult CompleteBriefing() => Act("briefing", () =>
        {
            var dungeon = DungeonManager.Instance;
            var gui = DungeonManagerGUI.Instance;
            if (GlobalSettings.MissionStarted || GlobalSettings.GameIsOver || !GlobalSettings.GameStartedFromGalaxyMap ||
                dungeon.hasStarted || gui == null || !GlobalSettings.ShowingGameOverlayWindow ||
                LogUI.Instance == null || LogUI.Instance.IsShowing || Dialogs.Visible ||
                GameplayManager.Instance.WindowState != GameWindowStates.None || !BriefingPatch.Skipped(dungeon))
                return World.Blocked("No suppressed opening briefing.");
            gui.Disable();
            AccessTools.PropertySetter(typeof(DungeonManager), "hasStarted").Invoke(dungeon, new object[] { true });
            GlobalSettings.ShowingGameOverlayWindow = false;
            return ActionResult.Success;
        });

        public static ActionResult Start(bool viaTransporter = false) => Act("start", () =>
        {
            if (GlobalSettings.MissionStarted) return World.Blocked("Mission already started.");
            DungeonManager.Instance.StartMission(viaTransporter);
            return GlobalSettings.MissionStarted ? ActionResult.Success : World.Blocked("Game refused start.");
        });

        public static ActionResult Pause() => Act("pause", () =>
        {
            if (IsPaused && !pausedHere) return World.Blocked("The game already owns the pause.");
            GlobalSettings.IsGamePaused = pausedHere = true;
            return ActionResult.Success;
        });

        public static ActionResult Resume() => Act("resume", () =>
        {
            if (!pausedHere || GlobalSettings.ShowingGameOverlayWindow ||
                GameplayManager.Instance.WindowState != GameWindowStates.None)
                return World.Blocked("Close the native menu or dialog first.");
            ReleasePause();
            return ActionResult.Success;
        });

        public static ActionResult SetTimer(float seconds) => Act("timer", () =>
        {
            if (!World.Finite(seconds) || seconds < 0 || seconds > MaxSeconds)
                return ActionResult.Reject("Use a time between 0 and 10000000 seconds.");
            GlobalSettings.MissionTime = seconds;
            return ActionResult.Success;
        });

        public static ActionResult SetSpeed(float multiplier) => Act("speed", () =>
        {
            if (!World.Finite(multiplier) || multiplier <= 0 || multiplier > MaxSpeed)
                return ActionResult.Reject("Use a positive speed up to 100.");
            if (!speedChanged) initialSpeed = Time.timeScale;
            speedChanged = true;
            Time.timeScale = multiplier;
            return ActionResult.Success;
        });

        /// <summary>Run the game's exit command with warnings and confirmation prompts intact.</summary>
        public static ActionResult Extract() => Act("extract", () =>
        {
            if (IsPaused || BoardingShip.Instance.IsRedockingShip) return World.Blocked("Paused or redocking.");
            var command = new ExecutedCommand(new CommandDefinition("exit", ""), new List<string>(),
                new List<int>(), "exit");
            var request = new ExitRequest(Preview());
            ExitRequested.Raise(request);
            if (request.IsCancelled) return ActionResult.Reject(request.Reason, ActionStatus.Cancelled);
            CallingExit = true;
            try { DungeonManager.Instance.ExecuteCommand(command, false); }
            finally { CallingExit = false; }
            return DungeonManager.Instance.IsExiting ? ActionResult.Success :
                World.Blocked("Exit has not begun. Check native warnings and confirmations.");
        });

        /// <summary>Return to the main menu without requesting salvage.</summary>
        public static ActionResult Abort(string reason = null) => Act("abort", () =>
        {
            End(MissionOutcome.Aborted, reason ?? "Aborted by a plugin.");
            GameplayManager.Instance.GotoMainMenu();
            return ActionResult.Success;
        });

        /// <summary>Reload this mission scene. Existing campaign writes are retained.</summary>
        public static ActionResult Restart() => Act("restart", () =>
        {
            bool campaign = GlobalSettings.GameStartedFromGalaxyMap;
            if (!GlobalSettings.IsTutorial && !campaign) return World.Blocked("No boarding target.");
            string scene = Scene;
            End(MissionOutcome.Restarted, "Restart requested.");
            Mission.MarkClosing();
            if (GlobalSettings.IsTutorial) DungeonManager.DungeonFileAtNextInstatiate = "Data/Designed Ships/Tutorial";
            DroneManager.Instance.CleanUpBeforeClose();
            GameplayManager.ResetPerDungeonState();
            GlobalSettings.GameStartedFromGalaxyMap = campaign;
            GlobalSettings.IsGamePaused = false;
            SceneManager.LoadScene(scene);
            return ActionResult.Success;
        });

        private static ActionResult Act(string name, Func<ActionResult> run) =>
            GameActions.Run("mission." + name, Mission.Id, () => !World.IsLoaded || record == null ||
                record.Finished || GameplayManager.Instance == null || DungeonManager.Instance.IsExiting
                ? World.Blocked("No active mission or mission already ending.") : run());

        internal static void Load()
        {
            record = new MissionRecord();

            // Duskers normally scans for unused assets one second after the briefing
            // closes. Queue the same scan at load time, before the first drone move.
            var dungeon = DungeonManager.Instance;
            var pending = AccessTools.Field(typeof(DungeonManager), "isWaitingToCleanupMemory");
            if (pending?.FieldType == typeof(bool) && (bool)pending.GetValue(dungeon) &&
                Resources.UnloadUnusedAssets() != null)
                pending.SetValue(dungeon, false);
        }

        internal static void Depart(List<Drone> transported, List<ShipUpgradeInGameObject> upgrades, List<Drone> collected)
        {
            if (record == null || record.Finished) return;
            record.Depart(transported, upgrades, collected);
            Enemies.SaveShip();
            record.LockDeparture();
            Exiting.Raise(record.Snapshot());
        }

        internal static void Changes(Dictionary<MissionState.StateDataTypeEnum, List<MissionState.ChangedDataStruct>> changes)
        {
            if (record == null || changes == null) return;
            record.Changes.Clear();
            foreach (var group in changes)
                foreach (var line in group.Value) record.Changes.Add(line.changeDesc);
        }

        internal static void End(MissionOutcome outcome, string reason = "")
        {
            if (record == null || record.Finished) return;
            record.Finished = true;
            Last = record.Snapshot(outcome, reason);
            RestoreTime();
            Fleet.Record(record.Participants, Last, 0, null, record.System);
            Challenges.FinishMission(Last);
            Completed.Raise(Last);
        }

        internal static void RestoreClock(float seconds, float speed, bool paused)
        {
            GlobalSettings.MissionTime = seconds;
            if (speed > 0 && Time.timeScale != speed)
            {
                if (!speedChanged) initialSpeed = Time.timeScale;
                speedChanged = true;
                Time.timeScale = speed;
            }
            if (!paused) ReleasePause();
            else if (!GlobalSettings.IsGamePaused) GlobalSettings.IsGamePaused = pausedHere = true;
        }

        private static void ReleasePause()
        {
            if (pausedHere) GlobalSettings.IsGamePaused = false;
            pausedHere = false;
        }

        private static void RestoreTime()
        {
            ReleasePause();
            if (speedChanged) Time.timeScale = initialSpeed;
            speedChanged = false;
        }

        internal static void Unload()
        {
            End(MissionOutcome.Interrupted, "Mission unloaded without a recorded outcome.");
            RestoreTime();
            record = null;
            CallingExit = false;
        }
    }

    [HarmonyPatch(typeof(ShipsLogsWindow), "LoadShipsLogsForCurrentDungeon")]
    internal static class BriefingPatch
    {
        private static DungeonManager suppressed;
        internal static bool Skipped(DungeonManager dungeon) => suppressed == dungeon && dungeon != null;
        internal static void Clear() => suppressed = null;

        private static bool Prefix()
        {
            suppressed = null;
            if (MissionControl.GeneratingBriefing.Count == 0) return true;
            var request = new Cancellable();
            if (MissionControl.GeneratingBriefing.RaiseGuarded(request) && !request.IsCancelled) return true;
            suppressed = DungeonManager.Instance;
            return false;
        }
    }

    // The large native ExecuteCommand switch can crash Unity 5 Mono during
    // detouring. Observe just the exit branch after native warning checks.
    [HarmonyPatch(typeof(DungeonManager), "ProcessCommandToLeaveDungeon", new Type[0])]
    internal static class ExitCommandPatch
    {
        private static bool Prefix(bool __runOriginal)
        {
            if (!__runOriginal) return false;
            if (MissionControl.CallingExit || Takeover.Exiting || MissionControl.ExitRequested.Count == 0) return true;
            var request = new ExitRequest(MissionControl.Preview());
            MissionControl.ExitRequested.Raise(request);
            return !request.IsCancelled;
        }
    }

    [HarmonyPatch(typeof(DungeonManager), "BeginExit")]
    internal static class DeparturePatch
    {
        private static void Prefix(List<Drone> __0, List<ShipUpgradeInGameObject> __1, List<Drone> __2, bool __runOriginal)
        {
            if (__runOriginal) MissionControl.Depart(__0, __1, __2);
        }
    }

    [HarmonyPatch(typeof(DerelictStatisticsWindow), "ShowWindow")]
    internal static class SummaryPatch
    {
        private static void Postfix(Dictionary<MissionState.StateDataTypeEnum, List<MissionState.ChangedDataStruct>> ___changedDataDict) =>
            MissionControl.Changes(___changedDataDict);
    }

    [HarmonyPatch(typeof(GameplayManager), "ReturnToHomeShip")]
    internal static class ReturnPatch
    {
        // ReturnToHomeShip synchronizes drone cargo and upgrades before it
        // schedules the scene change. Wait for that transfer to complete.
        private static void Prefix(out bool __state) => __state = GlobalSettings.CommandeeringShip;
        private static void Postfix(bool __state) => MissionControl.End(__state ?
            MissionOutcome.Commandeered : MissionOutcome.Extracted);
    }

    [HarmonyPatch(typeof(GameplayManager), "InitiateGameOver")]
    internal static class DefeatPatch
    {
        private static void Prefix()
        {
            Campaign.CheckOutcome(defeated: true);
            MissionControl.End(MissionOutcome.Defeated, "Game over.");
        }
    }

    [HarmonyPatch(typeof(GameplayManager), "GotoMainMenu")]
    internal static class MissionMenuPatch
    {
        private static void Prefix()
        {
            if (World.IsLoaded && DungeonManager.Instance.IsExiting)
                MissionControl.End(MissionOutcome.Extracted);
            else MissionControl.End(MissionOutcome.Aborted, "Returned to the main menu.");
        }
    }
}
