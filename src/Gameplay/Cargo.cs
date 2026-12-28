using System;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    public enum Supply { Scrap, Propulsion, Reserve, Jump, Rations }

    public sealed class CargoChange
    {
        public Inventory Inventory { get; }
        public Supply? Resource { get; }
        public int Previous { get; }
        public int Current { get; }
        internal CargoChange(Inventory inventory, Supply? resource = null, int previous = 0, int current = 0)
        { Inventory = inventory; Resource = resource; Previous = previous; Current = current; }
    }

    /// <summary>Native ship stores for the active campaign. Training has no campaign inventory.</summary>
    public static class Cargo
    {
        private const string RationsKey = "DUSKERSAPI_RATIONS";
        private const string SpaceKey = "DUSKERSAPI_CAPACITY";
        private static readonly MethodInfo resize = AccessTools.PropertySetter(typeof(Inventory), "MaxInventorySpace");

        public static GameEvent<CargoChange> Changed { get; } = new GameEvent<CargoChange>("cargo.change");
        public static GameEvent<LootItem> Collected { get; } = new GameEvent<LootItem>("cargo.collect");
        public static GameEvent<GathererUpgrade> FuelCollected { get; } = new GameEvent<GathererUpgrade>("cargo.extract");

        internal static LocalPlayer Player => GameThread.IsCurrent && Campaign.Id != null &&
            (GalaxyMapManager.Instance != null || World.IsLoaded) ? GlobalSettings.GameState?.ThePlayer : null;

        /// <summary>Raw inventory. Null outside a loaded campaign.</summary>
        public static Inventory Native => Player?.Inventory;
        public static bool Available => Native != null && Player.MyShip != null;
        public static IInventoryItem[] Items => Native?.Items.ToArray() ?? new IInventoryItem[0];
        public static int Capacity => Native?.MaxInventorySpace ?? 0;
        public static int RationsToNextDerelict => Player?.RationsNeededForClosestUnvisitedDungeon ?? 0;

        public static int Get(Supply resource)
        {
            if (!Available) throw new InvalidOperationException("No campaign inventory.");
            return Read(Native, resource);
        }

        internal static int Read(Inventory inventory, Supply resource)
        {
            switch (resource)
            {
                case Supply.Scrap: return inventory.Scrap;
                case Supply.Propulsion: return inventory.PropulsionFuelCharge;
                case Supply.Reserve: return inventory.PropulsionFuelReserve;
                case Supply.Jump: return inventory.JumpFuel;
                case Supply.Rations: return UniverseSaveFile.Get(RationsKey, 0);
                default: throw new ArgumentOutOfRangeException(nameof(resource));
            }
        }

        public static int Limit(Supply resource)
        {
            if (!Available) return 0;
            switch (resource)
            {
                case Supply.Scrap: return Player.MyShip.ScrapMax;
                case Supply.Propulsion: return Math.Min(Player.MyShip.PFuelMax, int.MaxValue - Native.PropulsionFuelReserve);
                case Supply.Reserve: return int.MaxValue - Native.PropulsionFuelCharge;
                case Supply.Jump:
                case Supply.Rations: return int.MaxValue;
                default: return 0;
            }
        }

        public static ActionResult Set(Supply resource, int amount) =>
            GameActions.Run("cargo.set", resource, () => Write(resource, amount));

        public static ActionResult Add(Supply resource, int delta) =>
            GameActions.Run("cargo.add", resource, () =>
            {
                if (!Available) return World.Blocked("No campaign inventory.");
                if (!Enum.IsDefined(typeof(Supply), resource)) return ActionResult.Reject("Unknown supply.");
                return Write(resource, (long)Get(resource) + delta);
            });

        private static ActionResult Write(Supply resource, long amount)
        {
            if (!Available) return World.Blocked("No campaign inventory.");
            if (amount < 0 || amount > Limit(resource)) return ActionResult.Reject("Insufficient stock or capacity.");
            var inventory = Native;
            int value = (int)amount;
            switch (resource)
            {
                case Supply.Scrap: inventory.Scrap = value; break;
                case Supply.Propulsion: inventory.AddSpecificPropulsionChargeFuel(value); break;
                case Supply.Reserve: inventory.PropulsionFuelReserve = value; break;
                case Supply.Jump: inventory.JumpFuel = value; break;
                case Supply.Rations:
                    int previous = Get(resource);
                    UniverseSaveFile.Save(RationsKey, value);
                    if (previous != value) Changed.Raise(new CargoChange(inventory, resource, previous, value));
                    break;
                default: return ActionResult.Reject("Unknown supply.");
            }
            return ActionResult.Success;
        }

        public static int Count(InventoryTypeEnum category)
        {
            int count = 0;
            if (Native != null)
                foreach (var item in Native.Items)
                    if (item != null && item.InventoryType == category) count++;
            return count;
        }

        /// <summary>The game checks space independently for each type of upgrade.</summary>
        public static ActionResult Resize(int slotsPerCategory) => GameActions.Run("cargo.resize", slotsPerCategory, () =>
        {
            if (!Available) return World.Blocked("No campaign inventory.");
            if (slotsPerCategory < 0 || slotsPerCategory < Count(InventoryTypeEnum.DroneUpgrade) ||
                slotsPerCategory < Count(InventoryTypeEnum.ShipUpgrade))
                return ActionResult.Reject("Remove excess cargo before reducing capacity.");
            resize.Invoke(Native, new object[] { slotsPerCategory });
            SaveCapacity(Native);
            Changed.Raise(new CargoChange(Native));
            return ActionResult.Success;
        });

        private static void SaveCapacity(Inventory inventory)
        {
            int slots = inventory.MaxInventorySpace;
            if (UniverseSaveFile.Get(SpaceKey, -1) != slots) UniverseSaveFile.Save(SpaceKey, slots);
        }

        private static bool IsPlayerCargo(Inventory inventory) => inventory != null && !GlobalSettings.IsTutorial &&
            !inventory.IsInstalledInventory && !inventory.isDataGalaxyLevel &&
            inventory.GroupKey == "PLAYER" && UniverseSaveFile.Instance != null;

        internal static void RefreshFromSnapshot()
        {
            var inventory = Native;
            if (World.IsLoaded || !IsPlayerCargo(inventory) || inventory.MaxInventorySpace < 0)
                throw new InvalidOperationException("Refresh player cargo on the campaign map.");
            // InitialRefresh loads the saved limit. Replace the previous fleet's
            // override first, including when the incoming limit is zero.
            SaveCapacity(inventory);
            inventory.InitialRefresh();
        }

        internal static void Restore(Inventory inventory)
        {
            if (!IsPlayerCargo(inventory)) return;
            int saved = UniverseSaveFile.Get(SpaceKey, -1);
            if (saved < 0) return;
            int drone = 0, ship = 0;
            foreach (var item in inventory.Items)
            {
                if (item is BaseDroneUpgrade) drone++;
                if (item is BaseShipUpgrade) ship++;
            }
            if (drone > saved || ship > saved) return;
            resize.Invoke(inventory, new object[] { saved });
        }

        /// <summary>Discard one specific cargo item. Installed equipment is never implicitly removed.</summary>
        public static ActionResult Discard(IInventoryItem item) => GameActions.Run("cargo.discard", item, () =>
        {
            if (!Available || item == null || !Native.Items.Contains(item)) return World.Stale();
            Native.RemoveInventoryItem(item);
            return ActionResult.Success;
        });

        public static ActionResult Equip(IDrone drone, int slot, BaseDroneUpgrade item) =>
            GameActions.Run("cargo.equip", item, () =>
            {
                if (!ValidSlot(drone, slot) || item == null || !Native.Items.Contains(item)) return World.Stale();
                if (item.IsBroken) return World.Blocked("Repair the upgrade first.");
                var prior = drone.Upgrades[slot];
                Native.RemoveInventoryItem(item);
                if (prior != null) drone.RemoveDroneUpgrade(slot);
                if (drone.AddDroneUpgrade(slot, item))
                {
                    if (prior != null) Store(prior);
                    return ActionResult.Success;
                }
                if (prior != null) drone.AddDroneUpgrade(slot, prior);
                Store(item);
                return World.Blocked("Drone refused upgrade.");
            });

        public static ActionResult Unequip(IDrone drone, int slot) => GameActions.Run("cargo.unequip", drone, () =>
        {
            if (!ValidSlot(drone, slot)) return World.Stale();
            var item = drone.Upgrades[slot];
            if (item == null) return ActionResult.Reject("Empty slot.");
            if (Count(item.InventoryType) >= Capacity) return World.Blocked("Cargo full.");
            drone.RemoveDroneUpgrade(slot);
            Store(item);
            return ActionResult.Success;
        });

        private static void Store(BaseDroneUpgrade item)
        {
            var inventory = Native;
            inventory.AddInventoryItem(item);
            item.SaveData(inventory.GroupKey, inventory.Items.IndexOf(item));
        }

        private static bool ValidSlot(IDrone drone, int slot) =>
            Available && !World.IsLoaded && drone != null && Player.Drones.Contains(drone) &&
            slot >= 0 && slot < drone.NumberOfUpgradeSlots && slot < drone.Upgrades.Count;
    }

    public sealed partial class DroneHandle
    {
        public int Scrap => Native.GetLootCount();
        public int PropulsionFuel => Native.GetPropulsionFuelCount();
        public int JumpFuel => Native.GetJumpFuelCount();
        public BaseDroneUpgrade[] Equipment => Native.Upgrades.ToArray();

        /// <summary>Transfer fuel immediately into the drone's gatherer. It still has to return to the ship.</summary>
        public ActionResult Extract(FuelAccess pump, int propulsion, int jump) => Act("drone.extract", drone =>
        {
            if (pump == null || pump.roomLocation == null || pump.roomLocation != drone.CurrentRoom ||
                !pump.roomLocation.roomItems.Contains(pump)) return World.Stale();
            if (propulsion < 0 || jump < 0 || (propulsion == 0 && jump == 0) ||
                propulsion > pump.countPropulsionFuel || jump > pump.countJumpFuel)
                return ActionResult.Reject("Invalid fuel amount.");
            if (drone.IsDead || IsSalvage || drone.isPumpingFuel || pump.IsStunned || pump.CurrentHitPoints <= 0)
                return World.Blocked("Drone or fuel access unavailable.");
            var gather = drone.Upgrades.Find(x => x is GathererUpgrade && !x.IsBroken) as GathererUpgrade;
            if (gather == null) return World.Blocked("A working gatherer is required.");
            if (propulsion > int.MaxValue - gather.propulsionFuel || jump > int.MaxValue - gather.jumpFuel)
                return ActionResult.Reject("Fuel overflow.");
            pump.hasBeenAccessedAtLeastOnce = true;
            pump.countPropulsionFuel -= propulsion;
            pump.countJumpFuel -= jump;
            gather.propulsionFuel += propulsion;
            gather.jumpFuel += jump;
            return ActionResult.Success;
        });
    }
}
