# Sound and drone microphones

Use the game thread after `Sounds.Available` becomes true. The game supplies
volume settings and native effects. Mods supply their own music and clips.

```csharp
var audio = new AssetScope(mod);
var hum = audio.LoadWave("bay", File.ReadAllBytes(path));
var track = audio.Play(hum, SoundChannel.Ambience, volume: 0.35f,
    position: room.Center, range: 16);
track.Volume = 0.2f;
```

- `LoadWave` takes a complete RIFF/WAVE file with 8 or 16-bit PCM, mono or
  stereo, at 8 to 192 kHz. For generated audio, pass interleaved floats
  between −1 and 1 to `CreateAudio(name, samples, rate, channels)`.
  Both create in-memory clips. For longer recordings, consider a clip from
  a compatible [asset bundle](assets.md).
- Music and ambience loop by default. Pass `loop: false` for a one-shot.
  Omitting `position` gives 2D sound. Spatial playback uses linear attenuation
  from one world unit to `range`. Move `track.Source.transform.position`
  to follow a moving object. Use `Pause()`, `Resume()` or `Stop()` on
  the track. Finished sounds release their sources. The scope owns the clips
  it created and stops remaining tracks on disposal.
- `Sounds.Volume(channel)` includes master gain. A track's own volume is
  a multiplier from zero to one. Music follows master, effects follow the
  current view, and other channels use the corresponding game sliders.
  Ongoing tracks refresh their mix every quarter second.

## Game sounds

`Sounds.Alert()` plays a warning, `Sounds.Alert(error: true)` an error and
`Sounds.Select(high: false)` a low interface tone. Use
`Sounds.Play(GameAudio.SoundEnum.Notification, SoundChannel.Interface)`
for other native cues. Pass `position` for spatial playback. For 2D playback
`single: true` avoids restarting the same cue. `drone.PlayCallSign()` uses
the drone's own call. These actions return `ActionResult`.

```csharp
Sounds.Interference.Subscribe(mod, request =>
{
    if (request.Drone.IsSelected) request.Cancel("Mute this microphone burst");
});
```

`drone.DisruptMicrophone(5)` starts five seconds of native microphone
interference. The game emits noise for the selected drone in drone view.
The event can silence individual bursts, including ones caused by damage.
Check `drone.MicrophoneFault` or end a scripted fault with
`drone.RestoreMicrophone()`. Native faults from ejection and death take
precedence. The API leaves them in place.
