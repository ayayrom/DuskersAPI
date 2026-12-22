using System;
using System.Collections.Generic;
using System.Globalization;

namespace DuskersAPI
{
    public sealed partial class DroneHandle
    {
        public string Note => Fleet.Note(PersistentId);
        public ActionResult SetNote(string text) => IsCurrent ? Fleet.SetNote(PersistentId, text) : World.Stale();
        public FlightRecord[] History => Fleet.History(PersistentId);
        public int DaysDisabled => Native.DaysTraveledWhileDead;
        public float MissionSeconds => Native.TimeInMission;
    }

    public sealed class DroneNoteChange
    {
        public int DroneId { get; }
        public string Before { get; }
        public string After { get; }
        internal DroneNoteChange(int droneId, string before, string after)
        { DroneId = droneId; Before = before; After = after; }
    }

    public enum FlightKind { Mission, Travel }

    public sealed class FlightRecord
    {
        private readonly int[] ids;
        public int[] DroneIds => (int[])ids.Clone();
        public bool Includes(int droneId) => Array.IndexOf(ids, droneId) >= 0;
        public FlightKind Kind { get; }
        public int Day { get; }
        public int DaysTraveled { get; }
        public int ShipId { get; }
        public string ShipName { get; }
        public int SystemId { get; }
        public string SystemName { get; }
        public string MissionId { get; }
        public float MissionSeconds { get; }
        public MissionOutcome? Outcome { get; }
        public int ScrapCollected { get; }

        internal FlightRecord(ContentState entry)
        {
            Kind = (FlightKind)entry.Integer("kind");
            Day = entry.Integer("day");
            DaysTraveled = entry.Integer("days");
            ShipId = entry.Integer("ship", -1);
            ShipName = entry["name"];
            SystemId = entry.Integer("system", -1);
            SystemName = entry["systemName"];
            MissionId = entry["mission"];
            MissionSeconds = entry.Number("seconds");
            ScrapCollected = entry.Integer("scrap");
            if (Kind == FlightKind.Mission) Outcome = (MissionOutcome)entry.Integer("outcome");
            ids = Array.ConvertAll(entry["drones"].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries),
                s => int.Parse(s, CultureInfo.InvariantCulture));
        }
    }

    public static class Fleet
    {
        private const string LogKey = "fleet.flights";
        private static readonly List<FlightRecord> log = new List<FlightRecord>();
        private static readonly Dictionary<int, string> notes = new Dictionary<int, string>();
        private static ModStorage storage;
        private static string serialized;
        private static bool failed;
        public static GameEvent<DroneNoteChange> NoteChanged { get; } = new GameEvent<DroneNoteChange>("fleet.note");
        public static GameEvent<FlightRecord> Recorded { get; } = new GameEvent<FlightRecord>("fleet.flight");
        public static IDrone[] Members => Cargo.Player?.Drones?.ToArray() ?? new IDrone[0];

        public static IDrone Find(int droneId)
        {
            if (World.IsLoaded)
                foreach (var drone in DroneManager.Instance.dronesList)
                    if (drone != null && drone.InternalID == droneId) return drone;
            return Cargo.Player?.Drones?.Find(d => d != null && d.InternalID == droneId);
        }

        private static bool Open()
        {
            if (!Api.IsReady || !GameThread.IsCurrent || Campaign.Id == null) return false;
            if (storage != null && storage.IsCurrent) return true;
            Clear();
            storage = ModStorage.Open(Plugin.PluginId, SaveScope.Campaign);
            return true;
        }

        internal static void Clear()
        {
            notes.Clear();
            log.Clear();
            storage = null;
            serialized = null;
            failed = false;
        }

        private static string NoteKey(int id) => "fleet.note." + id.ToString(CultureInfo.InvariantCulture);
        public static string Note(int droneId)
        {
            if (!Open()) return null;
            if (!notes.TryGetValue(droneId, out string note))
                notes.Add(droneId, note = storage.Read(NoteKey(droneId)) ?? "");
            return note;
        }

        /// <summary>Null or empty removes the campaign note. Names and numbers can change independently.</summary>
        public static ActionResult SetNote(int droneId, string text) => GameActions.Run("fleet.note", droneId, () =>
        {
            if (!Open()) return World.Blocked("Load a campaign.");
            if (Find(droneId) == null) return World.Stale();
            string next = text ?? "";
            string previous = Note(droneId);
            if (previous == next) return ActionResult.Success;
            if (next.Length == 0) storage.Remove(NoteKey(droneId));
            else storage.Write(NoteKey(droneId), next);
            notes[droneId] = next;
            NoteChanged.Raise(new DroneNoteChange(droneId, previous, next));
            return ActionResult.Success;
        });

        public static FlightRecord[] History(int? droneId = null)
        {
            if (!LoadLog()) return new FlightRecord[0];
            return droneId.HasValue ? log.FindAll(f => f.Includes(droneId.Value)).ToArray() : log.ToArray();
        }

        private static bool LoadLog()
        {
            if (!Open() || failed) return false;
            if (serialized != null) return true;
            try
            {
                string data = storage.Read(LogKey) ?? "";
                foreach (var line in data.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var state = ContentState.Parse(line);
                    if (state.Id != Plugin.PluginId + ":flight" || state.Schema != 1)
                        throw new FormatException("Unknown flight record.");
                    log.Add(new FlightRecord(state));
                }
                serialized = data;
                return true;
            }
            catch (Exception error)
            {
                failed = true;
                log.Clear();
                Api.Report(Plugin.PluginId, "fleet.history", error);
                return false;
            }
        }

        internal static void Record(int[] participants, MissionSummary mission, int days, DungeonInfo destination, StarSystemInfo system)
        {
            try
            {
                if (participants.Length == 0 || !LoadLog() || mission != null && mission.CampaignId != storage.ScopeId) return;
                var state = new ContentState(Plugin.PluginId + ":flight");
                state.Set("day", GlobalSettings.GameState?.ThePlayer?.DaysAlive ?? 0);
                state.Set("kind", (int)(mission == null ? FlightKind.Travel : FlightKind.Mission));
                state.Set("days", days);
                state.Set("ship", mission?.ShipId ?? destination?.InternalId ?? -1);
                state["name"] = mission?.ShipName ?? destination?.Name;
                state.Set("system", system?.InternalId ?? -1);
                state["systemName"] = system?.Name;
                state["drones"] = string.Join(",", Array.ConvertAll(participants, id => id.ToString(CultureInfo.InvariantCulture)));
                if (mission != null)
                {
                    state["mission"] = mission.MissionId;
                    state.Set("seconds", mission.Seconds);
                    state.Set("outcome", (int)mission.Outcome);
                    state.Set("scrap", mission.ScrapCollected);
                }
                var flight = new FlightRecord(state);
                string next = serialized + state.Serialize() + "\n";
                storage.Write(LogKey, next);
                serialized = next;
                log.Add(flight);
                Recorded.Raise(flight);
            }
            catch (Exception error) { Api.Report(Plugin.PluginId, "fleet.record", error); }
        }
    }
}
