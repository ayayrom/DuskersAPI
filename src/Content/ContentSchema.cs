using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;

namespace DuskersAPI
{
    public sealed class ContentRow
    {
        internal readonly Dictionary<string, string> Fields = new Dictionary<string, string>(StringComparer.Ordinal);
        public string Path { get; }
        public int Line { get; }
        public int Column { get; }
        public string Name { get; }
        public string OverrideId { get; }
        public int Priority { get; }

        internal ContentRow(string path, XmlReader reader)
        {
            Path = path;
            var pos = (IXmlLineInfo)reader;
            Line = pos.LineNumber;
            Column = pos.LinePosition;
            Name = reader.GetAttribute("id");
            OverrideId = reader.GetAttribute("override");
            string priority = reader.GetAttribute("priority");
            if ((Name == null) == (OverrideId == null) || Name != null && !ContentId.Part(Name) ||
                OverrideId != null && !ContentId.IsValid(OverrideId))
                throw Error("Specify either a local id or a qualified override.");
            if (priority != null)
            {
                if (OverrideId == null || !int.TryParse(priority, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var parsed)) throw Error("Expected an integer priority on an override.");
                Priority = parsed;
            }
        }

        public string this[string key] => Fields.TryGetValue(key, out var value) ? value : null;
        public int Integer(string key) => int.Parse(Fields[key], CultureInfo.InvariantCulture);
        public float Number(string key) => float.Parse(Fields[key], CultureInfo.InvariantCulture);
        public bool Flag(string key) => bool.Parse(Fields[key]);

        internal InvalidDataException Error(string message, Exception cause = null) =>
            new InvalidDataException(Path + "(" + Line + "," + Column + ") " + message, cause);
    }

    /// <summary>Validate flat XML definitions. Missing fields without defaults are required.</summary>
    public sealed class ContentSchema
    {
        private sealed class Field
        {
            internal string Default;
            internal Predicate<string> Accepts;
            internal string Expected;
        }

        private readonly Dictionary<string, Field> fields = new Dictionary<string, Field>(StringComparer.Ordinal);
        private readonly int version;

        public ContentSchema(int version = 1)
        {
            if (version < 1) throw new ArgumentOutOfRangeException(nameof(version));
            this.version = version;
        }

        private ContentSchema Add(string name, string fallback, Predicate<string> test, string expected)
        {
            if (name == "id" || name == "override" || name == "priority")
                throw new ArgumentException("Reserved field " + name);
            XmlConvert.VerifyNCName(name);
            if (fallback != null && !test(fallback)) throw new ArgumentException("Invalid default for " + name);
            fields.Add(name, new Field { Default = fallback, Accepts = test, Expected = expected });
            return this;
        }

        public ContentSchema Text(string name, string fallback = null) =>
            Add(name, fallback, value => true, "text");

        public ContentSchema Reference(string name, string fallback = null) =>
            Add(name, fallback, ContentId.IsValid, "plugin.id:name");

        public ContentSchema Integer(string name, int min, int max, int? fallback = null) =>
            Add(name, fallback?.ToString(CultureInfo.InvariantCulture),
                text => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) &&
                    n >= min && n <= max, "an integer from " + min + " to " + max);

        public ContentSchema Number(string name, float min, float max, float? fallback = null) =>
            Add(name, fallback?.ToString("R", CultureInfo.InvariantCulture),
                text => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) &&
                    n >= min && n <= max && !float.IsInfinity(n), "a number from " + min + " to " + max);

        public ContentSchema Flag(string name, bool? fallback = null) =>
            Add(name, fallback?.ToString(), text => bool.TryParse(text, out _), "true or false");

        public ContentRow[] Read(string path)
        {
            var rows = new List<ContentRow>();
            var settings = new XmlReaderSettings
            {
                XmlResolver = null,
                IgnoreWhitespace = true,
                IgnoreComments = true,
#if NETFRAMEWORK
                ProhibitDtd = true
#else
                DtdProcessing = DtdProcessing.Prohibit
#endif
            };
            try
            {
                using (var stream = File.OpenRead(path))
                using (var reader = XmlReader.Create(stream, settings))
                {
                    if (stream.Length > 4 * 1024 * 1024) throw new InvalidDataException(path + " exceeds 4 MiB.");
                    reader.MoveToContent();
                    if (reader.Name != "content" || reader.AttributeCount != 1 ||
                        reader.GetAttribute("schema") != version.ToString(CultureInfo.InvariantCulture))
                        throw new InvalidDataException(path + "(1,1) Expected content schema " + version + ".");
                    if (!reader.IsEmptyElement)
                    {
                        reader.ReadStartElement();
                        while (reader.MoveToContent() != XmlNodeType.EndElement)
                        {
                            var row = new ContentRow(path, reader);
                            if (reader.NodeType != XmlNodeType.Element || reader.Name != "entry" || !reader.IsEmptyElement)
                                throw row.Error("Expected a self-closing entry.");
                            while (reader.MoveToNextAttribute())
                            {
                                string name = reader.Name;
                                if (name == "id" || name == "override" || name == "priority") continue;
                                if (!fields.TryGetValue(name, out var field)) throw row.Error("Unknown field " + name);
                                if (!field.Accepts(reader.Value)) throw row.Error(name + " expects " + field.Expected);
                                row.Fields.Add(name, reader.Value);
                            }
                            foreach (var pair in fields)
                            {
                                if (row.Fields.ContainsKey(pair.Key)) continue;
                                if (pair.Value.Default == null) throw row.Error("Missing field " + pair.Key);
                                row.Fields.Add(pair.Key, pair.Value.Default);
                            }
                            reader.MoveToElement();
                            rows.Add(row);
                            reader.Read();
                        }
                    }
                    reader.Read();
                    if (reader.MoveToContent() != XmlNodeType.None) throw new InvalidDataException(path + " trailing content.");
                }
                return rows.ToArray();
            }
            catch (XmlException error)
            {
                throw new InvalidDataException(path + "(" + error.LineNumber + "," + error.LinePosition + ") " +
                    error.Message, error);
            }
        }
    }
}
