using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Helper = DungeonConfigurationManager.DungeonHelper;

namespace DuskersAPI
{
    /// <summary>Overrides for one normal, procedurally generated campaign ship.</summary>
    public sealed class ShipRules
    {
        public DungeonInfo Ship { get; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public int? LayoutSeed { get; set; }
        public int? SalvageSeed { get; set; }
        public int? ExtraAirlocks { get; private set; }
        public int? PowerGrids { get; private set; }
        public int? FuelAccesses { get; private set; }
        public int? SalvageDrones { get; private set; }
        public int? VisibleScrap { get; private set; }
        public int? HiddenScrap { get; private set; }
        public int? RoomsPerVent { get; private set; }
        public float? TerminalRatio { get; private set; }
        public float? DefenseChance { get; private set; }
        public float? DisabledChance { get; private set; }
        public float ObstacleDensity { get; private set; } = 1;
        public float DebrisDensity { get; private set; } = 1;

        /// <summary>Scale large obstructions and small decorative debris independently for this ship.</summary>
        public void Obstacles(float large, float debris)
        {
            if (!ItemSpec.Valid(large) || large > 4 || !ItemSpec.Valid(debris) || debris > 4)
                throw new ArgumentOutOfRangeException(nameof(large), "Use multipliers from zero through four.");
            ObstacleDensity = large;
            DebrisDensity = debris;
        }

        internal ShipRules(DungeonInfo ship, int width, int height) { Ship = ship; Width = width; Height = height; }

        public void Size(int width, int height)
        {
            if (width < 12 || width > 36 || height < 12 || height > 28)
                throw new ArgumentOutOfRangeException(nameof(width), "Use 12–36 columns and 12–28 rows.");
            Width = width;
            Height = height;
        }

        public void Devices(int? extraAirlocks = null, int? powerGrids = null, int? fuelAccesses = null,
            int? roomsPerVent = null, float? terminalRatio = null, float? defenseChance = null)
        {
            if (extraAirlocks < 0 || extraAirlocks > 8 || powerGrids < 1 || powerGrids > 4 ||
                fuelAccesses < 0 || fuelAccesses > 8 || roomsPerVent < 1 || !Probability(terminalRatio) ||
                !Probability(defenseChance)) throw new ArgumentOutOfRangeException("Invalid placement settings.");
            ExtraAirlocks = extraAirlocks ?? ExtraAirlocks;
            PowerGrids = powerGrids ?? PowerGrids;
            FuelAccesses = fuelAccesses ?? FuelAccesses;
            RoomsPerVent = roomsPerVent ?? RoomsPerVent;
            TerminalRatio = terminalRatio ?? TerminalRatio;
            DefenseChance = defenseChance ?? DefenseChance;
        }

        private static bool Probability(float? value) => !value.HasValue || ItemSpec.Valid(value.Value) && value.Value <= 1;

        public void Salvage(int? drones = null, float? disabledChance = null, int? visible = null, int? hidden = null)
        {
            if (drones < 0 || drones > 16 || !Probability(disabledChance) || visible < 0 || visible > 100 ||
                hidden < 0 || hidden > 100) throw new ArgumentOutOfRangeException("Invalid salvage settings.");
            SalvageDrones = drones ?? SalvageDrones;
            DisabledChance = disabledChance ?? DisabledChance;
            VisibleScrap = visible ?? VisibleScrap;
            HiddenScrap = hidden ?? HiddenScrap;
        }

        internal void Apply(Helper.DungeonProperty p)
        {
            if (ExtraAirlocks.HasValue) { p.hasAirlock = true; p.airlockMin = p.airlockMax = ExtraAirlocks.Value; }
            if (PowerGrids.HasValue) { p.hasPowerGrid = true; p.powerGridMin = p.powerGridMax = PowerGrids.Value; }
            if (FuelAccesses.HasValue) { p.hasFuelAccess = true; p.fuelAccessMin = p.fuelAccessMax = FuelAccesses.Value; }
            if (TerminalRatio.HasValue) { p.hasTerminal = true; p.terminalRatioMin = p.terminalRatioMax = TerminalRatio.Value; }
            if (DefenseChance.HasValue) { p.hasDefense = true; p.defenseRatioMin = p.defenseRatioMax = DefenseChance.Value; }
            if (SalvageDrones.HasValue)
            {
                p.hasDrone = p.hasDroneQty = true;
                p.droneRatioMin = p.droneRatioMax = 0;
                p.droneQtyMin = p.droneQtyMax = SalvageDrones.Value;
            }
            if (DisabledChance.HasValue)
            {
                p.hasDroneDisabledChanceSet = true;
                p.droneDisabledChance = (int)Math.Round(100 * DisabledChance.Value);
            }
            if (VisibleScrap.HasValue)
            {
                p.hasVisibleRations = true;
                p.rationRatioMin = p.rationRatioMax = 0;
                p.rationVisibleMin = p.rationVisibleMax = VisibleScrap.Value;
            }
            if (HiddenScrap.HasValue)
            {
                p.hasHiddenRations = true;
                p.rationHiddenMin = p.rationHiddenMax = HiddenScrap.Value;
            }
        }
    }

    public static class ShipGeneration
    {
        public static GameEvent<ShipRules> Configuring { get; } = new GameEvent<ShipRules>("generation.configure");
        public static GameEvent<ShipRules> Populating { get; } = new GameEvent<ShipRules>("generation.populate");
        private static ShipRules active;
        private static bool retrying;
        private static readonly List<Action> restore = new List<Action>();
        private static readonly MethodInfo copy = AccessTools.Method(typeof(object), "MemberwiseClone");

        internal static void Configure(DungeonGenerator generator, ref int width, ref int height)
        {
            if (Configuring.Count == 0 && Populating.Count == 0 && !Determinism.Active) return;
            // DungeonManager.Awake runs after the map has closed and before
            // Mission has a live snapshot. Cargo.Player is unavailable here.
            var ship = GlobalSettings.GameState?.ThePlayer?.CurrentDockedDungeon;
            if (!GlobalSettings.GameStartedFromGalaxyMap || GlobalSettings.gameMode != GameModeEnum.Normal ||
                ship == null || ship.IsDesignedShip || GlobalSettings.IsTutorial) return;
            // Duskers retries a failed layout with a larger board. Drop the original
            // constraints once, but keep the private tile shuffle deterministic until
            // generation finishes. Reapplying the failed size/seed can loop forever.
            if (retrying) return;
            if (active != null)
            {
                Reset();
                retrying = true;
                if (Determinism.Active)
                    restore.Add(Determinism.Place(generator, Determinism.Stream("placement-retry")));
                return;
            }
            var rules = active = new ShipRules(ship, width, height);
            Determinism.Configure(rules);
            Configuring.Raise(rules);
            width = rules.Width;
            height = rules.Height;
            if (rules.ObstacleDensity != 1 || rules.DebrisDensity != 1)
            {
                var rooms = ship.Definition.Key?.propertyHeader?.dungeonRoomConfig?.roomTileList;
                if (rooms != null)
                    foreach (var room in rooms)
                    {
                        float props = room.propFactor, debris = room.debrisFactor;
                        restore.Add(() => { room.propFactor = props; room.debrisFactor = debris; });
                        room.propFactor *= rules.ObstacleDensity;
                        room.debrisFactor *= rules.DebrisDensity;
                    }
            }
            if (rules.RoomsPerVent.HasValue)
            {
                int original = generator.minRoomsPerVent;
                restore.Add(() => generator.minRoomsPerVent = original);
                generator.minRoomsPerVent = rules.RoomsPerVent.Value;
            }
            if (rules.LayoutSeed.HasValue)
            {
                int seed = rules.LayoutSeed.Value;
                UnityEngine.Random.seed = seed;
                if (Determinism.Active) restore.Add(Determinism.Place(generator, seed));
                var stream = new Random(seed);
                Set(() => DungeonGenerator.SeedPowerInlet, v => DungeonGenerator.SeedPowerInlet = v, stream);
                Set(() => DungeonGenerator.SeedDoors, v => DungeonGenerator.SeedDoors = v, stream);
                Set(() => DungeonGenerator.SeedSubSystem, v => DungeonGenerator.SeedSubSystem = v, stream);
                Set(() => DungeonGenerator.SeedDefense, v => DungeonGenerator.SeedDefense = v, stream);
                Set(() => DungeonBuilder.SeedLargeDebris, v => DungeonBuilder.SeedLargeDebris = v, stream);
                Set(() => DungeonBuilder.SeedSmallDebris, v => DungeonBuilder.SeedSmallDebris = v, stream);
            }
            if (rules.SalvageSeed.HasValue)
            {
                var stream = new Random(rules.SalvageSeed.Value);
                Set(() => DroneManager.SeedLootableDrones, v => DroneManager.SeedLootableDrones = v, stream);
                Set(() => DungeonManager.SeedScrap, v => DungeonManager.SeedScrap = v, stream);
                Set(() => DungeonBuilder.SeedFuel, v => DungeonBuilder.SeedFuel = v, stream);
                Set(() => DungeonBuilder.SeedSubSystemContents, v => DungeonBuilder.SeedSubSystemContents = v, stream);
            }
        }

        private static void Set(Func<int> get, Action<int> set, Random rng)
        {
            int previous = get();
            restore.Add(() => set(previous));
            set(rng.Next());
        }

        internal static void Settings(ref Helper.DungeonProperty settings)
        {
            if (active == null) return;
            // The common and rare properties are shared between all ships of
            // this type. All fields in the native 1.205 instance are scalars.
            settings = settings == null ? new Helper.DungeonProperty() : (Helper.DungeonProperty)copy.Invoke(settings, null);
            active.Apply(settings);
        }

        internal static void Scrap(ref int hidden, ref int visible)
        {
            // Difficulty and early-play settings otherwise overwrite the requested counts.
            hidden = active?.HiddenScrap ?? hidden;
            visible = active?.VisibleScrap ?? visible;
        }

        private static void PlaceMissingDrones(ShipRules rules)
        {
            if (!rules.SalvageDrones.HasValue) return;
            int missing = rules.SalvageDrones.Value - World.SalvageDrones.Length;
            if (missing <= 0) return;
            var rooms = World.Rooms;
            var random = new Random(rules.SalvageSeed ?? rules.Ship.InternalId);
            int start = random.Next(rooms.Length);
            for (int i = 0; i < rooms.Length && missing > 0; i++)
            {
                var room = rooms[(start + i) % rooms.Length];
                if (room.IsBoardingVessel || room.IsVacuum || room.IsContaminated) continue;
                var result = World.SpawnSalvage(room, random.NextDouble() < (rules.DisabledChance ?? 0.5f), out _);
                if (result.Succeeded) missing--;
                else if (result.Status != ActionStatus.Unavailable) break;
            }
        }

        internal static void Finish()
        {
            var rules = active;
            Reset();
            if (rules == null || Cargo.Player?.CurrentDockedDungeon != rules.Ship) return;
            PlaceMissingDrones(rules);
            Populating.Raise(rules);
        }

        internal static void Reset()
        {
            foreach (var action in restore) action();
            restore.Clear();
            active = null;
            retrying = false;
        }

        public static Helper.DungeonDefinition[] Definitions(DungeonTypeEnum type) =>
            Helper.GetAllDungeonDefinition(type)?.ToArray() ?? new Helper.DungeonDefinition[0];

        public static ActionResult UseClass(DungeonInfo ship, string definition, string className) =>
            GameActions.Run("ship.class", ship, () =>
            {
                if (ship == null || World.IsLoaded || GalaxyMapManager.Instance == null)
                    return World.Blocked("Select a ship on the map.");
                foreach (var def in Definitions(ship.DungeonType))
                {
                    if (def.name != definition || def.CountClass == 0) continue;
                    foreach (var variant in def.GetClassList())
                        if (variant.name == className)
                        {
                            ship.Definition = new KeyValuePair<Helper.DungeonDefinition, Helper.DungeonClassDefinition>(def, variant);
                            return ActionResult.Success;
                        }
                }
                return ActionResult.Reject("Unknown class for this type of ship.");
            });

        public static ActionResult Generate(DungeonInfo ship) => GameActions.Run("ship.generate", ship, () =>
        {
            if (GalaxyMapManager.Instance == null || ship == null || World.IsLoaded || GlobalSettings.IsTutorial)
                return World.Blocked("Choose a campaign encounter before boarding.");
            ship.IsDesignedShip = false;
            return ActionResult.Success;
        });

        /// <summary>Replace this ship's saved infestation list with independent seeded rolls.</summary>
        public static ActionResult Infest(DungeonInfo ship, int seed, float swarm, float brute, float slime, float patrol) =>
            GameActions.Run("ship.infest", ship, () =>
            {
                if (ship == null || ship.Parent == null || GalaxyMapManager.Instance == null || World.IsLoaded)
                    return World.Blocked("Select a derelict on the map.");
                float[] probabilities = { swarm, brute, slime, patrol };
                foreach (float value in probabilities)
                    if (!ItemSpec.Valid(value) || value > 1) return ActionResult.Reject("Use probabilities from 0 to 1.");
                var random = new Random(seed);
                GalaxySaveFile.ClearAll(ship.GroupKey, "ITYPE");
                ship.ClearInfestationType();
                for (int i = 0; i < probabilities.Length; i++)
                    if (random.NextDouble() < probabilities[i]) ship.AddInfestationType((ShipInfestationType)(i + 1));
                return ActionResult.Success;
            });
    }

    [HarmonyPatch(typeof(DungeonGenerator), "InitializeDungeon")]
    internal static class GeneratorPatch
    {
        private static void Prefix(DungeonGenerator __instance, ref int __0, ref int __1) =>
            ShipGeneration.Configure(__instance, ref __0, ref __1);
    }

    [HarmonyPatch(typeof(LocalPlayer), "set_CurrentDungeonProperty")]
    internal static class GenerationSettingsPatch
    {
        private static void Prefix(ref Helper.DungeonProperty __0) => ShipGeneration.Settings(ref __0);
    }

    [HarmonyPatch(typeof(DungeonManager), "RandomlyPlaceLoot")]
    internal static class ScrapQuantityPatch
    {
        private static void Prefix(ref int ___actualHiddenLootItems, ref int ___actualVisibleLootItems) =>
            ShipGeneration.Scrap(ref ___actualHiddenLootItems, ref ___actualVisibleLootItems);
    }
}
