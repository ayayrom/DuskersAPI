using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public enum SignalState { Online, Warning, Lost }

    /// <summary>Mission-scoped control of a drone camera or the mothership schematic signal.</summary>
    public sealed class VideoFeed
    {
        private static readonly List<VideoFeed> feeds = new List<VideoFeed>();
        private readonly string mission;
        private readonly IHasVideoThatCanFail native;
        private SignalState last;
        private float remaining, duration, lead;
        private bool scheduled;
        private float oldLoss, oldWarning, oldRestore, started;
        public DroneHandle Drone { get; }
        public bool IsCurrent => World.IsLoaded && mission == Mission.Id &&
            (Drone == null ? native == GlobalSettings.GameState?.ThePlayer?.MyShip : Drone.IsCurrent);
        public SignalState State => !IsCurrent ? throw new InvalidOperationException("Expired feed.") :
            native.VideoSignalLost ? SignalState.Lost :
            (scheduled && remaining <= lead && lead > 0 || native is DungeonInfo ship && ship.VideoSignalLostWarning)
                ? SignalState.Warning : SignalState.Online;
        public bool Scheduled => IsCurrent && scheduled;
        public float SecondsLeft => Scheduled ? remaining : 0;
        public static GameEvent<VideoFeed> Changed { get; } = new GameEvent<VideoFeed>("video.changed");
        public static VideoFeed Ship => World.IsLoaded ? Find(GlobalSettings.GameState?.ThePlayer?.MyShip, null) : null;

        private VideoFeed(IHasVideoThatCanFail signal, DroneHandle drone)
        {
            mission = Mission.Id;
            native = signal;
            Drone = drone;
            last = State;
        }

        internal static VideoFeed Find(IHasVideoThatCanFail signal, DroneHandle drone)
        {
            if (signal == null) return null;
            foreach (var item in feeds)
                if (item.native == signal) return item;
            var feed = new VideoFeed(signal, drone);
            feeds.Add(feed);
            return feed;
        }

        public ActionResult Schedule(float after, float seconds, float warning = 0) =>
            GameActions.Run("video.schedule", this, () =>
            {
                if (!IsCurrent) return World.Stale();
                if (!Api.Supports("views")) return World.Blocked("Video timing hooks are unavailable.");
                if (!World.Finite(after) || !World.Positive(seconds) || !(warning >= 0 && warning <= after) ||
                    !World.Finite(after + seconds)) return ActionResult.Reject("Use a positive duration and a warning within the delay.");
                if (scheduled || State != SignalState.Online) return World.Blocked("Restore the current feed first.");
                oldLoss = native.TimeOfNextVideoLoss;
                oldWarning = native.TimeOfNextWarningVideoLoss;
                oldRestore = native.TimeOfNextVideoRestore;
                started = native.TimePassed;
                duration = seconds;
                remaining = after;
                lead = warning;
                scheduled = true;
                native.TimeOfNextVideoLoss = native.TimePassed + after;
                native.TimeOfNextWarningVideoLoss = native.TimeOfNextVideoLoss - warning;
                native.TimeOfNextVideoRestore = native.TimeOfNextVideoLoss + seconds;
                if (after == 0) Lose();
                Publish();
                return ActionResult.Success;
            });

        public ActionResult Restore() => GameActions.Run("video.restore", this, () =>
        {
            if (!IsCurrent) return World.Stale();
            if (!scheduled && State == SignalState.Online) return ActionResult.Success;
            Recover();
            Publish();
            return ActionResult.Success;
        });

        private void Lose()
        {
            remaining = duration;
            native.VideoSignalLost = true;
        }

        private void Recover()
        {
            native.VideoSignalLost = false;
            if (scheduled)
            {
                // Resume the native countdown from the point at which we took ownership.
                scheduled = false;
                float elapsed = Mathf.Max(0, native.TimePassed - started);
                native.TimeOfNextVideoLoss = oldLoss == 0 ? 0 : oldLoss + elapsed;
                native.TimeOfNextVideoRestore = oldRestore == 0 ? 0 : oldRestore + elapsed;
                native.TimeOfNextWarningVideoLoss = oldWarning == 0 ? 0 : oldWarning + elapsed;
                return;
            }
            // Zero asks the game's failure manager for the next normal interval.
            native.TimeOfNextVideoLoss = native.TimeOfNextWarningVideoLoss = native.TimeOfNextVideoRestore = 0;
            if (native is DungeonInfo ship)
            {
                ship.VideoSignalLostWarning = ship.VideoSignalLostWarningTemp = false;
                ship.VideoSignalLostWarningShown = false;
                ship.TimerVideoSignalLostWarning = 0;
            }
        }

        private void Publish()
        {
            var current = State;
            if (current == last) return;
            last = current;
            if (scheduled && current == SignalState.Warning)
                Screens.Status(Drone == null ? "Schematic signal unstable" : "Video unstable on drone " + Drone.Number,
                    ConsoleMessageType.Warning);
            Changed.Raise(this);
        }

        internal static bool Owns(IHasVideoThatCanFail target)
        {
            foreach (var feed in feeds)
                if (feed.native == target && feed.Scheduled) return true;
            return false;
        }

        internal static void Update()
        {
            bool tick = GlobalSettings.MissionStarted && !GlobalSettings.IsGamePaused && !DungeonManager.Instance.IsExiting;
            for (int i = feeds.Count - 1; i >= 0; i--)
            {
                var item = feeds[i];
                if (!item.IsCurrent) { feeds.RemoveAt(i); continue; }
                if (item.scheduled && tick)
                {
                    item.remaining -= Time.deltaTime;
                    if (item.remaining <= 0)
                    {
                        if (item.native.VideoSignalLost) item.Recover();
                        else item.Lose();
                    }
                }
                item.Publish();
            }
        }

        internal static void ReleaseSignals()
        {
            foreach (var feed in feeds)
                if (feed.scheduled && !(feed.native is Drone drone && drone == null)) feed.Recover();
        }

        internal static void Clear()
        {
            ReleaseSignals();
            feeds.Clear();
        }
    }

    public sealed partial class DroneHandle
    {
        public VideoFeed Video => VideoFeed.Find(Native, this);
    }

    [HarmonyPatch(typeof(VideoFailManager), "Update")]
    internal static class VideoTimerPatch
    {
        private static bool Prefix(IHasVideoThatCanFail ____videoFailObject) => !VideoFeed.Owns(____videoFailObject);
    }

    [HarmonyPatch(typeof(GameplayManager), "SyncSceneDronesWithGlobalPlayerDrones")]
    internal static class SaveSignalPatch
    {
        private static void Prefix() => VideoFeed.ReleaseSignals();
    }
}
