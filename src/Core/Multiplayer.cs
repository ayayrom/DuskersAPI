using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DuskersAPI
{
    public enum MultiplayerRole { Gameplay, Interface, Cosmetic }

    /// <summary>A plugin's explicit multiplayer policy. Undeclared plugins should be matched as gameplay mods.</summary>
    public sealed class MultiplayerMod
    {
        internal readonly ModContext Owner;
        internal readonly Func<byte[]> Capture;
        internal readonly Func<byte[], Action> Prepare;
        private readonly Func<string> configuration;

        public string Id => Owner.Id;
        public Version Version => Owner.Plugin.Info.Metadata.Version;
        public MultiplayerRole Role { get; }
        public int StateVersion { get; }

        /// <summary>Digest of the opt-in compatibility string and state schema. No settings are read automatically.</summary>
        public string ConfigurationHash
        {
            get
            {
                GameThread.Require();
                Owner.Check();
                if (configuration == null && StateVersion == 0) return "";
                var text = configuration?.Invoke() ?? "";
                if (text.Length > 65536) throw new InvalidOperationException("Compatibility data is too large.");
                var value = StateVersion.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\0" + text;
                using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(value)));
            }
        }

        internal MultiplayerMod(ModContext mod, MultiplayerRole role, Func<string> config, int version,
            Func<byte[]> capture, Func<byte[], Action> prepare)
        {
            Owner = mod;
            Role = role;
            configuration = config;
            StateVersion = version;
            Capture = capture;
            Prepare = prepare;
        }
    }

    /// <summary>Transport-independent mod declarations and bounded, opt-in state exchange on the game thread.</summary>
    public static class Multiplayer
    {
        public const int MaxStateBytes = 131072;
        public const int MaxPluginBytes = 65536;
        private const int Format = 1;
        private static readonly UTF8Encoding utf8 = new UTF8Encoding(false, true);
        private static readonly SortedDictionary<string, MultiplayerMod> mods =
            new SortedDictionary<string, MultiplayerMod>(StringComparer.Ordinal);
        private static bool reading;
        private static int revision;

        /// <summary>Register once per mod. For state sync supply a positive schema version and both callbacks.
        /// Prepare must validate without changing the game and return an assignment that can be repeated.
        /// Do not send secrets or deserialize objects supplied by a peer.</summary>
        public static IDisposable Register(ModContext owner, MultiplayerRole role = MultiplayerRole.Gameplay,
            Func<string> configuration = null, int stateVersion = 0, Func<byte[]> capture = null,
            Func<byte[], Action> prepare = null)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            owner.Check();
            if (!Enum.IsDefined(typeof(MultiplayerRole), role) || stateVersion < 0 ||
                (capture != null) != (stateVersion > 0) || (prepare != null) != (stateVersion > 0) ||
                role != MultiplayerRole.Gameplay && (configuration != null || stateVersion != 0))
                throw new ArgumentException("Only a gameplay mod can declare compatibility settings and versioned state.");
            if (mods.Count >= 128 || string.IsNullOrEmpty(owner.Id) || utf8.GetByteCount(owner.Id) > 128 ||
                mods.ContainsKey(owner.Id)) throw new InvalidOperationException("Invalid or duplicate multiplayer registration.");
            mods.Add(owner.Id, new MultiplayerMod(owner, role, configuration, stateVersion, capture, prepare));
            revision++;
            return owner.OnDispose(() => { mods.Remove(owner.Id); revision++; });
        }

        public static MultiplayerMod Find(string id)
        {
            if (Api.IsReady) GameThread.Require();
            return id != null && mods.TryGetValue(id, out var mod) ? mod : null;
        }

        public static MultiplayerMod[] Registered
        {
            get
            {
                if (Api.IsReady) GameThread.Require();
                var entries = new MultiplayerMod[mods.Count];
                mods.Values.CopyTo(entries, 0);
                return entries;
            }
        }

        private static byte[] ReadLocal(MultiplayerMod mod)
        {
            var data = mod.Capture();
            if (data == null || data.Length > MaxPluginBytes)
                throw new InvalidDataException("Invalid state size for " + mod.Id);
            return data;
        }

        public static byte[] CaptureState()
        {
            using (var buffer = new MemoryStream())
            using (var w = new BinaryWriter(buffer))
            {
                WriteState(w);
                return buffer.ToArray();
            }
        }

        internal static void WriteState(BinaryWriter w)
        {
            GameThread.Require();
            if (reading) throw new InvalidOperationException("Recursive state capture.");
            reading = true;
            try
            {
                var stream = w.BaseStream;
                long start = stream.Position;
                w.Write(Format);
                foreach (var mod in mods.Values)
                {
                    if (mod.StateVersion == 0) continue;
                    byte[] id = utf8.GetBytes(mod.Id);
                    var data = ReadLocal(mod);
                    if (stream.Position - start + 9 + id.Length + data.Length > MaxStateBytes)
                        throw new InvalidDataException("Combined mod state is too large.");
                    w.Write((byte)id.Length);
                    w.Write(id);
                    w.Write(mod.StateVersion);
                    w.Write(data.Length);
                    w.Write(data);
                }
            }
            finally { reading = false; }
        }

        private static Action Check(MultiplayerMod mod, byte[] data) =>
            mod.Prepare(data) ?? throw new InvalidDataException("Invalid state for " + mod.Id);

        /// <summary>Check the complete plugin set and every payload before returning a one-use apply action.
        /// If a callback fails during application, restore previous plugin state in reverse order.</summary>
        public static Action PrepareState(byte[] data)
        {
            GameThread.Require();
            if (data == null || data.Length < 4 || data.Length > MaxStateBytes)
                throw new InvalidDataException("Invalid multiplayer state size.");
            if (reading) throw new InvalidOperationException("Recursive state preparation.");
            var pending = new List<Action>();
            var rollback = new List<Action>();
            int generation = revision, profile = ModdedRun.Generation;
            string mission = Mission.Id;
            reading = true;
            try
            {
                using (var r = new BinaryReader(new MemoryStream(data, false)))
                {
                    if (r.ReadInt32() != Format) throw new InvalidDataException("Unknown multiplayer state version.");
                    foreach (var mod in mods.Values)
                    {
                        if (mod.StateVersion == 0) continue;
                        int count = r.ReadByte();
                        if (count < 1 || count > 128 || utf8.GetString(r.ReadBytes(count)) != mod.Id ||
                            r.ReadInt32() != mod.StateVersion)
                            throw new InvalidDataException("Missing or incompatible state for " + mod.Id);
                        int size = r.ReadInt32();
                        if (size < 0 || size > MaxPluginBytes || size > data.Length - r.BaseStream.Position)
                            throw new InvalidDataException("Invalid state length for " + mod.Id);
                        pending.Add(Check(mod, r.ReadBytes(size)));
                        rollback.Add(Check(mod, (byte[])ReadLocal(mod).Clone()));
                    }
                    if (r.BaseStream.Position != data.Length) throw new InvalidDataException("Unexpected mod state.");
                }
            }
            finally { reading = false; }

            bool applied = false;
            return () =>
            {
                GameThread.Require();
                if (reading || applied || revision != generation || profile != ModdedRun.Generation || mission != Mission.Id)
                    throw new InvalidOperationException("The prepared state has expired.");
                applied = reading = true;
                int i = 0;
                try
                {
                    for (; i < pending.Count; i++) pending[i]();
                }
                catch
                {
                    for (; i >= 0; i--)
                        try { rollback[i](); }
                        catch (Exception error) { Api.Report(Plugin.PluginId, "multiplayer.rollback", error); }
                    throw;
                }
                finally { reading = false; }
            };
        }
    }
}
