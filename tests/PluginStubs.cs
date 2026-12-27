using System;
using DuskersAPI;

// Run the real plugin lifecycle without loading Unity, BepInEx or Harmony.
namespace BepInEx
{
    public sealed class BepInDependency : Attribute
    {
        public string Id { get; }
        public Version MinimumVersion { get; }
        public BepInDependency(string id, string minimumVersion)
        {
            Id = id;
            MinimumVersion = new Version(minimumVersion);
        }
    }

    public sealed class BepInPlugin : Attribute
    {
        public string GUID { get; }
        public Version Version { get; }

        public BepInPlugin(string id, string name, string version)
        {
            GUID = id;
            Version = new Version(version);
        }
    }

    public class BaseUnityPlugin
    {
        public BepInPluginInfo Info { get; set; }
        internal TestLogger Logger { get; } = new();
    }

    public record BepInPluginInfo(BepInPlugin Metadata);

    sealed class TestLogger
    {
        public bool Fatal;
        public string Warning;
        public void LogWarning(object message) => Warning = message.ToString();
        public void LogFatal(object message) => Fatal = true;
        public void LogInfo(object message) { }
        public void LogError(object message) => throw new Exception(message.ToString());
    }
}

namespace BepInEx.Bootstrap
{
    static class Chainloader
    {
        internal record PluginInfo(BepInPlugin Metadata);
        public static System.Collections.Generic.Dictionary<string, PluginInfo> PluginInfos = new();
        private static bool _loaded;
        public static void Finish()
        {
            if (_loaded) throw new InvalidOperationException("Loader already finished");
            _loaded = true;
        }
    }
}

namespace UnityEngine
{
    static class Application
    {
        public static bool QuitRequested;
        public static void Quit() => QuitRequested = true;
    }

    static class Time
    {
        public static float realtimeSinceStartup { get; set; }
    }
}

namespace UnityEngine.SceneManagement
{
    static class SceneManager
    {
        public static Scene GetActiveScene() => new Scene("MenuScene");
        public record Scene(string name);
    }
}

namespace HarmonyLib
{
    class Harmony
    {
        public Harmony(string id) { }

        public void PatchAll(Type type)
        {
            if (!ModdedRun.IsActive)
                throw new Exception("API hooks installed before profile isolation");
        }

        public void UnpatchSelf() { }
    }
}

class ModsMenuPatch { }
class TextPrompt { }
class ProfilePreferences { }
class LoadPatch { }
class SavePatch { }
class SeedPatch { }
static class GameHooks
{
    public static void Started() { }
    public static void Load() { }
    public static void Campaign(string id) { }
    public static void Stop() { }
    public static void Install(HarmonyLib.Harmony harmony) { }
    public static void Update() { }
    public static void Unload() { }
}
class CrashReport { }
static class FailureLog
{
    public static void Listen() { }
    public static void Flush() { }
    public static void Stop() { }
}
