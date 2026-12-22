using System;
using HarmonyLib;

namespace DuskersAPI
{
    /// <summary>Snapshot of a native target and its generation ranges, before placement rolls.</summary>
    public sealed class ShipReport
    {
        public DungeonInfo Ship { get; }
        public string Name { get; }
        public string Class { get; }
        public string Design { get; }
        public int Age { get; }
        public string Condition { get; }
        public HullIntegrity Hull { get; }
        public bool Visited { get; }
        public bool Quarantined { get; }
        public bool NeedsTransporter { get; }
        public string AllowedShips { get; }
        public bool HasEquipment { get; }
        public int InfestationTypes { get; }
        public int? MinimumScrap { get; }
        public int? MaximumScrap { get; }
        public float? MinimumScrapPerRoom { get; }
        public float? MaximumScrapPerRoom { get; }
        public int? MinimumDrones { get; }
        public int? MaximumDrones { get; }

        internal ShipReport(DungeonInfo ship)
        {
            Ship = ship;
            Name = ship.Name;
            Class = ship.Class;
            Design = ship.Definition.Key?.name;
            Age = ship.Age;
            Condition = ship.AgeText;
            Hull = ship.HullIntegrity;
            Visited = ship.HaveVisited || GalaxySaveFile.Get(ship.GroupKey, "VISITED", false);
            Quarantined = ship.IsQuarantined;
            NeedsTransporter = ship.DungeonType == DungeonTypeEnum.Outpost;
            AllowedShips = NeedsTransporter ? ship.Definition.Key?.allowedShipTypes ?? "" : "all";
            var type = ShipSystems.Ship?.Definition.Key?.name;
            HasEquipment = ShipSystems.CanBypass(ship) && (!NeedsTransporter ||
                ShipSystems.Working(ShipUpgradeType.Transporter) && (AllowedShips == "all" ||
                !string.IsNullOrEmpty(type) && AllowedShips.IndexOf(type, StringComparison.OrdinalIgnoreCase) >= 0));
            InfestationTypes = ship.InfestationTypeCountValue;
            var header = ship.Definition.Key?.propertyHeader;
            var common = header?.propertyCommon;
            if (common == null || ship.IsDesignedShip) return;
            var other = header.chanceRare > 0 && header.propertyRare != null ? header.propertyRare : common;
            MinimumScrap = Math.Min(common.rationVisibleMin + common.rationHiddenMin, other.rationVisibleMin + other.rationHiddenMin);
            MaximumScrap = Math.Max(common.rationVisibleMax + common.rationHiddenMax, other.rationVisibleMax + other.rationHiddenMax);
            MinimumScrapPerRoom = Math.Min(common.rationRatioMin, other.rationRatioMin);
            MaximumScrapPerRoom = Math.Max(common.rationRatioMax, other.rationRatioMax);
            MinimumDrones = Math.Min(common.droneQtyMin, other.droneQtyMin);
            MaximumDrones = Math.Max(common.droneQtyMax, other.droneQtyMax);
        }
    }

    public static class Derelicts
    {
        public static GameEvent<ShipReport> Changed { get; } = new GameEvent<ShipReport>("derelict.changed");

        internal static bool Target(DungeonInfo ship) => ship != null &&
            (ship.DungeonType == DungeonTypeEnum.Derelict || ship.DungeonType == DungeonTypeEnum.Outpost ||
             ship.DungeonType == DungeonTypeEnum.Station);
        private static bool Available(DungeonInfo ship) => Target(ship) && (Maps.Contains(ship) ||
            World.IsLoaded && ship == Cargo.Player?.CurrentDockedDungeon);
        public static ShipReport Inspect(DungeonInfo ship) => Available(ship) ? new ShipReport(ship) : null;

        public static ActionResult Configure(DungeonInfo ship, string name = null, int? age = null,
            HullIntegrity? hull = null, bool? quarantined = null) => GameActions.Run("derelict.configure", ship, () =>
        {
            if (!Available(ship)) return World.Stale();
            if (name != null && (name.Trim().Length == 0 || name.Length > 64 || name.Contains("\r") || name.Contains("\n")))
                return ActionResult.Reject("Use a short, single-line ship name.");
            if (age < 0 || hull.HasValue && (hull < HullIntegrity.Good || hull > HullIntegrity.Poor))
                return ActionResult.Reject("Choose a nonnegative age and a good, medium or poor hull.");
            string key = "DAPI_" + ship.GroupKey;
            GalaxySaveFile.BeginBatch();
            try
            {
                if (name != null) ship.Name = name.Trim();
                if (age.HasValue) GalaxySaveFile.Save(key, "AGE", age.Value);
                if (hull.HasValue) GalaxySaveFile.Save(key, "HULL", (int)hull.Value);
                if (quarantined.HasValue) GalaxySaveFile.Save(key, "QUARANTINE", quarantined.Value);
                Restore(ship);
            }
            finally { GalaxySaveFile.EndBatch(); }
            Changed.Raise(new ShipReport(ship));
            return ActionResult.Success;
        });

        internal static void Restore(StarSystemInfo system)
        {
            if (system?.Dungeons == null) return;
            foreach (var ship in system.Dungeons) if (Target(ship)) Restore(ship);
        }

        private static void Restore(DungeonInfo ship)
        {
            string key = "DAPI_" + ship.GroupKey;
            if (!GalaxySaveFile.Exists(key)) return;
            int age = GalaxySaveFile.Get(key, "AGE", -1);
            if (age >= 0) AccessTools.PropertySetter(typeof(DungeonInfo), "Age").Invoke(ship, new object[] { age });
            int hull = GalaxySaveFile.Get(key, "HULL", -1);
            if (hull >= 0 && hull <= (int)HullIntegrity.Poor) ship.HullIntegrity = (HullIntegrity)hull;
            ship.IsQuarantined = GalaxySaveFile.Get(key, "QUARANTINE", ship.IsQuarantined);
        }
    }

    [HarmonyPatch(typeof(GalaxyProcessor), "GenerateDungeonInfo")]
    internal static class DerelictChangesPatch
    {
        private static void Postfix(StarSystemInfo __0, bool __1)
        {
            if (__1) Derelicts.Restore(__0);
        }
    }

    [HarmonyPatch(typeof(GalaxyProcessor), "GenerateNurseryDungeonsFromData")]
    internal static class NurseryChangesPatch
    {
        private static void Postfix(StarSystemInfo __0) => Derelicts.Restore(__0);
    }
}
