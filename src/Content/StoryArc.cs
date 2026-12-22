using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    public sealed class StoryObjective
    {
        private readonly string[] next;
        public string Key { get; }
        public string Title { get; }
        public string Text { get; }
        public int Goal { get; }
        public string[] Next => (string[])next.Clone();

        public StoryObjective(string key, string title, string text, int goal = 1, params string[] next)
        {
            if (!ContentId.Part(key) || string.IsNullOrEmpty(title) || goal < 1 || next == null)
                throw new ArgumentException("Supply a step key, a title and a positive goal.");
            Key = key;
            Title = title;
            Text = text ?? "";
            Goal = goal;
            this.next = (string[])next.Clone();
        }
    }

    public sealed class StoryArc
    {
        private readonly Dictionary<string, StoryObjective> objectives = new Dictionary<string, StoryObjective>();
        public StoryObjective First { get; }
        public string Title { get; }
        public StoryObjective Find(string key) => key != null && objectives.TryGetValue(key, out var step) ? step : null;

        public StoryArc(string title, params StoryObjective[] steps)
        {
            if (string.IsNullOrEmpty(title) || steps == null || steps.Length == 0 || steps.Length > 256)
                throw new ArgumentException("Supply a title and 1 to 256 objectives.");
            Title = title;
            foreach (var step in steps)
            {
                if (step == null || objectives.ContainsKey(step.Key)) throw new ArgumentException("Duplicate or missing objective.");
                objectives.Add(step.Key, step);
            }
            First = steps[0];
            var reached = new HashSet<string>();
            Validate(First, new HashSet<string>(), reached);
            if (reached.Count != steps.Length) throw new ArgumentException("Unreachable objective.");
        }

        private void Validate(StoryObjective step, HashSet<string> path, HashSet<string> reached)
        {
            if (step == null) throw new ArgumentException("A branch points at an unknown objective.");
            if (reached.Contains(step.Key)) return;
            if (!path.Add(step.Key)) throw new ArgumentException("An objective cannot lead back to itself.");
            var unique = new HashSet<string>();
            foreach (var key in step.Next)
            {
                if (!unique.Add(key)) throw new ArgumentException("Duplicate branch.");
                Validate(Find(key), path, reached);
            }
            path.Remove(step.Key);
            reached.Add(step.Key);
        }
    }

    /// <summary>An immutable snapshot. The definition resolves again if its provider returns.</summary>
    public sealed class StoryProgress
    {
        internal readonly ContentState State;
        public string Id => State.Id;
        public StoryArc Arc => Stories.Arcs.Get(Id);
        public StoryObjective Current => Arc?.Find(Key);
        public string Key => State["step"];
        public int Count => State.Integer("count");
        public bool IsComplete => State["complete"] == "1";
        public bool AwaitingChoice => !IsComplete && State["choose"] == "1";
        public string[] Choices => AwaitingChoice && Current != null ? Current.Next : new string[0];
        public string[] History => State["path"].Split(',');
        public bool Finished(string key) => ContentId.Part(key) && State["done." + key] == "1";

        internal StoryProgress(ContentState state) { State = state; }
        internal static StoryProgress Begin(string id, StoryArc arc)
        {
            var row = new ContentState(id);
            row["path"] = row["step"] = arc.First.Key;
            return new StoryProgress(row);
        }

        internal StoryProgress Advance(int amount)
        {
            if (Current == null || amount <= 0 || IsComplete || AwaitingChoice) return null;
            var row = ContentState.Parse(State.Serialize());
            int count = (int)Math.Min((long)Count + amount, Current.Goal);
            row.Set("count", count);
            if (count == Current.Goal)
            {
                row["done." + Key] = "1";
                row[Current.Next.Length > 0 ? "choose" : "complete"] = "1";
            }
            return new StoryProgress(row);
        }

        internal StoryProgress Select(string key)
        {
            if (Array.IndexOf(Choices, key) < 0 || Finished(key)) return null;
            var row = ContentState.Parse(State.Serialize());
            row["step"] = key;
            row["path"] += "," + key;
            row["choose"] = row["count"] = null;
            return new StoryProgress(row);
        }
    }

    public sealed class StoryRequest : Cancellable
    {
        public StoryProgress Previous { get; }
        public StoryProgress Proposed { get; }
        public bool Entering => Previous == null || Previous.Key != Proposed.Key;
        internal StoryRequest(StoryProgress prior, StoryProgress proposed) { Previous = prior; Proposed = proposed; }
    }
}
