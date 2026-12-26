using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    public enum RoomField
    {
        Discovered, Explored, Powered, Scanned, Visible, OnSchematic, Depressurized,
        Punctured, Irradiated, RadiationSpreading, RadiationVenting, Decontaminating, Flagged
    }

    public sealed class RoomChange
    {
        public RoomHandle Room { get; }
        public RoomField Field { get; }
        public bool Before { get; }
        public bool After => !Before;

        internal RoomChange(Room room, RoomField field, bool before)
        {
            Room = World.Wrap(room);
            Field = field;
            Before = before;
        }
    }

    public static partial class World
    {
        public static GameEvent<RoomChange> RoomChanged { get; } = new GameEvent<RoomChange>("room.changed");
    }

    [HarmonyPatch]
    internal static class RoomFlagPatch
    {
        // The native methods update the label after setting the flag. Notify
        // listeners only once the visible color also reflects the new state.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Room), "ToggleRoomFlag");
            yield return AccessTools.Method(typeof(Room), "ClearRoomFlag");
        }

        private static void Prefix(Room __instance, out bool __state) => __state = __instance.isFlagged;

        private static void Postfix(Room __instance, bool __state)
        {
            if (__state == __instance.isFlagged || World.RoomChanged.Count == 0 || !World.IsLoaded) return;
            var change = new RoomChange(__instance, RoomField.Flagged, __state);
            if (change.Room.IsCurrent) World.RoomChanged.Raise(change);
        }
    }

    [HarmonyPatch]
    internal static class RoomPatch
    {
        private static readonly string[] names = { "hasBeenDiscovered", "isExplored", "isPowered", "isScanned",
            "IsVisible", "onSchematic", "IsDepressurized", "IsPunctured", "IsRadiated",
            "IsFillingWithRadiation", "IsVentingRadiation", "IsDecontaminating" };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string name in names) yield return AccessTools.PropertySetter(typeof(Room), name);
        }

        private static bool Read(Room room, RoomField field)
        {
            switch (field)
            {
                case RoomField.Discovered: return room.hasBeenDiscovered;
                case RoomField.Explored: return room.isExplored;
                case RoomField.Powered: return room.isPowered;
                case RoomField.Scanned: return room.isScanned;
                case RoomField.Visible: return room.IsVisible;
                case RoomField.OnSchematic: return room.onSchematic;
                case RoomField.Depressurized: return room.IsDepressurized;
                case RoomField.Punctured: return room.IsPunctured;
                case RoomField.Irradiated: return room.IsRadiated;
                case RoomField.RadiationSpreading: return room.IsFillingWithRadiation;
                case RoomField.RadiationVenting: return room.IsVentingRadiation;
                case RoomField.Decontaminating: return room.IsDecontaminating;
                default: return false;
            }
        }

        private static void Prefix(Room __instance, MethodBase __originalMethod, bool __0, out RoomChange __state)
        {
            __state = null;
            if (World.RoomChanged.Count == 0 || !World.IsLoaded) return;
            var field = (RoomField)Array.IndexOf(names, __originalMethod.Name.Substring(4));
            bool before = Read(__instance, field);
            if (before != __0) __state = new RoomChange(__instance, field, before);
        }

        private static void Postfix(Room __instance, RoomChange __state)
        {
            if (__state != null && __state.Room.IsCurrent && Read(__instance, __state.Field) != __state.Before)
                World.RoomChanged.Raise(__state);
        }
    }
}
