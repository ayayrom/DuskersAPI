using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DuskersAPI
{
    [Flags]
    public enum CheckpointParts
    {
        None = 0, Clock = 1, Environment = 2, Drones = 4, Routes = 8, Equipment = 16, Enemies = 32,
        Projectiles = 64, Events = 128, Random = 256, Timers = 512, Mods = 1024, All = 2047
    }

    /// <summary>Versioned mission data. The envelope contains no native objects, type names to instantiate,
    /// callbacks or commands. FromBytes checks the framing. Prepare checks the contents against a live mission.</summary>
    public sealed partial class MissionCheckpoint
    {
        /// <summary>Original format supported by 1.1 plugins. Compilers inline this constant.</summary>
        public const int FormatVersion = 1;
        /// <summary>Highest supported format at runtime. Advertise this value when negotiating with peers.</summary>
        public static int LatestFormatVersion => 2;
        public const int MaxBytes = 4194304;
        private const int Signature = 0x50434B44;
        private const int HeaderBytes = 7 * sizeof(int) + 32;
        private readonly byte[] layout;
        private readonly Dictionary<CheckpointParts, byte[]> blocks;
        /// <summary>Actual format of this checkpoint, including frames received from an older peer.</summary>
        public int DataVersion { get; }
        public CheckpointParts Parts { get; }
        public int UniverseSeed { get; }
        public int Galaxy { get; }
        public int SystemId { get; }
        public int ShipId { get; }

        internal static int VersionFor(CheckpointParts parts, int peerVersion)
        {
            if (peerVersion < FormatVersion) throw new ArgumentOutOfRangeException(nameof(peerVersion));
            if ((parts & (CheckpointParts.Environment | CheckpointParts.Drones | CheckpointParts.Equipment)) == 0)
                return FormatVersion;
            return Math.Min(peerVersion, LatestFormatVersion);
        }

        internal MissionCheckpoint(CheckpointParts parts, int universeSeed, int galaxy, int system, int ship,
            byte[] layout, Dictionary<CheckpointParts, byte[]> blocks, int? version = null)
        {
            // Keep unchanged section sets usable by 1.1 peers. A decoded frame
            // always retains its original version, including legacy ship state.
            DataVersion = version ?? VersionFor(parts, LatestFormatVersion);
            Parts = parts;
            UniverseSeed = universeSeed;
            Galaxy = galaxy;
            SystemId = system;
            ShipId = ship;
            this.layout = layout;
            this.blocks = blocks;
        }

        private static IEnumerable<CheckpointParts> Sections(CheckpointParts parts)
        {
            if (parts == CheckpointParts.None || (parts & ~CheckpointParts.All) != 0)
                throw new InvalidDataException("Unknown or empty checkpoint section set.");
            for (int bit = 1; bit <= (int)CheckpointParts.All; bit <<= 1)
                if (((int)parts & bit) != 0) yield return (CheckpointParts)bit;
        }

        private static void WriteHeader(BinaryWriter w, int version, CheckpointParts parts,
            int seed, int galaxy, int system, int ship, byte[] fingerprint)
        {
            w.Write(Signature);
            w.Write(version);
            w.Write((int)parts);
            w.Write(seed);
            w.Write(galaxy);
            w.Write(system);
            w.Write(ship);
            w.Write(fingerprint);
        }

        public byte[] ToBytes()
        {
            using (var buffer = new MemoryStream())
            using (var w = new BinaryWriter(buffer))
            {
                WriteHeader(w, DataVersion, Parts, UniverseSeed, Galaxy, SystemId, ShipId, layout);
                foreach (var part in Sections(Parts))
                {
                    byte[] block = blocks[part];
                    if (block.Length == 0 || buffer.Length + 4 + block.Length > MaxBytes)
                        throw new InvalidDataException("Checkpoint exceeds the supported size.");
                    w.Write(block.Length);
                    w.Write(block);
                }
                return buffer.ToArray();
            }
        }

        public static MissionCheckpoint FromBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length > MaxBytes || bytes.Length < 65)
                throw new InvalidDataException("Invalid mission checkpoint size.");
            using (var r = new BinaryReader(new MemoryStream(bytes, false)))
            {
                if (r.ReadInt32() != Signature)
                    throw new InvalidDataException("Unsupported mission checkpoint format.");
                int version = r.Number(FormatVersion, LatestFormatVersion);
                var parts = (CheckpointParts)r.ReadInt32();
                int seed = r.ReadInt32(), galaxy = r.ReadInt32(), system = r.ReadInt32(), ship = r.ReadInt32();
                var layout = r.Bytes(32);
                var blocks = new Dictionary<CheckpointParts, byte[]>();
                foreach (var part in Sections(parts))
                {
                    int max = part == CheckpointParts.Mods ? Multiplayer.MaxStateBytes : MaxBytes;
                    blocks.Add(part, r.Bytes(r.Number(1, max)));
                }
                r.End();
                return new MissionCheckpoint(parts, seed, galaxy, system, ship, layout, blocks, version);
            }
        }
    }

    internal static class CheckpointIO
    {
        private static readonly UTF8Encoding utf8 = new UTF8Encoding(false, true);

        internal static byte[] Bytes(this BinaryReader r, int count)
        {
            if (count < 0 || count > r.BaseStream.Length - r.BaseStream.Position)
                throw new InvalidDataException("Truncated checkpoint section.");
            return r.ReadBytes(count);
        }

        internal static int Number(this BinaryReader r, int min = 0, int max = int.MaxValue)
        {
            int n = r.ReadInt32();
            if (n < min || n > max) throw new InvalidDataException("Checkpoint integer outside valid range.");
            return n;
        }

        internal static bool Flag(this BinaryReader r)
        {
            byte value = r.ReadByte();
            if (value > 1) throw new InvalidDataException("Invalid checkpoint flag.");
            return value == 1;
        }

        internal static T Choice<T>(this BinaryReader r) where T : struct
        {
            int value = r.ReadInt32();
            if (!Enum.IsDefined(typeof(T), value)) throw new InvalidDataException("Invalid " + typeof(T).Name + ".");
            return (T)(object)value;
        }

        internal static float Real(this BinaryReader r, float min = -1000000, float max = 1000000)
        {
            float f = r.ReadSingle();
            if (!(f >= min && f <= max)) throw new InvalidDataException("Invalid checkpoint number.");
            return f;
        }

        internal static void Size(this BinaryWriter w, int count, int max)
        {
            if (count < 0 || count > max) throw new InvalidDataException("Checkpoint collection is too large.");
            w.Write(count);
        }

        internal static void Label(this BinaryWriter w, string value)
        {
            byte[] bytes = utf8.GetBytes(value ?? "");
            w.Size(bytes.Length, 512);
            w.Write(bytes);
        }

        internal static string Label(this BinaryReader r) => utf8.GetString(r.Bytes(r.Number(0, 512)));

        internal static void End(this BinaryReader r)
        {
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("Unexpected checkpoint data.");
        }
    }
}
