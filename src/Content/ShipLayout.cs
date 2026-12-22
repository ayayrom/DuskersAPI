using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    /// <summary>A connected rectangular room grid with a randomized spanning tree and optional loops.</summary>
    public sealed class ShipLayout
    {
        public int Columns { get; set; } = 3;
        public int Rows { get; set; } = 2;
        public int RoomWidth { get; set; } = 7;
        public int RoomHeight { get; set; } = 7;
        public bool SecondAirlock { get; set; } = true;
        public float LoopChance { get; set; } = 0.2f;

        public ShipBoard Generate(int seed)
        {
            if (Columns < 1 || Rows < 1 || RoomWidth < 5 || RoomHeight < 5 ||
                RoomWidth > ShipBoard.Columns || RoomHeight > ShipBoard.Rows ||
                Columns > (ShipBoard.Columns - (SecondAirlock ? 2 : 0)) / (RoomWidth + 2) ||
                Rows > (ShipBoard.Rows + 2) / (RoomHeight + 2) || Columns * Rows == 1 && SecondAirlock ||
                !ItemSpec.Valid(LoopChance) || LoopChance > 1)
                throw new ArgumentException("Choose a grid that fits the board, rooms at least 5 by 5, and a probability from 0 to 1.");

            var rng = new Random(seed);
            var board = new ShipBoard();
            var edges = new List<KeyValuePair<int, int>>();
            var group = new int[Columns * Rows];
            for (int i = 0; i < group.Length; i++)
            {
                group[i] = i;
                int x = i % Columns, y = i / Columns;
                board.Room("room" + i, 2 + x * (RoomWidth + 2), y * (RoomHeight + 2), RoomWidth, RoomHeight);
                if (x != 0) edges.Add(new KeyValuePair<int, int>(i - 1, i));
                if (y != 0) edges.Add(new KeyValuePair<int, int>(i - Columns, i));
            }
            board.Passage("entry", "room0", BoardSide.Left, (RoomHeight - 2) / 2, start: true);
            if (SecondAirlock) board.Passage("exit", "room" + (group.Length - 1), BoardSide.Right, (RoomHeight - 2) / 2);
            board.Place("power", BoardKind.PowerInlet, "room0", 2 + RoomWidth / 2 - 1, RoomHeight / 2 - 1);
            int count = 0;
            while (edges.Count != 0)
            {
                int index = rng.Next(edges.Count);
                var edge = edges[index];
                edges.RemoveAt(index);
                int from = group[edge.Key], to = group[edge.Value];
                if (from == to && rng.NextDouble() >= LoopChance) continue;
                bool horizontal = edge.Key / Columns == edge.Value / Columns;
                int offset = rng.Next(1, (horizontal ? RoomHeight : RoomWidth) - 2);
                board.Passage("link" + ++count, "room" + edge.Key, horizontal ? BoardSide.Right : BoardSide.Top,
                    offset, "room" + edge.Value);
                if (from != to)
                    for (int i = 0; i < group.Length; i++) if (group[i] == from) group[i] = to;
            }
            return board;
        }
    }
}
