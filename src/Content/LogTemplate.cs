using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DuskersAPI
{
    public enum MessageKind { ShipLog, Transmission }

    /// <summary>Substitution is single pass. Unknown tokens stay literal.</summary>
    public sealed class LogTemplate
    {
        private readonly string[] variants;
        public string Title { get; }
        public MessageKind Kind { get; }

        public LogTemplate(string title, MessageKind kind, params string[] variants)
        {
            if (string.IsNullOrEmpty(title) || variants == null || variants.Length == 0 ||
                Array.Exists(variants, string.IsNullOrEmpty) || (kind != MessageKind.ShipLog && kind != MessageKind.Transmission))
                throw new ArgumentException("Supply a title, type and at least one message.");
            this.variants = (string[])variants.Clone();
            Title = title;
            Kind = kind;
        }

        public string Generate(int seed, IDictionary<string, string> fields = null)
        {
            string text = variants[new Random(seed).Next(variants.Length)];
            if (fields == null) return text;
            var result = new StringBuilder();
            int start = 0;
            while (start < text.Length)
            {
                int open = text.IndexOf('{', start);
                if (open < 0) break;
                int end = text.IndexOf('}', open + 1);
                if (end < 0) break;
                result.Append(text, start, open - start);
                if (fields.TryGetValue(text.Substring(open + 1, end - open - 1), out var value)) result.Append(value);
                else result.Append(text, open, end - open + 1);
                start = end + 1;
            }
            return result.Append(text, start, text.Length - start).ToString();
        }

        internal LogEntry Create(string id, int order, int seed, IDictionary<string, string> fields, int fragments)
        {
            if (fragments < 1 || fragments > 32) throw new ArgumentOutOfRangeException(nameof(fragments));
            var state = new ContentState(id) { ["title"] = Title, ["body"] = Generate(seed, fields), ["queued"] = "1" };
            state.Set("kind", (int)Kind);
            state.Set("seed", seed);
            state.Set("fragments", fragments);
            state.Set("order", order);
            state["part.1"] = "1";
            return new LogEntry(state);
        }
    }

    public sealed class LogEntry
    {
        internal readonly ContentState State;
        internal LogEntry(ContentState state) { State = state; }
        public string Id => State.Id;
        public string Title => State["title"];
        public int Order => State.Integer("order");
        public MessageKind Kind => (MessageKind)State.Integer("kind");
        public int ReadCount => State.Integer("reads");
        public int LastRead => State.Integer("last");
        public int Fragments => State.Integer("fragments");
        public int Found => State.Integer("found", 1);
        public bool Corrupted => Found < Fragments;
        public bool Pending => State["queued"] == "1";
        public bool Has(int fragment) => fragment >= 1 && fragment <= Fragments &&
            State["part." + fragment.ToString(CultureInfo.InvariantCulture)] != null;
        public string Text
        {
            get
            {
                if (!Corrupted) return State["body"];
                var elements = StringInfo.GetTextElementEnumerator(State["body"]);
                var text = new StringBuilder();
                var known = new bool[Fragments];
                for (int i = 0; i < known.Length; i++) known[i] = Has(i + 1);
                var random = new Random(State.Integer("seed"));
                int part = random.Next(Fragments);
                while (elements.MoveNext())
                {
                    string element = elements.GetTextElement();
                    if (char.IsWhiteSpace(element, 0)) text.Append(element);
                    else
                    {
                        text.Append(known[part] ? element : "#");
                        part = (part + 1) % known.Length;
                    }
                }
                return text.ToString();
            }
        }

        internal LogEntry Discover(int fragment)
        {
            if (fragment < 1 || fragment > Fragments || Has(fragment)) return null;
            var next = ScopedRecord.Copy(State);
            next["part." + fragment.ToString(CultureInfo.InvariantCulture)] = "1";
            next.Set("found", Found + 1);
            next["queued"] = "1";
            return new LogEntry(next);
        }

        internal LogEntry Read(int order)
        {
            var next = ScopedRecord.Copy(State);
            next.Set("last", order);
            next.Set("reads", checked(ReadCount + 1));
            next["queued"] = null;
            return new LogEntry(next);
        }
    }
}
