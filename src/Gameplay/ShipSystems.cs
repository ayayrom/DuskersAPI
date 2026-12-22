using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DuskersAPI
{
    public static partial class ShipSystems
    {
        public static DungeonInfo Ship => Cargo.Player?.MyShip;
        public static SlotInfo[] Slots => Ship?.slotList?.ToArray() ?? new SlotInfo[0];

        public static BaseShipUpgrade[] Installed
        {
            get
            {
                var result = new List<BaseShipUpgrade>();
                if (Ship?.InstalledInventory != null)
                    foreach (var item in Ship.InstalledInventory.ItemsCopy)
                        if (item is BaseShipUpgrade upgrade) result.Add(upgrade);
                return result.ToArray();
            }
        }

        public static BaseShipUpgrade Get(ShipUpgradeType type) =>
            Ship?.InstalledInventory != null ? Cargo.Player.GetInstalledShipUpgrade(type) : null;
        public static bool Working(ShipUpgradeType type) => Get(type)?.IsBroken == false;
        public static bool CanBypass(DungeonInfo ship) => ship != null &&
            (!ship.IsQuarantined || Working(ShipUpgradeType.Quarantine));

        private static bool OnMap => Ship?.InstalledInventory != null && GalaxyMapManager.Instance != null && !World.IsLoaded;
        private static bool Valid(ShipUpgradeType type) =>
            type > ShipUpgradeType.Unknown && type < ShipUpgradeType.NumberOfShipUpgradeTypes;

        private static bool HasFixedSystem => Array.Exists(Installed, item => item.IsPermanentUpgrade);

        public static ActionResult Grant(ShipUpgradeType type, bool install = false) =>
            GameActions.Run("ship.grant", type, () =>
            {
                if (!OnMap) return World.Blocked("Open the campaign map.");
                if (!Valid(type)) return ActionResult.Reject("Unknown ship upgrade.");
                if (install && Get(type) != null) return World.Blocked("Already installed.");
                // Inventory.AddInventoryItem places the one fixed system last.
                // Adding a second one can make its native slot lookup throw.
                if (install && type >= ShipUpgradeType.PermCannon && HasFixedSystem)
                    return World.Blocked("The ship already has a fixed system.");
                if (!install && type >= ShipUpgradeType.PermCannon)
                    return World.Blocked("Install a fixed system directly on a ship.");
                if (!install && Cargo.Count(InventoryTypeEnum.ShipUpgrade) >= Cargo.Capacity)
                    return World.Blocked("Ship upgrade inventory full.");
                var upgrade = ShipUpgradeFactory.CreateUpgrade(type);
                if (upgrade == null) return World.Blocked("No factory for this upgrade.");
                if (install)
                    return Cargo.Player.InstallShipUpgrade(upgrade, !upgrade.IsPermanentUpgrade)
                        ? ActionResult.Success : World.Blocked("No working slot for that upgrade.");
                return Cargo.Player.AddToInventory(upgrade) ? ActionResult.Success : World.Blocked("Upgrade rejected.");
            });

        public static ActionResult Install(BaseShipUpgrade upgrade) => GameActions.Run("ship.install", upgrade, () =>
        {
            if (!OnMap || upgrade == null || !Cargo.Native.Items.Contains(upgrade)) return World.Stale();
            if (upgrade.IsBroken || Get(upgrade.UpgradeType) != null) return World.Blocked("Broken or already installed.");
            if (upgrade.IsPermanentUpgrade && HasFixedSystem) return World.Blocked("The ship already has a fixed system.");
            var player = Cargo.Player;
            player.Inventory.RemoveInventoryItem(upgrade);
            bool installed = false;
            try { installed = player.InstallShipUpgrade(upgrade, !upgrade.IsPermanentUpgrade); }
            finally
            {
                if (!installed && !player.MyShip.InstalledInventory.Items.Contains(upgrade) && !player.Inventory.Items.Contains(upgrade))
                    player.AddToInventory(upgrade);
            }
            return installed ? ActionResult.Success : World.Blocked("No working slot for that upgrade.");
        });

        public static ActionResult Store(BaseShipUpgrade upgrade) => GameActions.Run("ship.store", upgrade, () =>
        {
            if (!OnMap || upgrade == null || !Ship.InstalledInventory.Items.Contains(upgrade)) return World.Stale();
            if (upgrade.IsPermanentUpgrade || Ship.GetSlotByUpgrade(upgrade) == null)
                return World.Blocked("Only a removable upgrade in a slot can be stored.");
            if (Cargo.Count(InventoryTypeEnum.ShipUpgrade) >= Cargo.Capacity) return World.Blocked("Inventory full.");
            var player = Cargo.Player;
            player.UninstallShipUpgrade(upgrade);
            if (player.MyShip.InstalledInventory.Items.Contains(upgrade)) return World.Blocked("Upgrade still installed.");
            if (player.Inventory.Items.Contains(upgrade) || player.AddToInventory(upgrade)) return ActionResult.Success;
            player.InstallShipUpgrade(upgrade);
            return World.Blocked("Inventory rejected the upgrade.");
        });

        public static ActionResult SetSlot(SlotInfo slot, float failureChance, int missions, bool broken) =>
            GameActions.Run("ship.slot", slot, () =>
            {
                if (!OnMap || slot == null || !Ship.slotList.Contains(slot)) return World.Stale();
                if (!ItemSpec.Valid(failureChance) || failureChance > 1 || missions < 0)
                    return ActionResult.Reject("Use a probability from 0 to 1 and a nonnegative mission count.");
                if (broken && slot.InstalledUpgrade != null) return World.Blocked("Store the installed upgrade before breaking its slot.");
                if (broken) slot.Break(); else slot.Fix();
                slot.BreakProbability = failureChance * 100f;
                slot.NumMissions = missions;
                return ActionResult.Success;
            });

        public static ActionResult ScannerRange(float near, float far) => GameActions.Run("ship.scanner-range", null, () =>
        {
            if (!OnMap || Mothership.Instance == null) return World.Blocked("Open the campaign map.");
            if (!World.Positive(near) || !World.Positive(far) || near > far)
                return ActionResult.Reject("Supply positive radii with near no greater than far.");
            Mothership.Instance.ShortRangeScannerRadius = near;
            Mothership.Instance.LongRangeScannerRadius = far;
            return ActionResult.Success;
        });

        public static ActionResult Scan(bool longRange) => GameActions.Run("ship.scan", longRange, () =>
        {
            if (!OnMap || Mothership.Instance == null || GalaxyMapManager.Instance.isViewOnlyStarSystemView)
                return World.Blocked("Open the current galaxy.");
            if (longRange && !Working(ShipUpgradeType.LongRangeScanner)) return World.Blocked("Long-range scanner unavailable.");
            if (longRange) Mothership.Instance.LongRangeScan(); else Mothership.Instance.ShortRangeScan();
            return ActionResult.Success;
        });

        public static ActionResult Survey(bool detectRadiation = false) => GameActions.Run("ship.survey", null, () =>
        {
            if (!World.IsLoaded || DungeonManager.Instance.IsExiting) return World.Blocked("Load a mission.");
            Devices.Survey();
            if (detectRadiation)
                foreach (var room in DungeonManager.Instance.rooms)
                    if (room != null) room.RevealRadiationOverlay();
            return ActionResult.Success;
        });

        public static RoomHandle[] Radiation => Array.FindAll(World.Rooms, r => r.IsContaminated ||
            (r.HazardsNow & RoomHazard.RadiationWarning) != 0);

        public static ActionResult Restock(ShipUpgradeType type, int count) => GameActions.Run("ship.restock", type, () =>
        {
            if (!(Get(type) is IStorageUpgrade storage)) return World.Blocked("Upgrade has no charges.");
            if (count < 0 || count > storage.Capacity) return ActionResult.Reject("Count outside upgrade capacity.");
            storage.OverrideQuantity(count);
            return storage.Quantity == count ? ActionResult.Success : World.Blocked("Charge count unchanged.");
        });
    }
}
