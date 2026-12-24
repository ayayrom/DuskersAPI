using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed class InterferenceRequest : Cancellable
    {
        public DroneHandle Drone { get; }
        internal InterferenceRequest(Drone drone) { Drone = World.Wrap(drone); }
    }

    public static partial class Sounds
    {
        /// <summary>Cancel an individual microphone burst without clearing the underlying damage or fault.</summary>
        public static GameEvent<InterferenceRequest> Interference { get; } =
            new GameEvent<InterferenceRequest>("sound.interference");

        public static ActionResult Play(GameAudio.SoundEnum sound, SoundChannel channel = SoundChannel.Effects,
            float volume = 1, Vector3? position = null, bool single = true) =>
            GameActions.Run("sound.play", sound, () =>
            {
                if (!Available) return World.Blocked("Game audio is not ready.");
                if (sound == GameAudio.SoundEnum.None || !Enum.IsDefined(typeof(GameAudio.SoundEnum), sound) ||
                    !Enum.IsDefined(typeof(SoundChannel), channel) || !(volume >= 0 && volume <= 1))
                    return ActionResult.Reject("Choose a sound, channel and gain from zero to one.");
                var point = position.GetValueOrDefault();
                if (!World.Finite(point.x) || !World.Finite(point.y) || !World.Finite(point.z))
                    return ActionResult.Reject("Choose a finite sound position.");
                if (GameAudio.GetClip(sound) == null) return World.Blocked("The selected sound is unavailable.");
                float gain = Volume(channel) * volume;
                if (position.HasValue) GameAudio.PlaySFX(sound, point, gain);
                else
                {
                    var camera = Views.Active ?? Camera.main;
                    if (camera == null && GalaxyMapManager.Instance != null)
                        camera = GalaxyMapManager.Instance.GetComponent<Camera>();
                    if (camera == null) return World.Blocked("No camera for interface sounds.");
                    GameAudio.Play2DSFX(sound, camera.gameObject, gain, single);
                }
                return ActionResult.Success;
            });

        public static ActionResult Alert(bool error = false, float volume = 1) =>
            Play(error ? GameAudio.SoundEnum.AlertError : GameAudio.SoundEnum.AlertWarning, SoundChannel.Alert, volume);
        public static ActionResult Select(bool high = true, float volume = 1) =>
            Play(high ? GameAudio.SoundEnum.UISelectHigh : GameAudio.SoundEnum.UISelectLow, SoundChannel.Interface, volume);
    }

    public sealed partial class DroneHandle
    {
        public bool MicrophoneFault => Native.isMicGlitching;

        public ActionResult PlayCallSign() => Act("drone.call", drone =>
        {
            var source = AccessTools.Field(typeof(Drone), "asRCallSign")?.GetValue(drone) as AudioSource;
            if (!Sounds.Available || source == null || source.clip == null || drone.IsDead)
                return World.Blocked("No call sign available.");
            drone.PlayCallSign();
            return ActionResult.Success;
        });

        public ActionResult DisruptMicrophone(float seconds) => Act("drone.interference", drone =>
            MicrophoneFaults.Begin(drone, seconds));

        public ActionResult RestoreMicrophone() => Act("drone.mic-restore", drone =>
            MicrophoneFaults.Restore(drone));
    }

    internal static partial class MicrophoneFaults
    {
        private sealed class Fault
        {
            internal Drone Drone;
            internal float Remaining;
            internal int Frame;
        }

        private static readonly List<Fault> faults = new List<Fault>();
        private static readonly System.Reflection.MethodInfo setter = AccessTools.PropertySetter(typeof(Drone), "isMicGlitching");
        private static readonly System.Reflection.FieldInfo delay = AccessTools.Field(typeof(Drone), "timerDelayUntilNextMicSound");

        internal static ActionResult Begin(Drone drone, float seconds)
        {
            if (!World.Positive(seconds)) return ActionResult.Reject("Use a positive duration.");
            if (!Sounds.Available || !Api.Supports("audio") || setter == null || delay == null)
                return World.Blocked("Microphone control unavailable.");
            if (drone.isMicGlitching || drone.IsDead || drone.isBeingPulledOut)
                return World.Blocked("Microphone already disrupted.");
            delay.SetValue(drone, 0f);
            setter.Invoke(drone, new object[] { true });
            faults.Add(new Fault { Drone = drone, Remaining = seconds, Frame = Time.frameCount });
            return ActionResult.Success;
        }

        private static bool Active(Drone drone) => drone != null && drone.isMicGlitching &&
            !drone.IsDead && !drone.isBeingPulledOut;

        private static void End(int index)
        {
            var drone = faults[index].Drone;
            faults.RemoveAt(index);
            if (Active(drone)) setter.Invoke(drone, new object[] { false });
        }

        internal static ActionResult Restore(Drone drone)
        {
            for (int i = faults.Count - 1; i >= 0; i--)
                if (faults[i].Drone == drone) End(i);
            return drone.isMicGlitching ? World.Blocked("The game controls this microphone fault.") : ActionResult.Success;
        }

        internal static void Update()
        {
            if (faults.Count == 0 || !World.IsLoaded || GlobalSettings.IsGamePaused) return;
            for (int i = faults.Count - 1; i >= 0; i--)
            {
                var fault = faults[i];
                if (fault.Frame != Time.frameCount) fault.Remaining -= Time.deltaTime;
                if (!Active(fault.Drone) || fault.Remaining <= 0) End(i);
            }
        }

        internal static void Clear()
        {
            while (faults.Count > 0) End(faults.Count - 1);
        }
    }

    [HarmonyPatch(typeof(Drone), "PlayRandomMicSound")]
    internal static class InterferencePatch
    {
        private static bool Prefix(Drone __instance)
        {
            if (Sounds.Interference.Count == 0 || !World.IsLoaded) return true;
            var request = new InterferenceRequest(__instance);
            Sounds.Interference.Raise(request);
            return !request.IsCancelled;
        }
    }
}
