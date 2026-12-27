using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

namespace DuskersAPI
{
    public sealed partial class MissionCheckpoint
    {
        private static string layoutMission;
        private static byte[] fingerprint, deviceFingerprint;
        private static bool busy;
        public static bool Restoring { get; private set; }

        private static void RequireMission()
        {
            GameThread.Require();
            if (!World.IsLoaded || !Api.Supports("checkpoints") || DungeonManager.Instance == null ||
                GameplayManager.Instance == null || DroneManager.Instance == null)
                throw new InvalidOperationException("A loaded mission with checkpoint support is required.");
            if (Restoring || busy) throw new InvalidOperationException("Nested mission checkpoint operation.");
        }

        private static byte[] Layout(int version)
        {
            if (layoutMission != Mission.Id)
            {
                layoutMission = Mission.Id;
                fingerprint = deviceFingerprint = null;
            }
            var cached = version == 1 ? fingerprint : deviceFingerprint;
            if (cached != null) return cached;
            using (var buffer = new MemoryStream())
            using (var w = new BinaryWriter(buffer))
            using (var hash = SHA256.Create())
            {
                w.Label(Api.GameVersion);
                w.Write(Determinism.Seed ?? 0);
                var rooms = World.Rooms;
                w.Size(rooms.Length, 1024);
                foreach (var room in rooms)
                {
                    w.Write(room.IsBoardingVessel);
                    // The docking vessel moves during a mission.
                    if (!room.IsBoardingVessel) Point(w, room.Center);
                    Point(w, room.Bounds.size);
                }
                var doors = World.Doors;
                w.Size(doors.Length, 2048);
                foreach (var door in doors)
                {
                    w.Write(door.IsAirlock);
                    Point(w, door.Position);
                }
                if (version == 1) return fingerprint = hash.ComputeHash(buffer.ToArray());
                // Matching room geometry alone does not imply identical slot keys.
                // Include the fixed devices in the exact order used by MissionEntities.
                foreach (var device in MissionEntities.DeviceLayout())
                {
                    w.Label(device.GetType().Name);
                    w.Reference(device.roomLocation, false);
                    if (!device.roomLocation.boardingVessel) Point(w, device.transform.position);
                }
                return deviceFingerprint = hash.ComputeHash(buffer.ToArray());
            }
        }

        private static void Point(BinaryWriter w, Vector3 p)
        {
            w.Write(Mathf.RoundToInt(p.x * 100));
            w.Write(Mathf.RoundToInt(p.y * 100));
        }

        private static int SystemNumber => GlobalSettings.GameStateIsLoaded ?
            GlobalSettings.GameState.ThePlayer?.CurrentStarSystem?.InternalId ?? 0 : 0;
        private static int ShipNumber => GlobalSettings.GameStateIsLoaded ?
            GlobalSettings.GameState.ThePlayer?.CurrentDockedDungeon?.InternalId ?? 0 : 0;

        public static MissionCheckpoint Capture(CheckpointParts parts = CheckpointParts.All) =>
            CaptureForPeer(parts, LatestFormatVersion);

        /// <summary>Capture using a format supported by both peers. Pass the receiver's highest supported
        /// version. A format 1 transfer omits the extended ship, drone and equipment state.</summary>
        public static MissionCheckpoint CaptureForPeer(CheckpointParts parts, int peerVersion)
        {
            RequireMission();
            int version = VersionFor(parts, peerVersion);
            busy = true;
            try
            {
                var data = new Dictionary<CheckpointParts, byte[]>();
                long length = HeaderBytes;
                foreach (var part in Sections(parts))
                {
                    byte[] bytes = Save(part, version >= 2);
                    length += 4 + bytes.Length;
                    if (length > MaxBytes) throw new InvalidDataException("Mission checkpoint is too large.");
                    data.Add(part, bytes);
                }
                return new MissionCheckpoint(parts, Campaign.UniverseSeed, GalaxySaveFile.CurrentGalaxyID,
                    SystemNumber, ShipNumber, Layout(version), data, version);
            }
            finally { busy = false; }
        }

        /// <summary>Append the same bytes as Capture(parts).ToBytes() to a writer at the end of
        /// a MemoryStream. Returns the byte count and leaves the writer open.</summary>
        public static int CaptureTo(BinaryWriter writer, CheckpointParts parts = CheckpointParts.All)
        {
            if (writer == null) throw new ArgumentNullException(nameof(writer));
            if (!(writer.BaseStream is MemoryStream stream) || stream.Position != stream.Length)
                throw new ArgumentException("Expected a writer at the end of a memory stream.", nameof(writer));
            RequireMission();
            int version = VersionFor(parts, LatestFormatVersion);
            long start = stream.Position;
            busy = true;
            try
            {
                // Capture sections in the same order as CaptureForPeer, including
                // mod callbacks before sampling the campaign and layout.
                stream.Position += HeaderBytes;
                foreach (var part in Sections(parts))
                {
                    long sizeAt = stream.Position;
                    writer.Write(0);
                    WriteSection(writer, part, version >= 2);
                    long end = stream.Position;
                    long size = end - sizeAt - sizeof(int);
                    if (size <= 0 || end - start > MaxBytes)
                        throw new InvalidDataException("Checkpoint exceeds the supported size.");
                    stream.Position = sizeAt;
                    writer.Write((int)size);
                    stream.Position = end;
                }
                stream.Position = start;
                WriteHeader(writer, version, parts, Campaign.UniverseSeed, GalaxySaveFile.CurrentGalaxyID,
                    SystemNumber, ShipNumber, Layout(version));
                stream.Position = stream.Length;
                return (int)(stream.Length - start);
            }
            catch
            {
                stream.SetLength(start);
                stream.Position = start;
                throw;
            }
            finally { busy = false; }
        }

        private static byte[] Save(CheckpointParts part, bool extended)
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                WriteSection(w, part, extended);
                return stream.ToArray();
            }
        }

        private static void WriteSection(BinaryWriter w, CheckpointParts part, bool extended)
        {
            switch (part)
            {
                case CheckpointParts.Clock:
                    w.Write(GlobalSettings.MissionStarted);
                    w.Write(MissionControl.Seconds);
                    w.Write(MissionControl.Speed);
                    w.Write(MissionControl.IsPaused);
                    break;
                case CheckpointParts.Environment:
                    EnvironmentState.Write(w);
                    if (extended) ShipCheckpoint.WriteEnvironment(w);
                    break;
                case CheckpointParts.Drones: ActorState.WriteDrones(w, extended); break;
                case CheckpointParts.Routes: Navigation.WriteRoutes(w); break;
                case CheckpointParts.Equipment: EquipmentCheckpoint.Write(w, extended); break;
                case CheckpointParts.Enemies: ActorState.WriteEnemies(w); break;
                case CheckpointParts.Projectiles: Combat.WriteFlights(w); break;
                case CheckpointParts.Events: EventCheckpoint.Write(w); break;
                case CheckpointParts.Random: MissionRandom.Write(w); break;
                case CheckpointParts.Mods: Multiplayer.WriteState(w); break;
                case CheckpointParts.Timers: Hazards.WriteTimers(w); DoorTimers.WriteTimers(w); MicrophoneFaults.WriteTimers(w); break;
                default: throw new InvalidDataException("Unknown checkpoint section.");
            }
        }

        private void CheckLocation()
        {
            if (UniverseSeed != Campaign.UniverseSeed || Galaxy != GalaxySaveFile.CurrentGalaxyID ||
                SystemId != SystemNumber || ShipId != ShipNumber)
                throw new InvalidDataException("The checkpoint belongs to a different mission.");
            var current = Layout(DataVersion);
            for (int i = 0; i < current.Length; i++)
                if (layout[i] != current[i]) throw new InvalidDataException("Mission layout mismatch.");
        }

        /// <summary>Resolve live references and validate all selected data before changing any game state.
        /// None selects every captured section. Invoke the returned action once, in the same frame.
        /// Reconcile dynamic actors and equipment before preparing a checkpoint on a new instance.</summary>
        public Action Prepare(CheckpointParts parts = CheckpointParts.None)
        {
            RequireMission();
            if (parts == CheckpointParts.None) parts = Parts;
            if ((Parts & parts) != parts) throw new InvalidDataException("Missing requested checkpoint sections.");
            string mission = Mission.Id;
            int frame = Time.frameCount, profile = ModdedRun.Generation;
            var apply = new List<Action>();
            busy = true;
            try
            {
                CheckLocation();
                foreach (var part in Sections(parts))
                {
                    if (part == CheckpointParts.Mods)
                    {
                        // Third-party code can reject its own data. Finish any rollback
                        // before changing native state.
                        apply.Insert(0, Multiplayer.PrepareState(blocks[part]));
                        continue;
                    }
                    using (var r = new BinaryReader(new MemoryStream(blocks[part], false)))
                    {
                        ReadSection(part, r, apply);
                        r.End();
                    }
                }
            }
            finally { busy = false; }
            bool used = false;
            return () =>
            {
                RequireMission();
                if (used || mission != Mission.Id || frame != Time.frameCount || profile != ModdedRun.Generation)
                    throw new InvalidOperationException("Prepared checkpoint has expired.");
                CheckLocation();
                used = Restoring = true;
                try { foreach (var action in apply) action(); }
                finally { Restoring = false; }
            };
        }

        private void ReadSection(CheckpointParts part, BinaryReader r, List<Action> apply)
        {
            switch (part)
            {
                case CheckpointParts.Clock:
                    if (r.Flag() != GlobalSettings.MissionStarted)
                        throw new InvalidDataException("Start status differs from the checkpoint.");
                    float seconds = r.Real(0, MissionControl.MaxSeconds), speed = r.Real(0, MissionControl.MaxSpeed);
                    bool paused = r.Flag();
                    if (speed <= 0 && !paused) throw new InvalidDataException("Invalid active simulation speed.");
                    apply.Add(() => MissionControl.RestoreClock(seconds, speed, paused));
                    break;
                case CheckpointParts.Environment:
                    EnvironmentState.Read(r, apply);
                    if (DataVersion >= 2) ShipCheckpoint.ReadEnvironment(r, apply);
                    break;
                case CheckpointParts.Drones: ActorState.ReadDrones(r, apply, DataVersion >= 2); break;
                case CheckpointParts.Routes: Navigation.ReadRoutes(r, apply); break;
                case CheckpointParts.Equipment: EquipmentCheckpoint.Read(r, apply, DataVersion >= 2); break;
                case CheckpointParts.Enemies: ActorState.ReadEnemies(r, apply); break;
                case CheckpointParts.Projectiles: Combat.ReadFlights(r, apply); break;
                case CheckpointParts.Events: EventCheckpoint.Read(r, apply); break;
                case CheckpointParts.Random: MissionRandom.Read(r, apply); break;
                case CheckpointParts.Timers: Hazards.ReadTimers(r, apply); DoorTimers.ReadTimers(r, apply); MicrophoneFaults.ReadTimers(r, apply); break;
                default: throw new InvalidDataException("Unknown checkpoint section.");
            }
        }

        public ActionResult Restore(CheckpointParts parts = CheckpointParts.None) =>
            GameActions.Run("mission.restore", this, () =>
            {
                Prepare(parts)();
                return ActionResult.Success;
            });
    }
}
