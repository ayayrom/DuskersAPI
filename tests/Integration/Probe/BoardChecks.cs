using System;
using DuskersAPI;

public sealed partial class Probe
{
    private int boardStarts, boardEnds, boardPlacements;
    private bool boardGoal;

    private void PrepareBoard(DungeonInfo ship)
    {
        var board = new ShipBoard();
        for (int i = 0; i < 6; i++)
            board.Room("bay" + i, 4 + (i % 3) * 9, 4 + (i / 3) * 9, 7, 7, i / 3);
        board.Passage("start", "bay0", BoardSide.Left, 2, start: true);
        board.Passage("exit", "bay5", BoardSide.Right, 2);
        board.Passage("one", "bay0", BoardSide.Right, 2, "bay1");
        board.Passage("two", "bay1", BoardSide.Right, 2, "bay2");
        board.Passage("three", "bay2", BoardSide.Top, 2, "bay5");
        board.Passage("four", "bay5", BoardSide.Left, 2, "bay4");
        board.Passage("five", "bay4", BoardSide.Left, 2, "bay3");
        board.Passage("six", "bay3", BoardSide.Bottom, 2, "bay0");
        board.Place("gridA", BoardKind.PowerInlet, "bay0", 5, 5);
        board.Place("gridB", BoardKind.PowerInlet, "bay3", 5, 14);
        board.Place("fuel", BoardKind.FuelAccess, "bay1", 15, 7);
        board.Place("screen", BoardKind.Terminal, "bay2", 24, 4);
        board.Place("gun", BoardKind.Defense, "bay2", 26, 8);
        board.Place("duct", BoardKind.Vent, "bay4", 13, 15, true);
        board.Place("unit", BoardKind.SubSystem, "bay5", 25, 18);
        board.Metadata.Add("probe", "ship & station");
        bool before = ship.IsDesignedShip;
        Check(!Boards.Apply(ship, new ShipBoard()).Succeeded && ship.IsDesignedShip == before, "invalid encounter untouched");
        Ok(Boards.Apply(ship, ShipBoard.FromXml(board.ToXml())), "board import");
        Check(ship.IsDesignedShip && ship.GetMetaData("probe") == "ship & station", "board metadata");
        var roundTrip = Boards.Read(ship);
        var errors = roundTrip.Validate();
        Check(errors.Length == 0, "capture " + string.Join(" / ", errors));
        Check(roundTrip.Find("start").StartingAirlock && roundTrip.Find("unit").First == "bay5" &&
            roundTrip.Metadata["probe"] == "ship & station", "capture fields");
        Log("custom ship prepared " + ship.designedBoardObjects.Count + " objects");
        Check(Api.Supports("boards"), "board hooks");
        var scenario = new ShipScenario("Reach the second lock", choice => choice.LayoutSeed == 37 ? board : null)
        {
            MaxDistance = 3, MaxDefenses = 1,
            Populate = run => { if (run.Salvage.Next() == new System.Random(101).Next()) boardPlacements++; },
            Success = run => boardGoal, Failure = run => World.Drones.Length == 0
        };
        Boards.Scenarios.Register(mod, "airlocks", scenario);
        Boards.Choosing.Subscribe(mod, choice =>
        {
            choice.ScenarioId = mod.ContentIdFor("airlocks");
            choice.LayoutSeed = 37;
            choice.SalvageSeed = 101;
        });
        Boards.Started.Subscribe(mod, run => boardStarts++);
        Boards.Ended.Subscribe(mod, run => { if (run.Outcome == ScenarioOutcome.Succeeded) boardEnds++; });
    }

    private void CheckBoard()
    {
        Check(boardStarts == 1 && boardPlacements == 1 && Boards.Current.Outcome == ScenarioOutcome.Running, "scenario loaded");
        Check(World.Rooms.Length == 7, "board room count");
        Check(Array.FindAll(World.Rooms, r => !r.IsBoardingVessel).Length == 6, "board layout");
        Check(Array.FindAll(World.Doors, d => d.IsAirlock).Length == 2, "custom airlocks");
        Log("custom layout and two airlocks present");
        CheckDevices();
    }
}
