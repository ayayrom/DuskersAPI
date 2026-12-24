using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Random = System.Random;
using UnityRandom = UnityEngine.Random;

namespace DuskersAPI
{
    /// <summary>Opt into repeatable normal-campaign generation on the same game and mod versions.
    /// Use Campaign.StartSeeded with the same seed for a new campaign. Simulation still needs an authority.</summary>
    public static class Determinism
    {
        private static readonly Dictionary<FieldInfo, object> original = new Dictionary<FieldInfo, object>();
        private static readonly FieldInfo placement = AccessTools.Field(typeof(DungeonGenerator), "sysRand");
        private static int ship;
        internal static Random Rolls { get; private set; }
        public static int? Seed { get; private set; }
        internal static bool Active => Seed.HasValue && GlobalSettings.gameMode == GameModeEnum.Normal &&
            !GlobalSettings.IsTutorial;
        internal static int Layout => Seed.Value ^ ship;

        public static IDisposable Begin(ModContext mod, int seed)
        {
            GameThread.Require();
            if (mod == null) throw new ArgumentNullException(nameof(mod));
            mod.Check();
            if (!Api.Supports("determinism") || !Api.Supports("generation") || !Api.Supports("replays") ||
                Seed.HasValue || World.IsLoaded || GlobalSettings.IsTutorial || seed < 1 || placement == null)
                throw new InvalidOperationException("Start one deterministic session with a positive seed before boarding.");
            var hooks = mod.Patch(typeof(MissionRolls));
            int previous = UnityRandom.seed;
            Seed = seed;
            UnityRandom.seed = seed;
            return mod.OnDispose(() =>
            {
                Reset();
                Seed = null;
                UnityRandom.seed = previous;
                hooks.Dispose();
            });
        }

        internal static int Stream(string name) => ModContext.SeedFor(Plugin.PluginId, name, Layout) & int.MaxValue;

        private static void Replace(Type type, string name, string stream)
        {
            var field = AccessTools.Field(type, name) ?? throw new MissingFieldException(type.Name, name);
            if (!original.ContainsKey(field)) original.Add(field, field.GetValue(null));
            field.SetValue(null, new Random(Stream(stream)));
        }

        internal static void SaveSeed(Type type, string name)
        {
            var field = AccessTools.Field(type, name) ?? throw new MissingFieldException(type.Name, name);
            if (!original.ContainsKey(field)) original.Add(field, field.GetValue(null));
        }

        internal static void Prepare(DungeonManager dungeon)
        {
            if (!Active || !GlobalSettings.GameStartedFromGalaxyMap) return;
            var target = GlobalSettings.GameState?.ThePlayer?.CurrentDockedDungeon;
            if (target == null) return;
            ship = target.InternalId;
            // Awake uses this stream for the dungeon size, salvage, the five native
            // environment event seeds and the initial enemy generation seed.
            foreach (string field in new[] { "SeedGenerateEnemies", "SeedRadiationEvent", "SeedDoorCloseEvent",
                "SeedDoorFailEvent", "SeedAirlookFailEvent", "SeedAsteroidEvent" }) SaveSeed(typeof(GameplayManager), field);
            SaveSeed(typeof(EnemyManager), "SeedAdditionalSlime");
            UnityRandom.seed = Layout;
            Rolls = new Random(Stream("mission-rolls"));
            AccessTools.Field(typeof(DungeonManager), "_random").SetValue(dungeon, new Random(Stream("dungeon")));
            Replace(typeof(EnemyManager), "_random", "enemies");
            Replace(typeof(BaseEnemy), "_random", "decisions");
            Replace(typeof(Drone), "_random", "drones");
            foreach (var type in MissionRandom.Decisions) Replace(type, "_random", type.FullName);
        }

        internal static void Configure(ShipRules rules)
        {
            if (!Active) return;
            ship = rules.Ship.InternalId;
            rules.LayoutSeed = Layout;
            rules.SalvageSeed = ~Layout;
        }

        internal static Action Place(DungeonGenerator generator, int seed)
        {
            var previous = placement.GetValue(generator);
            placement.SetValue(generator, new Random(seed));
            return () => placement.SetValue(generator, previous);
        }

        internal static void Reset()
        {
            foreach (var saved in original) saved.Key.SetValue(null, saved.Value);
            original.Clear();
            Rolls = null;
            ship = 0;
        }
    }

    [HarmonyPatch(typeof(DungeonManager), "Awake")]
    internal static class DungeonSeedPatch
    {
        private static void Prefix(DungeonManager __instance) => Determinism.Prepare(__instance);

        // Unity returns scene objects in local instance order. Sort before the game
        // chooses the boarding vessel and labels rooms and corridors.
        private static UnityEngine.Object[] Order(UnityEngine.Object[] objects)
        {
            if (Determinism.Active && GlobalSettings.GameStartedFromGalaxyMap)
                Array.Sort(objects, ReceiverPatch.Compare);
            return objects;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var find = AccessTools.Method(typeof(UnityEngine.Object), "FindObjectsOfType", new[] { typeof(Type) });
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.Calls(find)) yield return CodeInstruction.Call(typeof(DungeonSeedPatch), nameof(Order));
            }
        }
    }

    // This private stream and the order returned by Unity's scene query are independent
    // of the public GenerateEnemies seed.
    [HarmonyPatch(typeof(GameplayManager), "Start")]
    internal static class EventSeedPatch
    {
        private static void Prefix(ref Random ____random)
        {
            if (!Determinism.Active) return;
            ____random = new Random(Determinism.Stream("gameplay"));
            GameplayManager.SeedGenerateEnemies = Determinism.Stream("spawns");
            EnemyManager.SeedAdditionalSlime = Determinism.Stream("slime");
            GameplayManager.SeedRadiationEvent = Determinism.Stream("radiation");
            GameplayManager.SeedDoorCloseEvent = Determinism.Stream("close");
            GameplayManager.SeedDoorFailEvent = Determinism.Stream("failure");
            GameplayManager.SeedAirlookFailEvent = Determinism.Stream("seal");
            GameplayManager.SeedAsteroidEvent = Determinism.Stream("asteroid");
        }
    }

    [HarmonyPatch(typeof(NavigationHelper), "GetWaypoints", typeof(WaypointTypeEnum))]
    internal static class SpawnOrderPatch
    {
        private static void Postfix(WaypointTypeEnum __0, List<Waypoint> __result)
        {
            if (Determinism.Active && __0 == WaypointTypeEnum.Spawn && __result != null)
                __result.Sort((a, b) => ReceiverPatch.Compare(a, b));
        }
    }

    [HarmonyPatch(typeof(DungeonManager), "PlaceTransporterReceivers")]
    internal static class ReceiverPatch
    {
        private static Random stream;
        private static void Prefix(out Random __state)
        {
            __state = stream;
            stream = Determinism.Active ? new Random(Determinism.Layout) : null;
        }

        private static void Finalizer(Random __state) => stream = __state;

        private static int Range(int low, int high) => stream == null ? UnityRandom.Range(low, high) :
            high <= low ? low : stream.Next(low, high);

        internal static int Compare(UnityEngine.Object a, UnityEngine.Object b)
        {
            if (a == b) return 0;
            if (a == null) return -1;
            if (b == null) return 1;
            var x = ((UnityEngine.Component)a).transform.position;
            var y = ((UnityEngine.Component)b).transform.position;
            int order = x.x.CompareTo(y.x);
            if (order == 0) order = x.y.CompareTo(y.y);
            if (order == 0) order = x.z.CompareTo(y.z);
            if (order == 0) order = string.CompareOrdinal(a.name, b.name);
            return order;
        }

        private static UnityEngine.Object[] Order(UnityEngine.Object[] objects)
        {
            if (stream == null) return objects;
            var rooms = DungeonManager.Instance.rooms;
            int Index(UnityEngine.Object item) => Array.IndexOf(rooms,
                item is RoomItem device ? device.roomLocation : item as Room);
            Array.Sort(objects, (a, b) =>
            {
                int result = Index(a).CompareTo(Index(b));
                return result == 0 ? Compare(a, b) : result;
            });
            return objects;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var range = AccessTools.Method(typeof(UnityRandom), "Range", new[] { typeof(int), typeof(int) });
            var find = AccessTools.Method(typeof(UnityEngine.Object), "FindObjectsOfType", new[] { typeof(Type) });
            bool replaced = false, sorted = false;
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(range))
                {
                    instruction.operand = AccessTools.Method(typeof(ReceiverPatch), nameof(Range));
                    replaced = true;
                }
                yield return instruction;
                if (instruction.Calls(find))
                {
                    sorted = true;
                    yield return CodeInstruction.Call(typeof(ReceiverPatch), nameof(Order));
                }
            }
            if (!replaced || !sorted) throw new MissingMethodException("Unknown transporter placement sequence.");
        }
    }
}
