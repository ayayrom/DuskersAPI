using System;
using HarmonyLib;
using Duskers.EnemyStates;

namespace DuskersAPI
{
    // EnemyManager drains its removal list only when unpaused. The audio
    // source can already be gone while the discarded group is still ticking.
    [HarmonyPatch(typeof(SwarmManager), nameof(SwarmManager.Update))]
    internal static class SwarmUpdatePatch
    {
        private static bool Prefix(SwarmManager __instance) => !__instance.IsVaporizing;
    }

    [HarmonyPatch(typeof(BaseEnemy), "Start")]
    internal static class EnemyStartPatch
    {
        private static void Postfix(BaseEnemy __instance)
        {
            if (World.IsLoaded) Enemies.Ready(__instance);
        }
    }

    [HarmonyPatch(typeof(BaseEnemy), "set_CurrentRoom")]
    internal static class EnemyRoomPatch
    {
        private static void Prefix(BaseEnemy __instance, out Room __state) => __state = __instance.CurrentRoom;
        private static void Postfix(BaseEnemy __instance, Room __state)
        {
            var next = __instance.CurrentRoom;
            if (!World.IsLoaded || next == __state) return;
            if (Enemies.Moved.Count > 0) Enemies.Moved.Raise(new EnemyMovement(__instance, __state, next));
            if (next != null && (next.IsVisible || next.boardingVessel)) Enemies.See(__instance);
        }
    }

    [HarmonyPatch(typeof(Room), "ShowRegisteredEnimies")]
    internal static class SightPatch
    {
        private static void Postfix(Room __instance)
        {
            if (__instance.knownEnemiesList == null) return;
            foreach (var enemy in __instance.knownEnemiesList) Enemies.See(enemy);
        }
    }

    [HarmonyPatch(typeof(Room), "HideRegisteredEnimies")]
    internal static class LostSightPatch
    {
        private static void Prefix(Room __instance)
        {
            if (__instance.knownEnemiesList == null || !World.IsLoaded) return;
            foreach (var enemy in __instance.knownEnemiesList)
                if (enemy != null && !enemy.IsHidden) Enemies.Detail(enemy, true).Sighting = enemy.Position;
        }
    }

    [HarmonyPatch(typeof(BaseEnemy), "HasBehavior")]
    internal static class BehaviorPatch
    {
        private static void Postfix(BaseEnemy __instance, EnemyAiBehaviors __0, ref bool __result)
        {
            var mask = Enemies.Detail(__instance)?.Spec?.Behaviors;
            if (mask.HasValue) __result = (mask.Value & __0) == __0;
        }
    }

    [HarmonyPatch(typeof(BaseEnemy), "SelectBestCombatTarget")]
    internal static class EnemyTargetPatch
    {
        [ThreadStatic] private static bool choosing;
        private static void Postfix(BaseEnemy __instance, ref ICombatTarget __result)
        {
            if (choosing || Enemies.ChoosingTarget.Count == 0 || !World.IsLoaded) return;
            var choice = new TargetChoice(__instance, __result);
            choosing = true;
            try { Enemies.ChoosingTarget.Raise(choice); }
            finally { choosing = false; }
            __result = choice.Target;
        }
    }

    [HarmonyPatch(typeof(EnemyManager), "OnEnemyDied")]
    internal static class EnemyDeathPatch
    {
        private static void Prefix(BaseEnemy __0)
        {
            if (!World.IsLoaded || __0 == null) return;
            Loot.Death(__0);
            Enemies.Died.Raise(new EnemyHandle(__0));
        }
    }

    [HarmonyPatch(typeof(BaseEnemy), "AttackTarget", new[] { typeof(ICombatTarget), typeof(float), typeof(bool) })]
    internal static class EnemyAttackPatch
    {
        private static void Prefix(BaseEnemy __instance, ICombatTarget __0, ref float __1)
        {
            var spec = Enemies.Detail(__instance)?.Spec;
            if (spec != null) __1 *= spec.DamageFactor;
            if (Enemies.Impact.Count > 0 && __instance is BruteEnemy &&
                __instance.CurrentState == EnemyStateIds.CombatCharge)
                Enemies.Impact.Raise(new TargetChoice(__instance, __0));
        }
    }

    [HarmonyPatch(typeof(StateCombatCharge), "EnterState")]
    internal static class ChargePatch
    {
        private static void Postfix(BaseEnemyBrain ____brain)
        {
            if (Enemies.Charging.Count > 0 && World.IsLoaded)
                Enemies.Charging.Raise(new EnemyHandle(____brain.ThisEnemy));
        }
    }

    [HarmonyPatch(typeof(StatePatrolBotScan), "EnterState")]
    internal static class PatrolScanPatch
    {
        private static void Postfix(BaseEnemyBrain ____brain)
        {
            if (Enemies.Scanning.Count > 0 && World.IsLoaded)
                Enemies.Scanning.Raise(new EnemyHandle(____brain.ThisEnemy));
        }
    }
}
