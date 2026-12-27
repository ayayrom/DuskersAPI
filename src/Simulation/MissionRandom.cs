using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Duskers.EnemyStates;

namespace DuskersAPI
{
    // The installed game's Mono uses a subtractive RNG. The wire representation is
    // fixed-size and never loads an object, an assembly or a field name from a peer.
    internal sealed class RandomState
    {
        private static readonly FieldInfo cursor = AccessTools.Field(typeof(Random), "inext");
        private static readonly FieldInfo offset = AccessTools.Field(typeof(Random), "inextp");
        private static readonly FieldInfo table = AccessTools.Field(typeof(Random), "SeedArray");
        // Checkpoint writes are serialized on the game thread.
        private static readonly byte[] tableBytes = new byte[56 * sizeof(int)];
        private readonly int first, second;
        private readonly int[] values = new int[56];

        private static int[] Values(Random random)
        {
            if (random.GetType() != typeof(Random) || cursor == null || offset == null || table == null ||
                !(table.GetValue(random) is int[] data) || data.Length != 56)
                throw new NotSupportedException("Unsupported game random stream.");
            return data;
        }

        internal static void Write(BinaryWriter w, Random random)
        {
            var data = Values(random);
            w.Write((int)cursor.GetValue(random));
            w.Write((int)offset.GetValue(random));
            if (BitConverter.IsLittleEndian)
            {
                Buffer.BlockCopy(data, 0, tableBytes, 0, tableBytes.Length);
                w.Write(tableBytes);
            }
            else foreach (int n in data) w.Write(n);
        }

        internal RandomState(BinaryReader r)
        {
            first = r.Number(0, 55);
            second = r.Number(1, 55);
            if ((second - first + 55) % 55 != 31) throw new InvalidDataException("Invalid random stream cursors.");
            for (int i = 0; i < values.Length; i++) values[i] = r.Number(0, int.MaxValue - 1);
            if (values[0] != 0) throw new InvalidDataException("Invalid random stream table.");
        }

        internal Random Create()
        {
            var random = new Random(0);
            Apply(random);
            return random;
        }

        internal void Apply(Random random)
        {
            var data = Values(random);
            cursor.SetValue(random, first);
            offset.SetValue(random, second);
            values.CopyTo(data, 0);
        }
    }

    internal static class MissionRandom
    {
        private static readonly FieldInfo scout = StateFields.Field(typeof(ProbeItem), "_randomGenerator");
        internal static readonly Type[] Decisions = {
            typeof(StatePatrolBotScan), typeof(StatePatrolIdle), typeof(StatePatrolChewDoor),
            typeof(StateFlee), typeof(StateSlimeReplicate), typeof(VideoFailManager),
            typeof(BaseDroneUpgrade), typeof(BaseShipUpgrade), typeof(LogManager)
        };
        private static readonly FieldInfo[] fields = Fields();

        private static FieldInfo[] Fields()
        {
            var result = new List<FieldInfo> {
                AccessTools.Field(typeof(EnemyManager), "_random"), AccessTools.Field(typeof(BaseEnemy), "_random"),
                AccessTools.Field(typeof(Drone), "_random"), AccessTools.Field(typeof(GameplayManager), "_random"),
                AccessTools.Field(typeof(DungeonManager), "_random"), AccessTools.Field(typeof(DroneManager), "rndLootableDrones"),
                AccessTools.Field(typeof(EnemyManager), "rndSlime")
            };
            foreach (var type in Decisions)
            {
                var field = AccessTools.Field(type, "_random") ?? throw new MissingFieldException(type.Name, "_random");
                if (!result.Contains(field)) result.Add(field);
            }
            return result.ToArray();
        }

        private static object Target(FieldInfo field)
        {
            if (field.IsStatic) return null;
            if (field.DeclaringType == typeof(GameplayManager)) return GameplayManager.Instance;
            if (field.DeclaringType == typeof(DungeonManager)) return DungeonManager.Instance;
            if (field.DeclaringType == typeof(DroneManager)) return DroneManager.Instance;
            return EnemyManager.Instance;
        }

        internal static void Write(BinaryWriter w)
        {
            w.Write(Determinism.Rolls != null);
            if (Determinism.Rolls != null) RandomState.Write(w, Determinism.Rolls);
            var streams = new List<Random>(fields.Length);
            foreach (var field in fields)
            {
                object target = Target(field);
                var stream = target == null && !field.IsStatic ? null : (Random)field.GetValue(target);
                if (stream == null) { w.Write(-1); continue; }
                int prior = streams.IndexOf(stream);
                if (prior >= 0) { w.Write(prior); continue; }
                w.Write(streams.Count);
                streams.Add(stream);
                RandomState.Write(w, stream);
            }
            SortedDictionary<int, Random> probes = null;
            foreach (var device in Deployables.All)
                if (device.Native is ProbeItem item && !item.Deactivated && !item.IsInSpace &&
                    scout.GetValue(item) is Random random)
                {
                    if (probes == null) probes = new SortedDictionary<int, Random>();
                    probes.Add(device.Key.Number, random);
                }
            w.Size(probes?.Count ?? 0, 1024);
            if (probes == null) return;
            foreach (var pair in probes)
            {
                w.Write(pair.Key);
                RandomState.Write(w, pair.Value);
            }
        }

        internal static void Read(BinaryReader r, List<Action> apply)
        {
            if (r.Flag() != (Determinism.Rolls != null)) throw new InvalidDataException("Different mission random policy.");
            if (Determinism.Rolls != null)
            {
                var state = new RandomState(r);
                apply.Add(() => state.Apply(Determinism.Rolls));
            }
            var streams = new List<Random>();
            foreach (var field in fields)
            {
                int index = r.Number(-1, streams.Count);
                if (index == streams.Count) streams.Add(new RandomState(r).Create());
                var stream = index < 0 ? null : streams[index];
                var target = Target(field);
                if (stream == null && field.Name != "rndSlime" && field.Name != "rndLootableDrones")
                    throw new InvalidDataException("Missing required random stream.");
                if (target == null && !field.IsStatic)
                {
                    if (stream != null) throw new InvalidDataException("Missing manager for random stream.");
                    continue;
                }
                apply.Add(() => field.SetValue(target, stream));
            }
            int count = r.Number(0, 1024);
            var seen = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                int id = r.Number(1, 100000000);
                if (!seen.Add(id) || !(MissionEntities.Resolve(new EntityKey(EntityKind.Deployable, id)) is ProbeItem probe))
                    throw new InvalidDataException("Missing or duplicate scout probe.");
                var stream = new RandomState(r).Create();
                apply.Add(() => scout.SetValue(probe, stream));
            }
        }
    }
}
