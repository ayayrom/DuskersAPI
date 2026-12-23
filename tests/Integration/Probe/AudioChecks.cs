using System;
using System.IO;
using System.Text;
using DuskersAPI;
using HarmonyLib;
using UnityEngine;

public sealed partial class Probe
{
    private AudioClip tone, noiseClip;
    private SoundTrack music, ambience, oneShot;
    private int micPulses;
    private DroneHandle caller;
    private int audioSteps;

    private static byte[] WaveFixture()
    {
        var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + 1600);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((ushort)1);
            writer.Write((ushort)1);
            writer.Write(8000);
            writer.Write(16000);
            writer.Write((ushort)2);
            writer.Write((ushort)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(1600);
            for (int i = 0; i < 800; i++) writer.Write((short)(1024 * Math.Sin(i * Math.PI / 10)));
        }
        return stream.ToArray();
    }

    private void StartAudio()
    {
        AudioListener.volume = 0;
        Log("sound ready " + Sounds.Available + ", volume " + GameAudio.MasterVolume);
        Check(Api.Supports("audio") && Sounds.Available, "audio initialization");
        caller = World.FindDrone(1);
        Ok(Views.Switch(CameraMode.Drone, caller), "select listener");
        tone = sceneAssets.LoadWave("probe tone", WaveFixture());
        var samples = new float[800];
        Check(tone.samples == 800 && tone.channels == 1 && tone.frequency == 8000 && tone.GetData(samples, 0) &&
            samples[5] > 0.03f, "PCM playback data");
        noiseClip = sceneAssets.CreateAudio("probe stereo", new float[32000], 16000, 2);
        Check(noiseClip.samples == 16000 && noiseClip.channels == 2, "stereo frame count");
        try { sceneAssets.CreateAudio("bad", new[] { float.NaN }, 44100); throw new Exception("NaN audio accepted"); }
        catch (ArgumentException) { }
        music = sceneAssets.Play(noiseClip, SoundChannel.Music, 0.25f);
        ambience = sceneAssets.Play(tone, SoundChannel.Ambience, 0.5f, position: caller.Position, range: 15);
        oneShot = sceneAssets.Play(tone, SoundChannel.Effects);
        Check(music.Source.loop && music.Source.spatialBlend == 0 && !oneShot.Source.loop &&
            ambience.Source.loop && ambience.Source.spatialBlend == 1 && ambience.Source.maxDistance == 15 &&
            ambience.Source.transform.position == caller.Position, "loop and position");
        music.Volume = 0.75f;
        Check(Mathf.Abs(music.Source.volume - GameAudio.MasterVolume * 0.75f) < 0.001f &&
            Mathf.Abs(ambience.Source.volume - GameAudio.AmbienceVolume * 0.5f) < 0.001f &&
            Sounds.Volume(SoundChannel.Effects) == GameAudio.RemoteVolume, "native player volume");
        music.Pause();
        Check(music.Paused && !music.Playing, "pause");
        music.Resume();
        Check(!music.Paused, "resume");
        Log("playback music " + music.Playing + " ambience " + ambience.Playing + " effect " + oneShot.Playing);
        Check(!Sounds.Play(GameAudio.SoundEnum.None).Succeeded && !Sounds.Alert(volume: -1).Succeeded, "invalid sound");
        Ok(Sounds.Alert(), "alert");
        Ok(Sounds.Select(false), "interface sound");
        Ok(Sounds.Play(GameAudio.SoundEnum.Notification, position: caller.Position), "world sound");
        Ok(caller.PlayCallSign(), "native call sign");
        Sounds.Interference.Subscribe(mod, request =>
        {
            if (request.Drone.InstanceId != caller.InstanceId) return;
            micPulses++;
            request.Cancel("probe cancels noise");
        });
        Check(!caller.DisruptMicrophone(float.NaN).Succeeded, "invalid microphone fault");
        Ok(caller.DisruptMicrophone(0.55f), "mic fault");
        Check(caller.MicrophoneFault && !caller.DisruptMicrophone(10).Succeeded, "overlapping fault");
    }

    private bool WaitAudio()
    {
        if (++audioSteps < 600 && (caller.MicrophoneFault || !oneShot.IsDisposed || flash != null)) return true;
        Log("mic bursts " + micPulses + " glitch " + caller.MicrophoneFault + " effect stopped " + oneShot.IsDisposed +
            " music " + music.Playing + " ambience " + ambience.Playing);
        Check(micPulses >= 1 && !caller.MicrophoneFault && oneShot.IsDisposed, "mic and one-shot timeouts");
        Ok(caller.DisruptMicrophone(120), "long interference");
        Ok(caller.RestoreMicrophone(), "cancel interference");
        Check(!caller.MicrophoneFault, "manual restore");
        var setter = AccessTools.PropertySetter(typeof(Drone), "isMicGlitching");
        setter.Invoke(caller.Native, new object[] { true });
        Check(!caller.RestoreMicrophone().Succeeded && caller.MicrophoneFault, "cleared a native mic fault");
        setter.Invoke(caller.Native, new object[] { false });
        Check(ambience.Playing && music.Playing, "loop stopped");
        music.Stop();
        Check(music.IsDisposed && !music.Playing, "stop music");
        Log("spatial mix, loops, calls, alerts, faults and recovery passed");
        return false;
    }

    private void VerifyAudioUnload()
    {
        Check(ambience.IsDisposed && ambience.Source == null && tone == null && noiseClip == null &&
            music.Source == null && oneShot.Source == null, "owned audio cleanup");
    }
}
