using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DuskersAPI
{
    public enum SoundChannel { Effects, Music, Ambience, Alert, Interface, Schematic, Drone, CallSign }

    public static partial class Sounds
    {
        public static bool Available => GameThread.IsCurrent && Api.IsReady && GameAudio.IsInitalized;

        /// <summary>Includes the player's master gain. Music follows master, effects follow the current view.</summary>
        public static float Volume(SoundChannel channel)
        {
            if (!Available) return 0;
            switch (channel)
            {
                case SoundChannel.Music: return GameAudio.MasterVolume;
                case SoundChannel.Ambience: return GameAudio.AmbienceVolume;
                case SoundChannel.Alert: return GameAudio.AlertVolume;
                case SoundChannel.Interface: return GameAudio.InterfaceVolume;
                case SoundChannel.Schematic: return GameAudio.SchematicVolume;
                case SoundChannel.Drone: return GameAudio.RemoteVolume;
                case SoundChannel.CallSign: return GameAudio.DroneCallSignalVolume;
                case SoundChannel.Effects:
                    return Views.Mode == CameraMode.Drone ? GameAudio.RemoteVolume :
                        Views.Mode == CameraMode.Schematic ? GameAudio.SchematicVolume : GameAudio.InterfaceVolume;
                default: throw new ArgumentOutOfRangeException(nameof(channel));
            }
        }
    }

    public sealed partial class AssetScope
    {
        public AudioClip LoadWave(string name, byte[] data)
        {
            Check();
            var pcm = WaveData.Decode(data);
            return CreateAudio(name, pcm.Samples, pcm.Rate, pcm.Channels);
        }

        public AudioClip CreateAudio(string name, float[] samples, int rate, int channels = 1)
        {
            Check();
            if (string.IsNullOrEmpty(name) || samples == null || samples.Length == 0 || channels < 1 || channels > 2 ||
                samples.Length % channels != 0 || rate < 8000 || rate > 192000 ||
                Array.Exists(samples, sample => !(sample >= -1 && sample <= 1)))
                throw new ArgumentException("Supply a name, normalized mono or stereo frames and a rate of 8000 to 192000 Hz.");
            var clip = AudioClip.Create(name, samples.Length / channels, channels, rate, false);
            if (clip == null) throw new InvalidOperationException("Cannot create audio clip.");
            try
            {
                if (!clip.SetData(samples, 0)) throw new InvalidOperationException("Cannot write audio samples.");
                return Created(clip);
            }
            catch { Object.Destroy(clip); throw; }
        }

        /// <summary>Music and ambience loop by default. A world position enables linear distance attenuation.</summary>
        public SoundTrack Play(AudioClip clip, SoundChannel channel = SoundChannel.Effects, float volume = 1,
            bool? loop = null, Vector3? position = null, float range = 30)
        {
            Check();
            if (!Sounds.Available) throw new InvalidOperationException("Game audio is not ready.");
            if (clip == null || !Enum.IsDefined(typeof(SoundChannel), channel) || !(volume >= 0 && volume <= 1) ||
                position.HasValue && (!Valid(position.Value) || !(range > 1 && range <= 100000)))
                throw new ArgumentException("Supply a clip, valid channel, gain from zero to one and a valid position and range.");
            var root = new GameObject(owner.Id + " sound");
            try
            {
                if (KeepAcrossScenes) Object.DontDestroyOnLoad(root);
                var source = root.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.clip = clip;
                source.loop = loop ?? (channel == SoundChannel.Music || channel == SoundChannel.Ambience);
                source.spatialBlend = position.HasValue ? 1 : 0;
                if (position.HasValue)
                {
                    root.transform.position = position.Value;
                    source.rolloffMode = AudioRolloffMode.Linear;
                    source.minDistance = 1;
                    source.maxDistance = range;
                }
                var track = new SoundTrack(this, source, channel, volume);
                releases.Add(track.Dispose);
                return track;
            }
            catch { Object.Destroy(root); throw; }
        }

        internal void Forget(SoundTrack track)
        {
            if (!IsDisposed) releases.Remove(track.Dispose);
        }
    }

    /// <summary>One mod-owned playback. Stop or dispose it to release its source early.</summary>
    public sealed class SoundTrack : IDisposable
    {
        private static readonly List<SoundTrack> playing = new List<SoundTrack>();
        private readonly AssetScope owner;
        private readonly GameObject root;
        private readonly int frame;
        private float gain, nextMix;
        public AudioSource Source { get; }
        public SoundChannel Channel { get; }
        public bool IsDisposed { get; private set; }
        public bool Playing => !IsDisposed && Source != null && Source.isPlaying;
        public bool Paused { get; private set; }
        public float Volume
        {
            get => gain;
            set
            {
                Require();
                if (!(value >= 0 && value <= 1)) throw new ArgumentOutOfRangeException(nameof(value));
                gain = value;
                Mix();
            }
        }

        internal SoundTrack(AssetScope owner, AudioSource source, SoundChannel channel, float volume)
        {
            this.owner = owner;
            Source = source;
            root = source.gameObject;
            Channel = channel;
            frame = Time.frameCount;
            Volume = volume;
            Source.Play();
            playing.Add(this);
        }

        private void Require()
        {
            GameThread.Require();
            if (IsDisposed || Source == null) throw new ObjectDisposedException(nameof(SoundTrack));
        }

        private void Mix()
        {
            Source.volume = Mathf.Clamp01(Sounds.Volume(Channel) * gain);
            nextMix = Time.realtimeSinceStartup + 0.25f;
        }

        public void Pause()
        {
            Require();
            if (Paused) return;
            Source.Pause();
            Paused = true;
        }

        public void Resume()
        {
            Require();
            if (!Paused) return;
            Source.UnPause();
            Paused = false;
        }

        public void Stop() => Dispose();

        public void Dispose()
        {
            if (IsDisposed) return;
            GameThread.Require();
            IsDisposed = true;
            Paused = false;
            owner.Forget(this);
            playing.Remove(this);
            if (Source != null) Source.Stop();
            if (root != null) Object.Destroy(root);
        }

        internal static void Update()
        {
            for (int i = playing.Count - 1; i >= 0; i--)
            {
                var track = playing[i];
                if (track.Source == null || track.Source.clip == null ||
                    !track.Paused && !AudioListener.pause && Time.frameCount != track.frame && !track.Playing)
                    track.Dispose();
                else if (Time.realtimeSinceStartup >= track.nextMix) track.Mix();
            }
        }
    }
}
