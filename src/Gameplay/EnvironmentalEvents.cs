using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public static partial class Hazards
    {
        private static readonly FieldInfo events = AccessTools.Field(typeof(GameEventManager), "gameEventList");

        public static BaseGameEvent[] NativeEvents
        {
            get
            {
                if (!World.IsLoaded || GameEventManager.Instance == null) return new BaseGameEvent[0];
                return ((List<BaseGameEvent>)events.GetValue(GameEventManager.Instance)).ToArray();
            }
        }

        public static ActionResult Tune(BaseGameEvent hazard, float chance, float interval, float cooldown, bool once = false)
            => GameActions.Run("hazard.tune", hazard, () =>
            {
                if (hazard == null || Array.IndexOf(NativeEvents, hazard) < 0) return World.Stale();
                if (!ItemSpec.Valid(chance) || chance > 1 || !World.Positive(interval) || !ItemSpec.Valid(cooldown))
                    return ActionResult.Reject("Invalid chance, check interval or cooldown.");
                Set(hazard, "Probability", chance);
                Set(hazard, "CheckFrequency", interval);
                Set(hazard, "Cooldown", cooldown);
                Set(hazard, "OneTimeEvent", once);
                return ActionResult.Success;
            });

        private static void Set(BaseGameEvent hazard, string name, object value) =>
            AccessTools.PropertySetter(typeof(BaseGameEvent), name).Invoke(hazard, new[] { value });

        public static ActionResult Trigger(BaseGameEvent hazard) => GameActions.Run("hazard.trigger", hazard, () =>
        {
            if (hazard == null || Array.IndexOf(NativeEvents, hazard) < 0) return World.Stale();
            if (!GlobalSettings.MissionStarted || DungeonManager.Instance.IsExiting)
                return World.Blocked("Start a mission first.");
            hazard.ExecuteEvent();
            return ActionResult.Success;
        });

        /// <summary>Read local resource names on demand. The game owns these assets.</summary>
        public static string[] DebrisModels() => Array.ConvertAll(
            Resources.LoadAll<GameObject>("Prefabs/Models/Floor Details/Debris"), prefab => prefab.name);

        public static ActionResult Debris(RoomHandle room, string model, Vector2 at, Vector2 velocity, out GameObject debris)
        {
            GameObject created = null;
            var result = GameActions.Run("hazard.debris", room, () =>
            {
                if (room == null || !room.IsCurrent) return World.Stale();
                var position = new Vector3(at.x, at.y, room.Center.z);
                if (string.IsNullOrEmpty(model) || model.IndexOfAny(new[] { '/', '\\' }) >= 0 ||
                    !World.Finite(velocity.sqrMagnitude) || !World.Finite(at.sqrMagnitude) ||
                    !room.Bounds.Contains(position)) return ActionResult.Reject("Invalid model, point or velocity.");
                var prefab = Resources.Load<GameObject>("Prefabs/Models/Floor Details/Debris/" + model);
                if (prefab == null) return World.Blocked("Debris model unavailable.");
                created = (GameObject)UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
                var body = created.GetComponent<Rigidbody>();
                if (body != null && !body.isKinematic) body.velocity = velocity;
                return ActionResult.Success;
            });
            debris = created;
            return result;
        }
    }

    [HarmonyPatch]
    internal static class EnvironmentPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string name in new[] { "IsPendingDepressure", "IsDepressurized", "IsPendingPressurize",
                "IsPunctured", "IsInPreNaturalRadiationState", "IsFillingWithRadiation", "IsRadiated",
                "IsVentingRadiation", "IsDecontaminating", "IsPendingDecontaminate" })
                yield return AccessTools.PropertySetter(typeof(Room), name);
        }
        private static void Prefix(Room __instance, out RoomHazard? __state)
        {
            __state = Hazards.Changed.Count > 0 && World.IsLoaded ? (RoomHazard?)Hazards.State(__instance) : null;
        }
        private static void Postfix(Room __instance, RoomHazard? __state)
        {
            if (!__state.HasValue) return;
            var current = Hazards.State(__instance);
            if (__state.Value != current) Hazards.Changed.Raise(new HazardChange(__instance, __state.Value, current));
        }
    }

    [HarmonyPatch(typeof(Room), "Radiate", new[] { typeof(string), typeof(float) })]
    internal static class RadiationPatch
    {
        private static bool Prefix(Room __instance, string __0, ref float __1)
        {
            if (!World.IsLoaded || Hazards.Radiating.Count == 0) return true;
            var request = new RadiationRequest(__instance, __0, __1);
            Hazards.Radiating.Raise(request);
            if (request.IsCancelled || !World.Positive(request.Factor)) return false;
            __1 = request.Factor;
            return true;
        }
    }

    [HarmonyPatch(typeof(Room), "DestroyByImpact")]
    internal static class BreachPatch
    {
        private static void Postfix(Room __instance)
        {
            if (World.IsLoaded && Hazards.Impact.Count > 0) Hazards.Impact.Raise(World.Wrap(__instance));
        }
    }

    [HarmonyPatch(typeof(Drone), "PullOutOfRoom")]
    internal static class SuctionPatch
    {
        private static void Postfix(Drone __instance)
        {
            if (World.IsLoaded && Hazards.Ejecting.Count > 0) Hazards.Ejecting.Raise(World.Wrap(__instance));
        }
    }
}
