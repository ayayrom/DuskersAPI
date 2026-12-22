using System;

namespace DuskersAPI
{
    public static partial class Stories
    {
        static partial void Refresh();
        private static readonly ScopedRecord records = new ScopedRecord("stories");
        public static ContentRegistry<StoryArc> Arcs { get; } = new ContentRegistry<StoryArc>();
        public static GameEvent<StoryRequest> Changing { get; } = new GameEvent<StoryRequest>("story.changing");
        public static GameEvent<StoryProgress> Changed { get; } = new GameEvent<StoryProgress>("story.changed");
        public static GameEvent<StoryProgress> ObjectiveCompleted { get; } = new GameEvent<StoryProgress>("story.objective");
        public static GameEvent<StoryProgress> Completed { get; } = new GameEvent<StoryProgress>("story.completed");

        public static StoryProgress Get(string id) => ContentId.IsValid(id) ? Decode(records.Read()?[id]) : null;
        private static StoryProgress Decode(string data) => data == null ? null : new StoryProgress(ContentState.Parse(data));

        public static StoryProgress[] All
        {
            get
            {
                var table = records.Read();
                return table == null ? new StoryProgress[0] : Array.ConvertAll(table.Keys, key => Decode(table[key]));
            }
        }

        public static ActionResult Start(string id) => Edit(id, (prior, arc) =>
            prior != null ? null : StoryProgress.Begin(id, arc));
        public static ActionResult Advance(string id, int amount = 1) => Edit(id, (prior, arc) => prior?.Advance(amount));
        public static ActionResult Choose(string id, string key) => Edit(id, (prior, arc) => prior?.Select(key));

        /// <summary>Count matching events only while this objective is active.</summary>
        public static IDisposable Count<T>(ModContext owner, GameEvent<T> source, string id, string key, Predicate<T> filter = null)
        {
            if (source == null || !ContentId.IsValid(id) || !ContentId.Part(key))
                throw new ArgumentException("Supply an event, story ID and objective key.");
            return source.Subscribe(owner, item =>
            {
                if (filter != null && !filter(item)) return;
                var current = Get(id);
                if (current?.Current?.Key == key && !current.Finished(key)) Advance(id);
            });
        }

        private static ActionResult Edit(string id, Func<StoryProgress, StoryArc, StoryProgress> edit) =>
            GameActions.Run("story.edit." + id, id, () =>
            {
                var table = records.Read();
                var arc = ContentId.IsValid(id) ? Arcs.Get(id) : null;
                if (table == null || arc == null) return ActionResult.Reject("No campaign or story definition.", ActionStatus.Unavailable);
                var prior = Decode(table[id]);
                var next = edit(prior, arc);
                if (next?.Current == null) return ActionResult.Reject("Invalid story transition.");
                var request = new StoryRequest(prior, next);
                Changing.Raise(request);
                if (request.IsCancelled) return ActionResult.Reject(request.Reason, ActionStatus.Cancelled);
                var draft = ScopedRecord.Copy(table);
                draft[id] = next.State.Serialize();
                if (Arcs.Get(id) != arc || !records.Save(table, draft)) return ScopedRecord.Expired();
                Refresh();
                Changed.Raise(next);
                if (!request.Entering && next.Finished(next.Key)) ObjectiveCompleted.Raise(next);
                if (next.IsComplete) Completed.Raise(next);
                return ActionResult.Success;
            });
    }
}
