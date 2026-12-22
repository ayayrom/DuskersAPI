using System;
using System.IO;
using DuskersAPI;

static class BoardTests
{
    private static void Check(bool result, string detail)
    {
        if (!result) throw new Exception("Board: " + detail);
    }

    private static void Invalid(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid board accepted.");
    }

    internal static void Run(ModContext mod)
    {
        var layout = new ShipBoard();
        layout.Room("entry", 3, 2, 5, 5);
        layout.Room("center", 10, 2, 5, 5);
        layout.Room("far", 10, 9, 6, 5);
        layout.Passage("one", "entry", BoardSide.Right, 1, "center");
        layout.Passage("two", "far", BoardSide.Bottom, 1, "center");
        layout.Passage("a", "entry", BoardSide.Left, 1, start: true);
        layout.Passage("b", "far", BoardSide.Top, 1);
        layout.Place("power", BoardKind.PowerInlet, "entry", 5, 4);
        layout.Place("screen", BoardKind.Terminal, "far", 11, 12);
        layout.Place("gun", BoardKind.Defense, "far", 14, 12);
        layout.Metadata["ship"] = "<Transport> & Co.";
        layout.Find("one").Metadata["doorstate"] = "0";
        Check(layout.Validate(1, 2).Length == 0, "valid ship");
        Check(layout.Validate(0).Length != 0 && layout.Validate(1, 1).Length != 0, "difficulty caps");
        Check(layout.Tile(2, 2) == BoardTile.Wall && layout.Tile(2, 3) == BoardTile.Airlock &&
            layout.Tile(11, 7) == BoardTile.Passage && layout.Tile(6, 5) == BoardTile.Device &&
            layout.Tile(4, 4) == BoardTile.Floor && layout.Tile(33, 23) == BoardTile.Space, "tiles");
        string xml = layout.ToXml();
        var copy = ShipBoard.FromXml(xml);
        Check(copy.ToXml() == xml && copy.Validate().Length == 0, "round trip");
        copy.Erase("screen");
        Check(copy.Validate().Length == 1, "uncontrolled defense");
        copy = ShipBoard.FromXml(xml);
        copy.Erase("two");
        Check(copy.Validate().Length == 1, "disconnected ship");
        copy.Passage("bad", "entry", BoardSide.Top, 2, "far");
        Check(copy.Validate().Length > 0, "misplaced passage");
        copy.Erase("entry");
        Check(copy.Find("power") == null && copy.Find("one") == null && layout.Find("one") != null, "erase children");
        using (Boards.Brushes.Register(mod, "vent", (board, x, y) => board.Place("v", BoardKind.Vent, "entry", x, y)))
        {
            var overlap = Boards.Paint(layout, mod.ContentIdFor("vent"), 5, 4);
            Check(overlap.Validate().Length != 0 && layout.Find("v") == null, "overlap and undo");
            Check(Boards.Paint(layout, mod.ContentIdFor("vent"), 3, 6).Validate().Length == 0, "brush");
        }
        Invalid(() => Boards.Paint(layout, mod.ContentIdFor("vent"), 3, 6));
        Invalid(() => layout.Room("too big", 0, 0, int.MaxValue, 4));
        Invalid(() => layout.Room("entry", 18, 2, 4, 4));
        Invalid(() => ShipBoard.FromXml("<!DOCTYPE Board>" + xml));
        var generator = new ShipLayout { LoopChance = 0 };
        for (int seed = -32; seed < 32; seed++)
        {
            var generated = generator.Generate(seed);
            Check(generated.Validate().Length == 0, "generated connectivity " + seed);
            Check(generated.Parts.Length == 14, "tree links");
            Check(generated.ToXml() == generator.Generate(seed).ToXml(), "repeatable " + seed);
        }
        generator.LoopChance = 1;
        Check(generator.Generate(93).Parts.Length == 16, "all links");
        generator.Columns = 1;
        Check(generator.Generate(1).Validate().Length == 0, "vertical grid");
        generator.Columns = int.MaxValue;
        Invalid(() => generator.Generate(0));
        Invalid(() => ShipBoard.FromXml(xml.Replace("type=\"Room\"", "type=\"Trash\"")));
        Console.WriteLine("Board editing, connectivity, difficulty and XML checks passed.");
    }
}
