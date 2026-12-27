using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DuskersAPI;

internal static class MultiplayerTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Reject<T>(Action callback) where T : Exception
    {
        try { callback(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    internal static void Contracts(ModContext a, ModContext b)
    {
        int first = 5, second = 7;
        string config = "ships=three";
        bool fail = false;
        Action Validate(byte[] bytes, Action<int> set)
        {
            if (bytes.Length != 1 || bytes[0] > 10) throw new InvalidDataException();
            return () => set(bytes[0]);
        }
        Check(Api.Supports("multiplayer"), "Missing multiplayer capability");
        Reject<ArgumentException>(() => Multiplayer.Register(a, MultiplayerRole.Cosmetic, () => config));
        Reject<ArgumentException>(() => Multiplayer.Register(b, stateVersion: 1, capture: () => new byte[1]));
        using (Multiplayer.Register(b, MultiplayerRole.Interface))
        {
            Check(Multiplayer.Find(b.Id).Role == MultiplayerRole.Interface &&
                Multiplayer.CaptureState().Length == 4, "Interface plugin sent gameplay state");
            Reject<InvalidOperationException>(() => Multiplayer.Register(b));
        }
        using var stateA = Multiplayer.Register(a, configuration: () => config, stateVersion: 3,
            capture: () => new[] { (byte)first }, prepare: bytes => Validate(bytes, value => first = value));
        using var stateB = Multiplayer.Register(b, stateVersion: 1, capture: () => new[] { (byte)second },
            prepare: bytes => Validate(bytes, value =>
            {
                second = value;
                if (fail && value == 7) throw new InvalidOperationException("Apply failed");
            }));
        var data = Multiplayer.CaptureState();
        using (var buffer = new MemoryStream())
        using (var writer = new BinaryWriter(buffer))
        {
            writer.Write(new byte[Multiplayer.MaxStateBytes]);
            Multiplayer.WriteState(writer);
            Check(buffer.ToArray().Skip(Multiplayer.MaxStateBytes).SequenceEqual(data),
                "Embedded mod state must have independent size limits and identical framing");
        }
        string hash = Multiplayer.Find(a.Id).ConfigurationHash;
        Check(!Encoding.UTF8.GetString(data).Contains(config) && hash.Length > 10 && hash != config, "Configuration disclosure");
        config = "ships=four";
        Check(hash != Multiplayer.Find(a.Id).ConfigurationHash &&
            Multiplayer.Registered.Select(m => m.Id).SequenceEqual(new[] { a.Id, b.Id }), "Manifest order or configuration");
        first = 9;
        second = 10;
        var invalid = (byte[])data.Clone();
        invalid[^1] = 11;
        Reject<InvalidDataException>(() => Multiplayer.PrepareState(invalid));
        Reject<InvalidDataException>(() => Multiplayer.PrepareState(data.Append((byte)0).ToArray()));
        Reject<InvalidDataException>(() => Multiplayer.PrepareState(new byte[Multiplayer.MaxStateBytes + 1]));
        Check(first == 9 && second == 10, "Validation applied partial state");
        fail = true;
        Reject<InvalidOperationException>(Multiplayer.PrepareState(data));
        Check(first == 9 && second == 10, "Failed state application did not roll back");
        fail = false;
        var apply = Multiplayer.PrepareState(data);
        apply();
        Check(first == 5 && second == 7, "Mod state round trip");
        Reject<InvalidOperationException>(apply);
        var stale = Multiplayer.PrepareState(data);
        stateB.Dispose();
        Reject<InvalidOperationException>(stale);
        Reject<InvalidDataException>(() => Multiplayer.PrepareState(data));
        using var replacement = Multiplayer.Register(b, stateVersion: 2, capture: () => new byte[Multiplayer.MaxPluginBytes + 1],
            prepare: _ => () => { });
        Reject<InvalidDataException>(() => Multiplayer.PrepareState(data));
        Reject<InvalidDataException>(() => Multiplayer.CaptureState());
        Envelope();
        Console.WriteLine("Multiplayer contracts, rollback and bounded checkpoint decoding passed.");
    }

    private static void Envelope()
    {
        const CheckpointParts mask = CheckpointParts.Clock | CheckpointParts.Mods;
        Check(MissionCheckpoint.FormatVersion == 1 && MissionCheckpoint.LatestFormatVersion == 2 &&
            MissionCheckpoint.VersionFor(mask, 2) == 1 &&
            MissionCheckpoint.VersionFor(CheckpointParts.All, 1) == 1 &&
            MissionCheckpoint.VersionFor(CheckpointParts.All, int.MaxValue) == 2, "Checkpoint negotiation");
        Reject<ArgumentOutOfRangeException>(() => MissionCheckpoint.VersionFor(mask, 0));
        var checkpoint = new MissionCheckpoint(mask, 83, 1, 3, 5, new byte[32],
            new Dictionary<CheckpointParts, byte[]> {
                [CheckpointParts.Clock] = new byte[] { 2, 3 },
                [CheckpointParts.Mods] = new byte[] { 4, 5, 6 }
            });
        byte[] bytes = checkpoint.ToBytes();
        var copy = MissionCheckpoint.FromBytes(bytes);
        Check(copy.DataVersion == 1 && copy.Parts == mask && copy.UniverseSeed == 83 && copy.Galaxy == 1 &&
            copy.SystemId == 3 && copy.ShipId == 5 && copy.ToBytes().SequenceEqual(bytes), "Checkpoint framing");
        foreach (var part in new[] { CheckpointParts.Environment, CheckpointParts.Drones, CheckpointParts.Equipment })
        {
            var ship = new MissionCheckpoint(part, 83, 1, 3, 5, new byte[32],
                new Dictionary<CheckpointParts, byte[]> { [part] = new byte[] { 4, 5, 6 } });
            var frame = ship.ToBytes();
            Check(ship.DataVersion == 2 && MissionCheckpoint.FromBytes(frame).DataVersion == 2,
                "Extended checkpoint has no format version");
            frame[4] = 1;
            var legacy = MissionCheckpoint.FromBytes(frame);
            Check(legacy.DataVersion == 1 && legacy.ToBytes().SequenceEqual(frame), "Legacy frame was silently upgraded");
            frame[4] = 0;
            Reject<InvalidDataException>(() => MissionCheckpoint.FromBytes(frame));
            frame[4] = (byte)(MissionCheckpoint.LatestFormatVersion + 1);
            Reject<InvalidDataException>(() => MissionCheckpoint.FromBytes(frame));
        }
        for (int length = 0; length < bytes.Length; length++)
        {
            try { MissionCheckpoint.FromBytes(bytes.Take(length).ToArray()); }
            catch (Exception error) when (error is EndOfStreamException or InvalidDataException) { continue; }
            throw new Exception("Accepted a truncated checkpoint");
        }
        foreach (int index in new[] { 0, 4, 8, 60, 66 })
        {
            var corrupt = (byte[])bytes.Clone();
            Array.Copy(BitConverter.GetBytes(int.MaxValue), 0, corrupt, index, 4);
            Reject<InvalidDataException>(() => MissionCheckpoint.FromBytes(corrupt));
        }
        Reject<InvalidDataException>(() => MissionCheckpoint.FromBytes(bytes.Append((byte)0).ToArray()));
        Reject<InvalidDataException>(() => MissionCheckpoint.FromBytes(new byte[MissionCheckpoint.MaxBytes + 1]));
        bytes[^1]++;
        Check(!copy.ToBytes().SequenceEqual(bytes), "Caller could mutate decoded data");
        using var reader = new BinaryReader(new MemoryStream(BitConverter.GetBytes(float.NaN)));
        Reject<InvalidDataException>(() => reader.Real());
        using var flag = new BinaryReader(new MemoryStream(new byte[] { 2 }));
        Reject<InvalidDataException>(() => flag.Flag());
    }

    internal static void Profiles(string root)
    {
        var id = Guid.NewGuid();
        string slot = Path.Combine(root, "test-sessions", id.ToString("N"));
        var solo = ModStorage.Open("late", SaveScope.Profile);
        solo.Write("owner", "solo");
        string warning = ModdedRun.CompatibilityWarning;
        foreach (string name in new[] { "..", "../escape", "C:", "data", "aux", "nested/slot", "a\\b", "", "LPT1" })
            Reject<ArgumentException>(() => ModdedRun.Enter(name, id));
        Reject<ArgumentException>(() => ModdedRun.Enter("test-sessions", Guid.Empty));
        Check(solo.IsCurrent, "Invalid request invalidated solo handles");
        ModStorage scoped;
        using (ModdedRun.Enter("test-sessions", id))
        {
            Check(ModdedRun.RootDirectory == root && ModdedRun.ProfileDirectory == slot &&
                GameFileHelper.GetBaseGameFileLocation() == slot && !solo.IsCurrent, "Split native and API profiles");
            Reject<InvalidOperationException>(() => solo.Write("owner", "stale"));
            Reject<InvalidOperationException>(() => ModdedRun.Enter("test-sessions", Guid.NewGuid()));
            scoped = ModStorage.Open("late", SaveScope.Profile);
            Check(scoped.Read("owner") == null, "Inherited solo state");
            scoped.Write("owner", "session");
        }
        Check(!solo.IsCurrent && !scoped.IsCurrent && ModdedRun.ProfileDirectory == root &&
            ModdedRun.CompatibilityWarning == warning &&
            ModStorage.Open("late", SaveScope.Profile).Read("owner") == "solo",
            "Failed to restore original profile metadata");
        using (ModdedRun.Enter("test-sessions", id))
        {
            Check(!scoped.IsCurrent && !Directory.Exists(slot + "-Backups") &&
                ModStorage.Open("late", SaveScope.Profile).Read("owner") == "session", "Slot state or stale handle");
        }
        Console.WriteLine("Session profile isolation, resumption and storage generation checks passed.");
    }
}
