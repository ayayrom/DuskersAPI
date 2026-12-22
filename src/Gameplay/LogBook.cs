using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuskersAPI
{
    /// <summary>Set any supplied fields to customize the current ship's generated log header.</summary>
    public sealed class LogHeader
    {
        public DungeonInfo Ship { get; }
        public string Name { get; set; }
        public string Cargo { get; set; }
        public string Directive { get; set; }
        internal LogHeader(DungeonInfo ship) { Ship = ship; }
    }

    /// <summary>Each distinct message is keyed by a namespaced content ID. Reading is explicit.</summary>
    public static class LogBook
    {
        private static readonly ScopedRecord records = new ScopedRecord("logs");
        private const int Tag = -7351;
        private static LogUI active;
        private static string session;
        private static LogEntry open;
        public static GameEvent<LogHeader> Describing { get; } = new GameEvent<LogHeader>("log.header");
        public static GameEvent<LogEntry> Queued { get; } = new GameEvent<LogEntry>("log.queued");
        public static GameEvent<LogEntry> Revealed { get; } = new GameEvent<LogEntry>("log.revealed");
        public static GameEvent<LogEntry> Read { get; } = new GameEvent<LogEntry>("log.read");

        internal static LogHeader Describe()
        {
            var header = new LogHeader(Cargo.Player?.CurrentDockedDungeon);
            Describing.Raise(header);
            return header;
        }

        public static Dictionary<string, string> Fields()
        {
            GameThread.Require();
            var header = Describe();
            return new Dictionary<string, string>
            {
                ["ship"] = header.Name ?? header.Ship?.Name ?? "",
                ["directive"] = header.Directive ?? "",
                ["cargo"] = header.Cargo ?? ""
            };
        }

        public static LogEntry Get(string id) => ContentId.IsValid(id) ? Decode(records.Read()?[id]) : null;
        private static LogEntry Decode(string data) => data == null ? null : new LogEntry(ContentState.Parse(data));

        public static LogEntry[] Queue => List(false);
        public static LogEntry[] History => List(true);
        private static LogEntry[] List(bool history)
        {
            var result = new List<LogEntry>();
            var table = records.Read();
            if (table != null)
                foreach (string key in table.Keys)
                {
                    if (!ContentId.IsValid(key)) continue;
                    var entry = Decode(table[key]);
                    if (history ? entry.ReadCount > 0 : entry.Pending) result.Add(entry);
                }
            result.Sort((a, b) => history ? b.LastRead.CompareTo(a.LastRead) : a.Order.CompareTo(b.Order));
            return result.ToArray();
        }

        public static ActionResult Enqueue(string id, LogTemplate template, int seed = 0,
            IDictionary<string, string> fields = null, int fragments = 1) => GameActions.Run("log.enqueue", id, () =>
        {
            var table = records.Read();
            if (table == null || !ContentId.IsValid(id) || template == null || table[id] != null || fragments < 1 || fragments > 32)
                return ActionResult.Reject("Use an active campaign, unused message ID, template and 1 to 32 fragments.");
            var draft = ScopedRecord.Copy(table);
            int order = checked(table.Integer("total") + 1);
            var entry = template.Create(id, order, seed, fields ?? Fields(), fragments);
            draft.Set("total", order);
            draft[id] = entry.State.Serialize();
            if (!records.Save(table, draft)) return ScopedRecord.Expired();
            Queued.Raise(entry);
            return ActionResult.Success;
        });

        public static ActionResult Discover(string id, int fragment) => GameActions.Run("log.discover", id, () =>
        {
            var table = records.Read();
            var next = Get(id)?.Discover(fragment);
            if (next == null) return ActionResult.Reject("Unknown message or fragment already known or out of range.");
            var draft = ScopedRecord.Copy(table);
            draft[id] = next.State.Serialize();
            if (!records.Save(table, draft)) return ScopedRecord.Expired();
            Journal.Dirty = true;
            Revealed.Raise(next);
            return ActionResult.Success;
        });

        public static ActionResult ShowNext()
        {
            var queue = Queue;
            return queue.Length == 0 ? ActionResult.Reject("No pending messages.") : Show(queue[0].Id);
        }

        public static ActionResult Show(string id) => GameActions.Run("log.show", id, () =>
        {
            var entry = Get(id);
            var ui = LogUI.Instance;
            if (entry == null || ui == null || ui.IsShowing || !Cargo.Available)
                return ActionResult.Reject("Unknown message or log reader unavailable.", ActionStatus.Unavailable);
            var color = entry.Kind == MessageKind.Transmission ? Color.cyan : Color.white;
            ui.ShowWindow(entry.Title, entry.Text, color, Tag, 0.86f);
            active = ui;
            open = entry;
            session = Campaign.Id;
            return ActionResult.Success;
        });

        internal static void Closed(LogUI ui)
        {
            if (open == null || ui != active) return;
            var entry = open;
            active = null;
            open = null;
            if (session != Campaign.Id || ui.Tag != Tag) return;
            var table = records.Read();
            var current = Get(entry.Id);
            if (current == null) return;
            var draft = ScopedRecord.Copy(table);
            int order = checked(table.Integer("reads") + 1);
            var read = current.Read(order);
            // New fragments may have arrived while the player read the older version.
            if (entry.Found != current.Found) read.State["queued"] = "1";
            draft.Set("reads", order);
            draft[entry.Id] = read.State.Serialize();
            if (!records.Save(table, draft)) return;
            Journal.Dirty = true;
            Read.Raise(read);
        }
    }
}
