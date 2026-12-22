using System;
using System.Collections.Generic;
using System.IO;

namespace DuskersAPI
{
    public enum BoardKind { Room, Corridor, PowerInlet, FuelAccess, Vent, Terminal, Defense, SubSystem }
    public enum BoardSide { Left, Right, Bottom, Top }
    public enum BoardTile { Space, Wall, Floor, Passage, Airlock, Device }

    public sealed class BoardPart
    {
        public string Id { get; }
        public BoardKind Kind { get; }
        public int X { get; }
        public int Y { get; }
        public int Width { get; }
        public int Height { get; }
        public int Right => X + Width;
        public int Top => Y + Height;
        public string First { get; }
        public string Second { get; }
        public bool Vertical { get; }
        public bool StartingAirlock { get; set; }
        public bool IsAirlock => Kind == BoardKind.Corridor && (First == null || Second == null);
        public int PowerGrid { get; set; }
        public Dictionary<string, string> Metadata { get; } = new Dictionary<string, string>();

        internal BoardPart(string id, BoardKind kind, int x, int y, int width, int height,
            string first = null, string second = null, bool vertical = false)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("An object needs an ID.");
            if (x < 0 || x >= ShipBoard.Columns || y < 0 || y >= ShipBoard.Rows ||
                width < 1 || height < 1 || width > ShipBoard.Columns - x || height > ShipBoard.Rows - y)
                throw new ArgumentOutOfRangeException(nameof(x), "Object outside the 36 by 28 board: " + id);
            Id = id;
            Kind = kind;
            X = x;
            Y = y;
            Width = width;
            Height = height;
            First = first;
            Second = second;
            Vertical = vertical;
        }

        public bool Covers(int x, int y) => X <= x && x < Right && Y <= y && y < Top;
        internal bool Overlaps(BoardPart other) => X < other.Right && Right > other.X && Y < other.Top && Top > other.Y;
    }

    /// <summary>Editor coordinates start at the lower left. Bounds are half-open.</summary>
    public sealed partial class ShipBoard
    {
        public const int Columns = 36, Rows = 28;
        private readonly List<BoardPart> parts = new List<BoardPart>();
        public BoardPart[] Parts => parts.ToArray();
        public Dictionary<string, string> Metadata { get; } = new Dictionary<string, string>();
        public BoardPart Find(string id) => parts.Find(part => part.Id == id);

        public BoardTile Tile(int x, int y)
        {
            var result = BoardTile.Space;
            foreach (var p in parts)
            {
                if (p.Kind == BoardKind.Room)
                {
                    if (p.Covers(x, y)) result = BoardTile.Floor;
                    else if (result == BoardTile.Space && x >= p.X - 1 && x <= p.Right && y >= p.Y - 1 && y <= p.Top)
                        result = BoardTile.Wall;
                }
                else if (p.Covers(x, y)) return p.Kind != BoardKind.Corridor ? BoardTile.Device :
                    p.IsAirlock ? BoardTile.Airlock : BoardTile.Passage;
            }
            return result;
        }

        public bool Erase(string id)
        {
            var part = Find(id);
            if (part == null) return false;
            parts.RemoveAll(p => p == part || p.First == id || p.Second == id);
            return true;
        }

        private BoardPart Add(BoardPart part)
        {
            if (Find(part.Id) != null) throw new ArgumentException("Duplicate board ID: " + part.Id);
            if (parts.Count >= Columns * Rows) throw new InvalidDataException("Too many objects.");
            parts.Add(part);
            return part;
        }

        public BoardPart Room(string id, int x, int y, int width, int height, int grid = 0) =>
            Add(new BoardPart(id, BoardKind.Room, x, y, width, height) { PowerGrid = grid });

        public BoardPart Place(string id, BoardKind kind, string room, int x, int y, bool vertical = false)
        {
            int width = 1, height = 1;
            switch (kind)
            {
                case BoardKind.FuelAccess:
                case BoardKind.PowerInlet: width = height = 2; break;
                case BoardKind.Terminal:
                case BoardKind.Vent:
                    if (vertical) height = 2; else width = 2;
                    break;
                case BoardKind.Defense:
                case BoardKind.SubSystem: break;
                default: throw new ArgumentException("Select a device type.");
            }
            return Add(new BoardPart(id, kind, x, y, width, height, room, null, vertical));
        }

        /// <summary>Leave the other room null to open a wall to space. Offset is measured along the wall.</summary>
        public BoardPart Passage(string id, string room, BoardSide wall, int offset, string other = null, bool start = false)
        {
            var p = Find(room);
            if (p == null || p.Kind != BoardKind.Room) throw new ArgumentException("Unknown room: " + room);
            if (!Enum.IsDefined(typeof(BoardSide), wall)) throw new ArgumentException("Invalid wall.");
            bool vertical = wall == BoardSide.Bottom || wall == BoardSide.Top;
            bool before = wall == BoardSide.Left || wall == BoardSide.Bottom;
            if (offset < 0 || offset > (vertical ? p.Width : p.Height) - 2) throw new ArgumentOutOfRangeException(nameof(offset));
            int x = vertical ? p.X + offset : before ? p.X - 2 : p.Right;
            int y = vertical ? (before ? p.Y - 2 : p.Top) : p.Y + offset;
            return Add(new BoardPart(id, BoardKind.Corridor, x, y, 2, 2, before ? other : room,
                before ? room : other, vertical) { StartingAirlock = start });
        }

        private static bool Joins(BoardPart door, BoardPart room, bool first)
        {
            if (room == null || room.Kind != BoardKind.Room) return false;
            return door.Vertical
                ? room.X <= door.X && room.Right >= door.Right && (first ? room.Top == door.Y : room.Y == door.Top)
                : room.Y <= door.Y && room.Top >= door.Top && (first ? room.Right == door.X : room.X == door.Right);
        }

        public string[] Validate(int maxDefenses = int.MaxValue, int maxDistance = int.MaxValue)
        {
            var errors = new List<string>();
            var rooms = parts.FindAll(p => p.Kind == BoardKind.Room);
            var links = parts.FindAll(p => p.Kind == BoardKind.Corridor);
            int grids = parts.FindAll(p => p.Kind == BoardKind.PowerInlet).Count;
            if (rooms.Count == 0) errors.Add("Add rooms.");
            if (links.FindAll(p => p.StartingAirlock && p.IsAirlock).Count != 1)
                errors.Add("Select exactly one starting airlock.");
            if (parts.FindAll(p => p.Kind == BoardKind.Defense).Count > maxDefenses)
                errors.Add("Defense budget exceeded.");
            foreach (var p in parts)
            {
                if (p.StartingAirlock && !p.IsAirlock) errors.Add("Invalid entry: " + p.Id);
                switch (p.Kind)
                {
                    case BoardKind.Room:
                        if (p.Width < 3 || p.Height < 3) errors.Add("Small room: " + p.Id);
                        if (p.PowerGrid < 0 || p.PowerGrid >= grids) errors.Add("Missing power inlet: " + p.Id);
                        if (links.FindAll(l => l.IsAirlock && (l.First == p.Id || l.Second == p.Id)).Count > 1)
                            errors.Add("Multiple airlocks on " + p.Id);
                        break;
                    case BoardKind.Corridor:
                        if ((p.First == null && p.Second == null) ||
                            (p.First != null && !Joins(p, Find(p.First), true)) ||
                            (p.Second != null && !Joins(p, Find(p.Second), false)))
                            errors.Add("Passage does not meet its rooms: " + p.Id);
                        if (p.IsAirlock && rooms.Exists(r => Joins(p, r, p.First == null)))
                            errors.Add("Blocked exterior: " + p.Id);
                        break;
                    default:
                        var host = Find(p.First);
                        if (host == null || host.Kind != BoardKind.Room ||
                            !host.Covers(p.X, p.Y) || !host.Covers(p.Right - 1, p.Top - 1))
                            errors.Add("Device outside its room: " + p.Id);
                        else if (p.Kind == BoardKind.Defense && !parts.Exists(q => q.Kind == BoardKind.Terminal &&
                            Find(q.First)?.PowerGrid == host.PowerGrid))
                            errors.Add("No terminal on the defense power grid: " + p.Id);
                        if (p.Kind != BoardKind.SubSystem && parts.Exists(q => q != p && q.First == p.First && q.Kind == p.Kind))
                            errors.Add("Duplicate device in room: " + p.Id);
                        break;
                }
                foreach (var q in parts)
                {
                    if (p == q) break;
                    if (p.Overlaps(q) && !(p.Kind == BoardKind.Room && q.First == p.Id && q.Kind != BoardKind.Corridor)
                        && !(q.Kind == BoardKind.Room && p.First == q.Id && p.Kind != BoardKind.Corridor))
                        errors.Add("Overlap: " + p.Id + " and " + q.Id);
                }
            }
            if (errors.Count == 0)
            {
                var start = links.Find(l => l.StartingAirlock);
                var queue = new Queue<string>();
                var distance = new Dictionary<string, int>();
                queue.Enqueue(start.First ?? start.Second);
                distance.Add(queue.Peek(), 0);
                while (queue.Count > 0)
                {
                    string here = queue.Dequeue();
                    if (distance[here] > maxDistance) errors.Add("Too far from entry: " + here);
                    foreach (var l in links)
                    {
                        string next = l.First == here ? l.Second : l.Second == here ? l.First : null;
                        if (next == null || distance.ContainsKey(next)) continue;
                        distance.Add(next, distance[here] + 1);
                        queue.Enqueue(next);
                    }
                }
                foreach (var room in rooms)
                    if (!distance.ContainsKey(room.Id)) errors.Add("Unreachable room: " + room.Id);
            }
            return errors.ToArray();
        }
    }
}
