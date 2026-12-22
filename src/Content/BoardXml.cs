using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;

namespace DuskersAPI
{
    public sealed partial class ShipBoard
    {
        /// <summary>Serialize the editable layout using Duskers' Board/Objects format.</summary>
        public string ToXml()
        {
            var xml = new XmlDocument();
            var objects = Child(Child(xml, "Board"), "Objects");
            WriteMetadata(objects, Metadata);
            foreach (var p in parts)
            {
                var node = Child(objects, "Obj");
                node.SetAttribute("type", p.Kind.ToString());
                node.SetAttribute("id", p.Id);
                node.SetAttribute("posX", XmlConvert.ToString(p.X));
                node.SetAttribute("posY", XmlConvert.ToString(p.Y));
                node.SetAttribute("sizeX", XmlConvert.ToString(p.Width));
                node.SetAttribute("sizeY", XmlConvert.ToString(p.Height));
                if (p.Kind == BoardKind.Room) node.SetAttribute("powerInletIdx", XmlConvert.ToString(p.PowerGrid));
                else
                {
                    if (p.Kind == BoardKind.Corridor)
                    {
                        node.SetAttribute("length", "2");
                        node.SetAttribute("layout", p.Vertical ? "Vert" : "Horiz");
                        node.SetAttribute("isStartingAirlock", XmlConvert.ToString(p.StartingAirlock));
                    }
                    var joins = Child(node, "Joins");
                    if (p.First != null) Join(joins, p.First, "0");
                    if (p.Second != null) Join(joins, p.Second, "1");
                }
                WriteMetadata(node, p.Metadata);
            }
            return xml.OuterXml;
        }

        private static XmlElement Child(XmlNode parent, string name)
        {
            var node = (parent.OwnerDocument ?? (XmlDocument)parent).CreateElement(name);
            parent.AppendChild(node);
            return node;
        }

        private static void Join(XmlElement joins, string room, string side)
        {
            var obj = Child(joins, "Obj");
            obj.SetAttribute("type", "Room");
            obj.SetAttribute("id", room);
            obj.SetAttribute("side", side);
        }

        private static void WriteMetadata(XmlElement parent, Dictionary<string, string> fields)
        {
            if (fields.Count == 0) return;
            var meta = Child(parent, "Meta");
            foreach (var pair in fields)
            {
                var node = Child(meta, "Data");
                node.SetAttribute("name", pair.Key);
                node.SetAttribute("value", pair.Value);
            }
        }

        private static void ReadMetadata(XmlElement parent, Dictionary<string, string> fields)
        {
            foreach (XmlElement node in parent.SelectNodes("Meta/Data"))
                fields.Add(node.GetAttribute("name"), node.GetAttribute("value"));
        }

        private static int Number(XmlElement node, string key, int fallback = -1)
        {
            if (!node.HasAttribute(key) && fallback != -1) return fallback;
            if (int.TryParse(node.GetAttribute(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                return value;
            throw new InvalidDataException("Invalid board attribute: " + key);
        }

        /// <summary>Read into an editable draft. Call Validate before use.</summary>
        public static ShipBoard FromXml(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 2 * 1024 * 1024 ||
                text.IndexOf("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new InvalidDataException("Expected board XML without a DTD, up to 2 MiB of characters.");
            var xml = new XmlDocument { XmlResolver = null };
            xml.LoadXml(text);
            var objects = xml.SelectSingleNode("/Board/Objects") as XmlElement;
            if (objects == null) throw new InvalidDataException("Missing Board/Objects.");
            var board = new ShipBoard();
            ReadMetadata(objects, board.Metadata);
            foreach (XmlElement node in objects.SelectNodes("Obj"))
            {
                string type = node.GetAttribute("type"), id = node.GetAttribute("id");
                if (!Enum.IsDefined(typeof(BoardKind), type)) throw new InvalidDataException("Unknown board object: " + type);
                var kind = (BoardKind)Enum.Parse(typeof(BoardKind), type);
                int x = Number(node, "posX"), y = Number(node, "posY");
                string[] refs = new string[2];
                int index = 0;
                foreach (XmlElement join in node.SelectNodes("Joins/Obj[@type='Room']"))
                {
                    int side = Number(join, "side", index++);
                    if (side < 0 || side > 1 || refs[side] != null || string.IsNullOrEmpty(join.GetAttribute("id")))
                        throw new InvalidDataException("Invalid room link on " + id);
                    refs[side] = join.GetAttribute("id");
                }
                BoardPart part;
                switch (kind)
                {
                    case BoardKind.Room:
                        part = board.Room(id, x, y, Number(node, "sizeX"), Number(node, "sizeY"), Number(node, "powerInletIdx", 0));
                        break;
                    case BoardKind.Corridor:
                        string layout = node.GetAttribute("layout");
                        if ((layout != "Horiz" && layout != "Vert") || Number(node, "length", 2) != 2)
                            throw new InvalidDataException("Expected a two-tile Horiz or Vert passage on " + id);
                        part = board.Add(new BoardPart(id, kind, x, y, 2, 2, refs[0], refs[1], layout == "Vert"));
                        part.StartingAirlock = node.HasAttribute("isStartingAirlock") && bool.Parse(node.GetAttribute("isStartingAirlock"));
                        break;
                    case BoardKind.Terminal:
                    case BoardKind.Vent:
                        int w = Number(node, "sizeX"), h = Number(node, "sizeY");
                        if (w > 2 || h > 2) throw new InvalidDataException("Oversized device on " + id);
                        part = board.Add(new BoardPart(id, kind, x, y, w, h, refs[0] ?? refs[1], null, h > w));
                        break;
                    default: part = board.Place(id, kind, refs[0] ?? refs[1], x, y); break;
                }
                ReadMetadata(node, part.Metadata);
            }
            return board;
        }
    }

    public delegate void BoardBrush(ShipBoard board, int column, int row);

    public static partial class Boards
    {
        public static ContentRegistry<BoardBrush> Brushes { get; } = new ContentRegistry<BoardBrush>();

        /// <summary>Apply a registered brush to a copy for undo, preview and validation.</summary>
        public static ShipBoard Paint(ShipBoard original, string brushId, int column, int row)
        {
            if (original == null) throw new ArgumentNullException(nameof(original));
            var brush = Brushes.Get(brushId);
            if (brush == null) throw new ArgumentException("Unknown board brush: " + brushId);
            var copy = ShipBoard.FromXml(original.ToXml());
            brush(copy, column, row);
            return copy;
        }
    }
}
