using System;
using System.Globalization;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed class EncounterChoice
    {
        public DungeonInfo Ship { get; }
        public string ScenarioId { get; set; }
        public int LayoutSeed { get; set; }
        public int SalvageSeed { get; set; }

        internal EncounterChoice(DungeonInfo ship)
        {
            Ship = ship;
            LayoutSeed = ship.InternalId;
            SalvageSeed = ship.InternalId ^ 0x51606829;
        }
    }

    public sealed class ShipScenario
    {
        public Func<EncounterChoice, ShipBoard> Layout { get; }
        public string Objective { get; set; }
        public Action<ScenarioRun> Populate { get; set; }
        public Func<ScenarioRun, bool> Failure { get; set; }
        public Func<ScenarioRun, bool> Success { get; set; }
        public int MaxDefenses { get; set; } = int.MaxValue;
        public int MaxDistance { get; set; } = int.MaxValue;

        public ShipScenario(string objective, Func<EncounterChoice, ShipBoard> layout)
        {
            Objective = objective ?? "";
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));
        }
    }

    public enum ScenarioOutcome { Running, Succeeded, Failed, Interrupted, Error }

    public sealed class ScenarioRun
    {
        public string Id { get; }
        public DungeonInfo Ship { get; }
        public string Objective { get; set; }
        public int LayoutSeed { get; }
        public int SalvageSeed { get; }
        public Random Salvage { get; }
        public ContentState State { get; }
        public ScenarioOutcome Outcome { get; private set; }
        private readonly ShipScenario spec;

        internal ScenarioRun(string id, DungeonInfo ship, ShipScenario spec, int layoutSeed, int salvageSeed)
        {
            Id = id;
            Ship = ship;
            this.spec = spec;
            Objective = spec.Objective;
            LayoutSeed = layoutSeed;
            SalvageSeed = salvageSeed;
            Salvage = new Random(salvageSeed);
            State = new ContentState(id);
        }

        internal void Evaluate(bool loading)
        {
            if (Outcome != ScenarioOutcome.Running) return;
            if (Boards.Scenarios.Get(Id) != spec) { End(ScenarioOutcome.Interrupted); return; }
            try
            {
                if (loading) spec.Populate?.Invoke(this);
                else if (spec.Failure != null && spec.Failure(this)) End(ScenarioOutcome.Failed);
                else if (spec.Success != null && spec.Success(this)) End(ScenarioOutcome.Succeeded);
            }
            catch (Exception error)
            {
                End(ScenarioOutcome.Error);
                Api.Report(Id, "board.scenario", error);
            }
        }

        internal void End(ScenarioOutcome outcome)
        {
            if (Outcome != ScenarioOutcome.Running) return;
            Outcome = outcome;
            Boards.Ended.Raise(this);
        }
    }

    public static partial class Boards
    {
        private const string IdKey = "duskersapi.scenario", LayoutKey = "duskersapi.layout", SalvageKey = "duskersapi.salvage";
        public static ContentRegistry<ShipScenario> Scenarios { get; } = new ContentRegistry<ShipScenario>();
        public static ScenarioRun Current { get; private set; }
        public static GameEvent<EncounterChoice> Choosing { get; } = new GameEvent<EncounterChoice>("board.choosing");
        public static GameEvent<ScenarioRun> Started { get; } = new GameEvent<ScenarioRun>("board.started");
        public static GameEvent<ScenarioRun> Ended { get; } = new GameEvent<ScenarioRun>("board.ended");

        public static ActionResult Select(DungeonInfo ship, string id, int layoutSeed, int salvageSeed) =>
            GameActions.Run("board.select", ship, () =>
            {
                var spec = Scenarios.Get(id);
                if (spec == null || ship == null) return ActionResult.Reject("Missing scenario or ship.");
                var choice = new EncounterChoice(ship) { ScenarioId = id, LayoutSeed = layoutSeed, SalvageSeed = salvageSeed };
                var layout = spec.Layout(choice);
                if (layout == null) return ActionResult.Reject("The scenario supplied no layout.");
                var errors = layout.Validate(spec.MaxDefenses, spec.MaxDistance);
                if (errors.Length != 0) return ActionResult.Reject(string.Join(" / ", errors));
                // Never annotate the provider's shared template in place.
                var board = ShipBoard.FromXml(layout.ToXml());
                board.Metadata[IdKey] = id;
                board.Metadata[LayoutKey] = layoutSeed.ToString(CultureInfo.InvariantCulture);
                board.Metadata[SalvageKey] = salvageSeed.ToString(CultureInfo.InvariantCulture);
                return Apply(ship, board);
            });

        internal static void Load()
        {
            var ship = Cargo.Player?.CurrentDockedDungeon;
            if (ship == null || !ship.IsDesignedShip) return;
            string id = ship.GetMetaData(IdKey);
            var spec = Scenarios.Get(id);
            if (spec == null ||
                !int.TryParse(ship.GetMetaData(LayoutKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out int layout) ||
                !int.TryParse(ship.GetMetaData(SalvageKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out int salvage)) return;
            Current = new ScenarioRun(id, ship, spec, layout, salvage);
            Started.Raise(Current);
            Current?.Evaluate(true);
        }

        internal static void Update()
        {
            if (Current != null && World.IsLoaded && GlobalSettings.MissionStarted && !GlobalSettings.IsGamePaused &&
                !DungeonManager.Instance.IsExiting) Current.Evaluate(false);
        }

        internal static void Unload()
        {
            Current?.End(ScenarioOutcome.Interrupted);
            Current = null;
        }
    }

    [HarmonyPatch(typeof(GalaxyMapManager), "ReadyButtonPressed")]
    internal static class ChooseEncounterPatch
    {
        private static bool Prefix(bool __runOriginal)
        {
            if (!__runOriginal || !Boarding.Allow() ||
                !NativeActions.Allow(NavigationAction.Launch, GalaxyMapManager.Instance, null)) return false;
            Choose();
            return true;
        }

        private static void Choose()
        {
            if (Boards.Choosing.Count == 0) return;
            var ship = Cargo.Player?.CurrentDockedDungeon;
            if (ship == null) return;
            var choice = new EncounterChoice(ship);
            Boards.Choosing.Raise(choice);
            if (string.IsNullOrEmpty(choice.ScenarioId)) return;
            var result = Boards.Select(ship, choice.ScenarioId, choice.LayoutSeed, choice.SalvageSeed);
            if (!result.Succeeded) UnityEngine.Debug.LogWarning("DuskersAPI kept the original encounter. " + result.Reason);
        }
    }
}
