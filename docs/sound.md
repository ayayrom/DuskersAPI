# Play a sound in a mission

## Test a built-in sound

Put this in [ShipNotes → Run](starters.md#how-to-use-the-examples).
Start a mission and enter `shipnotes`. You'll hear a low interface
tone or get an explanation if the game can't play it.

```csharp
if (!Sounds.Available) { command.Alert("Audio is still loading."); return; }
var result = Sounds.Select(high: false);
if (!result.Succeeded) command.Alert(result.Reason);
```

For a warning use `Sounds.Alert()`. For an error use `Sounds.Alert(error: true)`.
Use `drone.PlayCallSign()` for a drone's own call.

## Play your own clip in the boarding bay

Copy a short PCM WAV file to `BepInEx/plugins/ShipNotes/bay.wav` beside
your DLL. Add this to **Setup**. When the mission starts, the clip plays
once from the center of the boarding room.

```csharp
Api.MissionStarted.Subscribe(mod, mission =>
{
    var room = World.BoardingRoom;
    if (room == null || !Sounds.Available) { Logger.LogWarning("Bay audio unavailable."); return; }
    var path = Path.Combine(Path.GetDirectoryName(Info.Location), "bay.wav");
    if (!File.Exists(path)) { Logger.LogWarning("Missing " + path); return; }

    var audio = new AssetScope(mod);
    var hum = audio.LoadWave("bay", File.ReadAllBytes(path));
    audio.Play(hum, SoundChannel.Ambience, volume: 0.35f, loop: false,
        position: room.Center, range: 16);
});
```

### If the clip is silent

1. Check `BepInEx/LogOutput.log` for the path or a decoding error. Use
   **8- or 16-bit PCM**, mono or stereo, at 8–192 kHz.
2. Check the master and ambience sliders. `Sounds.Volume(channel)` includes
   master gain. The track's own volume multiplies that value by 0–1.
3. Try omitting `position` and `range` to hear it everywhere. A positioned
   sound fades linearly from one world unit to the specified range.

Music and ambience loop by default. Keep the return value from `audio.Play`
to pause, resume, stop or move the sound with `track.Source.transform.position`.
The [asset scope](assets.md#when-to-release-assets) stops remaining sounds
and releases loaded clips. For generated audio, `CreateAudio` takes
interleaved samples between −1 and 1. For longer recordings consider a
compatible asset bundle.

## Mute a drone's microphone interference

Add this to **Setup**. In drone view, interference bursts on the selected
drone will be silent. Damage and the underlying fault remain.

```csharp
Sounds.Interference.Subscribe(mod, request =>
{
    if (request.Drone.IsSelected) request.Cancel("Mute this microphone burst.");
});
```

`drone.DisruptMicrophone(5)` causes a five-second fault. Inspect
`drone.MicrophoneFault` or end the scripted fault early with
`drone.RestoreMicrophone()`. Ejection and death faults take precedence.

[Audio methods](reference/assets.md#sounds) · [Guide index](README.md)
