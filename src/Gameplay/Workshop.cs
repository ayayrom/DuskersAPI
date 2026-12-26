using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    /// <summary>One native modification, repair or refill at the quoted scrap cost.
    /// Recheck the offer after changing the target or returning to the map.</summary>
    public sealed class WorkshopOption
    {
        public object Target { get; }
        public Type ModificationType { get; }
        public string Name { get; }
        public string Description { get; }
        public int ScrapCost { get; }
        internal bool Redeemed;

        internal WorkshopOption(object target, IModification modification)
        {
            Target = target;
            ModificationType = modification.GetType();
            Name = modification.DisplayName;
            Description = modification.Description;
            ScrapCost = -modification.ScrapCost;
        }

        /// <summary>Apply once at this price. A changed price, missing target, veto or insufficient
        /// scrap leaves the purchase unmade. Query Options again for another refill.</summary>
        public ActionResult Apply() => GameActions.Run("workshop.apply", this, () => Workshop.Purchase(this));
    }

    /// <summary>Use the native campaign workshop on the map. Each purchase uses the game's
    /// eligibility checks and pays for one operation from the player's scrap.</summary>
    public static class Workshop
    {
        public static bool Available => GameThread.IsCurrent && Api.IsReady && !World.IsLoaded && Cargo.Available &&
            GalaxyMapManager.Instance != null && !GalaxyMapManager.Instance.isViewOnlyStarSystemView &&
            !Travel.IsMoving && !Travel.Resolving && !Boarding.Preparing &&
            ModificationUI.Instance?.IsShowing != true && TradeUI.Instance?.IsShowing != true;

        private static bool Owned(object target)
        {
            if (target is NonVisualDrone drone) return Cargo.Player.Drones.Contains(drone);
            if (target is BaseDroneUpgrade gear) return GalaxyMapManager.GetDroneUpgradeSlot(gear, out _) >= 0;
            if (target is BaseShipUpgrade system) return GalaxyMapManager.GetShipUpgradeSlot(system, out _) >= 0;
            if (target is SlotInfo slot) return ShipSystems.Ship.slotList?.Contains(slot) == true;
            return ReferenceEquals(target, ShipSystems.Ship);
        }

        // The game chooses the most worn repairable slot itself, ignoring SetTarget.
        // Never quote or charge for a different slot from the one the mod supplied.
        private static readonly FieldInfo selectedSlot = AccessTools.Field(typeof(RepairShipSlotMod), "_targetUpgrade");

        private static IModification Prepare(object target, IModification definition)
        {
            // ModificationsHelper returns shared menu templates. Selecting a target on
            // one of those would also redirect the native menu's next operation.
            var copy = definition.CopyModification();
            if (copy == null || ReferenceEquals(copy, definition) || copy.GetType() != definition.GetType()) return null;
            copy.SetTarget(target);
            if (!copy.CanApplyModToTarget() || copy.ScrapCost > 0 || copy.ScrapCost == int.MinValue) return null;
            if (copy is RepairShipSlotMod && !ReferenceEquals(selectedSlot?.GetValue(copy), target)) return null;
            return copy;
        }

        /// <summary>List applicable options, including those above the current budget. Supply a fleet
        /// drone, cargo or installed upgrade, the player's ship or one of its slots.</summary>
        public static WorkshopOption[] Options(object target)
        {
            if (!Available || !Owned(target)) return new WorkshopOption[0];
            var result = new List<WorkshopOption>();
            foreach (var definition in ModificationsHelper.GetModificationsForType(target.GetType()))
            {
                var job = Prepare(target, definition);
                if (job != null) result.Add(new WorkshopOption(target, job));
            }
            return result.ToArray();
        }

        internal static ActionResult Purchase(WorkshopOption quote)
        {
            if (!Available) return World.Blocked("Return to the campaign map and close the workshop or trade panel.");
            if (quote.Redeemed || !Owned(quote.Target)) return World.Stale();
            var definitions = ModificationsHelper.GetModificationsForType(quote.Target.GetType());
            var definition = definitions.Find(job => job.GetType() == quote.ModificationType);
            var purchase = definition == null ? null : Prepare(quote.Target, definition);
            if (purchase == null || purchase.ScrapCost != -quote.ScrapCost) return World.Stale();
            var inventory = Cargo.Native;
            if (inventory.Scrap < quote.ScrapCost) return World.Blocked("Insufficient scrap.");
            return CargoUpdates.Purchase(() =>
            {
                purchase.ApplyModToTarget();
                inventory.Scrap -= quote.ScrapCost;
                quote.Redeemed = true;
                return ActionResult.Success;
            });
        }

        /// <summary>Native scrap yield for a removable upgrade in cargo. Null for installed or missing gear.</summary>
        public static int? ScrapValue(IInventoryItem item)
        {
            if (!Available || !(item is BaseDroneUpgrade || item is BaseShipUpgrade unit && !unit.IsPermanentUpgrade) ||
                !Cargo.Native.Items.Contains(item)) return null;
            return ModificationsHelper.CalculateScrapValue(item);
        }

        /// <summary>Permanently convert one stored upgrade into scrap. Refuses to discard an overflow.</summary>
        public static ActionResult Recycle(IInventoryItem item) => GameActions.Run("workshop.recycle", item, () =>
        {
            var value = ScrapValue(item);
            if (!value.HasValue) return World.Stale();
            var inventory = Cargo.Native;
            if (value.Value > Cargo.Limit(Supply.Scrap) - inventory.Scrap)
                return World.Blocked("Make room for the full scrap yield.");
            return CargoUpdates.Purchase(() =>
            {
                inventory.RemoveInventoryItem(item);
                if (inventory.Items.Contains(item)) return World.Blocked("Could not remove the upgrade.");
                inventory.Scrap += value.Value;
                return ActionResult.Success;
            });
        });

        /// <summary>Scrap for one native assembly. Null when the recipe or definition is unavailable.</summary>
        public static int? CraftCost(DroneUpgradeType type)
        {
            if (!Available || !DroneAbilities.Available(type)) return null;
            // The active crafting panel also sells Tow, absent from CraftingHelper.GetAllItems().
            switch (type)
            {
                case DroneUpgradeType.Gatherer: return -new CraftGathererMod().ScrapCost;
                case DroneUpgradeType.Generator: return -new CraftGeneratorMod().ScrapCost;
                case DroneUpgradeType.Tow: return -new CraftTowMod().ScrapCost;
                default: return null;
            }
        }

        /// <summary>Assemble a gatherer, generator or tow upgrade into cargo for scrap.</summary>
        public static ActionResult Craft(DroneUpgradeType type, out BaseDroneUpgrade item)
        {
            BaseDroneUpgrade created = null;
            var result = GameActions.Run("workshop.craft", type, () =>
            {
                var cost = CraftCost(type);
                if (!cost.HasValue) return World.Blocked("Choose an available workshop recipe on the campaign map.");
                var inventory = Cargo.Native;
                if (inventory.Scrap < cost.Value) return World.Blocked("Insufficient scrap.");
                if (Cargo.Count(InventoryTypeEnum.DroneUpgrade) >= Cargo.Capacity) return World.Blocked("No cargo space.");
                var definition = DroneUpgradeFactory.UpgradeDefinitions.Find(d => d.Type == type);
                var recipe = new CraftableDroneUpgrade(definition.Name, cost.Value, type);
                return CargoUpdates.Purchase(() =>
                {
                    if (!(CraftingHelper.CraftItem(recipe) is BaseDroneUpgrade upgrade) || !Cargo.Player.AddToInventory(upgrade))
                        return World.Blocked("Cargo refused the upgrade.");
                    created = upgrade;
                    inventory.Scrap -= cost.Value;
                    return ActionResult.Success;
                });
            });
            item = created;
            return result;
        }
    }
}
