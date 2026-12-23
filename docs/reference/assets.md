# Assets and sound

[All systems](../api-reference.md) · [Guide index](../README.md)

**Examples** · [Give a drone a custom image](../assets.md) · [Play a sound in a mission](../sound.md)

[`AssetScope`](#assetscope) · [`Sounds`](#sounds) · [`SoundChannel`](#soundchannel) · [`SoundTrack`](#soundtrack) · [`InterferenceRequest`](#interferencerequest)

## AssetScope

Owns generated assets and instances. One scene by default, at most one mod lifetime.

```csharp
public sealed class AssetScope : IDisposable
{
    public AssetScope(ModContext owner, bool keepAcrossScenes = false);

    public bool IsDisposed { get; }
    public bool KeepAcrossScenes { get; }

    public ParticleSystem Burst(Vector3 position, Material material, Color color, int count = 12,
        float seconds = 1);
    public AudioClip CreateAudio(string name, float[] samples, int rate, int channels = 1);
    public Material CreateMaterial(Shader shader, Texture texture = null, Color? color = null);
    public Sprite CreateSprite(Texture2D texture, float pixelsPerUnit = 100);
    public void Dispose();
    // Load a compatible Unity bundle. Its loaded assets are released with this scope.
    public AssetBundle LoadBundle(string path);
    public Texture2D LoadTexture(byte[] image);
    public AudioClip LoadWave(string name, byte[] data);
    public GameObject Model(Vector3[] vertices, int[] triangles, Material material,
        Vector2[] uv = null);
    // Music and ambience loop by default. A world position enables linear distance attenuation.
    public SoundTrack Play(AudioClip clip, SoundChannel channel = SoundChannel.Effects,
        float volume = 1, bool? loop = null, Vector3? position = null, float range = 30);
    // Replace the healthy drone image. Native disabled, stunned and destroyed visuals take
    // priority.
    public void Skin(DroneHandle drone, Texture texture, CameraMode? view = null);
    public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation);
    // Style UI text under one panel and optionally tint its background. Leaves layout untouched.
    public int Theme(GameObject panel, PanelStyle style, Graphic background = null);
}
```

[Appearance.cs](../../src/UI/Appearance.cs) · [AssetScope.cs](../../src/UI/AssetScope.cs) · [SoundTrack.cs](../../src/UI/SoundTrack.cs)

## Sounds

```csharp
public static class Sounds
{
    public static bool Available { get; }
    // Cancel an individual microphone burst without clearing the underlying damage or fault.
    public static GameEvent<InterferenceRequest> Interference { get; }

    public static ActionResult Alert(bool error = false, float volume = 1);
    public static ActionResult Play(GameAudio.SoundEnum sound,
        SoundChannel channel = SoundChannel.Effects, float volume = 1, Vector3? position = null,
        bool single = true);
    public static ActionResult Select(bool high = true, float volume = 1);
    // Includes the player's master gain. Music follows master, effects follow the current view.
    public static float Volume(SoundChannel channel);
}
```

[DroneAudio.cs](../../src/UI/DroneAudio.cs) · [SoundTrack.cs](../../src/UI/SoundTrack.cs)

## SoundChannel

```csharp
public enum SoundChannel
{
    Effects = 0,
    Music = 1,
    Ambience = 2,
    Alert = 3,
    Interface = 4,
    Schematic = 5,
    Drone = 6,
    CallSign = 7,
}
```

[SoundTrack.cs](../../src/UI/SoundTrack.cs)

## SoundTrack

One mod-owned playback. Stop or dispose it to release its source early.

```csharp
public sealed class SoundTrack : IDisposable
{
    public SoundChannel Channel { get; }
    public bool IsDisposed { get; }
    public bool Paused { get; }
    public bool Playing { get; }
    public AudioSource Source { get; }
    public float Volume { get; set; }

    public void Dispose();
    public void Pause();
    public void Resume();
    public void Stop();
}
```

[SoundTrack.cs](../../src/UI/SoundTrack.cs)

## InterferenceRequest

```csharp
public sealed class InterferenceRequest : Cancellable
{
    public DroneHandle Drone { get; }
}
```

[DroneAudio.cs](../../src/UI/DroneAudio.cs)
