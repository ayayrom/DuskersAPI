using System;
using System.IO;
using DuskersAPI;
using HarmonyLib;
using UnityEngine;

public sealed partial class Probe
{
    private AssetScope sceneAssets, sharedAssets;
    private GameObject model, instance;
    private Texture2D stripe, stored;
    private ParticleSystem effect, flash;
    private Sprite badge;
    private Material paint;
    private int assetMapFrames;
    private Mesh geometry;

    private void StartAssets()
    {
        sceneAssets = new AssetScope(mod);
        sharedAssets = new AssetScope(mod, true);
        Api.SceneChanged.Subscribe(mod, e => Log("assets scene " + e.Before + " -> " + e.After + ", disposed " + sceneAssets.IsDisposed));
        var pixels = new Texture2D(16, 16, TextureFormat.RGBA32, false);
        for (int x = 0; x < 16; x++)
            for (int y = 0; y < 16; y++) pixels.SetPixel(x, y, x < 8 ? Color.yellow : Color.blue);
        pixels.Apply();
        var png = pixels.EncodeToPNG();
        UnityEngine.Object.Destroy(pixels);
        try { sceneAssets.LoadTexture(new byte[12]); throw new Exception("accepted invalid image"); }
        catch (InvalidDataException) { }
        try { sceneAssets.LoadBundle("absent.bundle"); throw new Exception("accepted absent bundle"); }
        catch (FileNotFoundException) { }
        stripe = sceneAssets.LoadTexture(png);
        stored = sharedAssets.LoadTexture(png);
        badge = sceneAssets.CreateSprite(stripe, 16);
        Check(badge != null && badge.texture == stripe && stripe.GetPixel(4, 4).r > 0.95f &&
            stripe.GetPixel(10, 5).b > 0.95f, "texture and sprite");
        var shader = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
        Log("shader " + shader?.name + ", supported " + shader?.isSupported);
        paint = sceneAssets.CreateMaterial(shader, stripe, Color.green);
        var points = new[] { Vector3.zero, Vector3.up, Vector3.right };
        try { sceneAssets.Model(points, new[] { 0, 3, 1 }, paint); throw new Exception("accepted invalid triangle"); }
        catch (ArgumentException) { }
        model = sceneAssets.Model(points, new[] { 0, 1, 2 }, paint, new[] { Vector2.zero, Vector2.up, Vector2.right });
        var drone = World.FindDrone(1);
        instance = sceneAssets.Spawn(model, drone.Position, Quaternion.identity);
        geometry = model.GetComponent<MeshFilter>().sharedMesh;
        Check(instance != model && model.GetComponent<MeshFilter>().sharedMesh.vertexCount == 3 &&
            instance.GetComponent<MeshRenderer>().sharedMaterial.mainTexture == stripe, "model instance");
        effect = sceneAssets.Burst(drone.Position, paint, Color.green, 8, 10);
        flash = sceneAssets.Burst(drone.Position, paint, Color.blue, 2, 0.1f);
        Check(effect != null && effect.maxParticles == 8 && !effect.loop &&
            effect.GetComponent<ParticleSystemRenderer>().sharedMaterial == paint, "particles");
        Log("texture, sprite, mesh, material and particles ready");
        var panel = Screens.Panel(mod, InputLayer.Mission, new Rect(10, 30, 200, 75), "Theme");
        var original = panel.Label.color;
        var background = panel.Background.color;
        var skin = (Material)AccessTools.Field(typeof(Drone), "startMtl").GetValue(drone.Native);
        var schematic = (Material)AccessTools.Field(typeof(Drone), "startMtlSV").GetValue(drone.Native);
        var first = skin.mainTexture;
        var second = schematic.mainTexture;
        var layer1 = new AssetScope(mod);
        var layer2 = new AssetScope(mod);
        layer1.Skin(drone, stripe);
        Check(layer1.Theme(panel.Background.gameObject, PanelStyle.HighContrast, panel.Background) == 1 &&
            skin.mainTexture == stripe && schematic.mainTexture == stripe && panel.Label.color == Color.white &&
            panel.Background.color == Color.black, "skin and theme");
        layer2.Skin(drone, stored, CameraMode.Schematic);
        layer2.Theme(panel.Background.gameObject, new PanelStyle(Color.green, Color.blue), panel.Background);
        layer1.Dispose();
        Check(panel.Label.color == Color.blue && skin.mainTexture == first && schematic.mainTexture == stored, "lower layer removal");
        panel.Background.color = Color.red;
        layer2.Dispose();
        Check(panel.Label.color == original && panel.Background.color == Color.red && schematic.mainTexture == second, "restore and preserve edits");
        panel.Background.color = background;
        using (var outer = new AssetScope(mod))
        {
            outer.Skin(drone, stored, CameraMode.Drone);
            using (var inner = new AssetScope(mod))
            {
                inner.Skin(drone, stripe, CameraMode.Drone);
                Check(skin.mainTexture == stripe, "top layer missing");
            }
            Check(skin.mainTexture == stored, "top layer removal");
        }
        Check(skin.mainTexture == first, "original skin");
        Log("skins, themes, layered removal and external edits passed");
    }

    private void FinishAssets()
    {
        Check(!sceneAssets.IsDisposed && effect != null && effect.particleCount > 0, "effect destroyed too early");
        Check(flash == null, "short burst failed to expire");
        Log("particle lifetimes survived a view change and one-shot playback");
        var result = MissionControl.Extract();
        if (!result.Succeeded) Ok(MissionControl.Extract(), "leave assets scene");
    }

    private void VerifyAssetUnload()
    {
        Log("asset release scope " + sceneAssets.IsDisposed + " model " + (model == null) + " clone " + (instance == null) +
            " texture " + (stripe == null) + " material " + (paint == null) + " particles " + (effect == null) +
            " sprite " + (badge == null) + " shared " + sharedAssets.IsDisposed + " stored " + (stored == null));
        Check(sceneAssets.IsDisposed && model == null && instance == null && stripe == null && paint == null && geometry == null &&
            effect == null && badge == null && !sharedAssets.IsDisposed && stored != null, "scene cleanup");
        try { sceneAssets.CreateSprite(stored); throw new Exception("reused disposed assets"); }
        catch (ObjectDisposedException) { }
        sceneAssets.Dispose();
        sharedAssets.Dispose();
    }
}
