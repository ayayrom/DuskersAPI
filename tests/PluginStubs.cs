using System;
using DuskersAPI;

// Run the real plugin lifecycle without loading Unity, BepInEx or Harmony.
namespace BepInEx
{
    sealed class BepInPlugin : Attribute
    {
        public BepInPlugin(string id, string name, string version) { }
    }

    public class BaseUnityPlugin
    {
        internal TestLogger Logger { get; } = new();
    }

    sealed class TestLogger
    {
        public bool Fatal;
        public void LogFatal(object message) => Fatal = true;
        public void LogInfo(object message) { }
        public void LogError(object message) => throw new Exception(message.ToString());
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
        public static float realtimeSinceStartup => 0;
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
