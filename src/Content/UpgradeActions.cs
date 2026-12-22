using System;

namespace DuskersAPI
{
    public sealed partial class Loadout
    {
        internal ActionResult TransferShip(int previous, int next, int capacity) =>
            Edit("transfer-ship", next, batch =>
            {
                if (previous == next) return ActionResult.Success;
                int slot = 0;
                foreach (var item in items)
                {
                    if (!item.IsInstalled || item.Kind != ItemKind.ShipUpgrade || item.HostId != previous) continue;
                    while (slot < capacity && At(ItemKind.ShipUpgrade, next, slot) != null) slot++;
                    if (slot < capacity && !item.IsBroken && !item.IsMissing && host.CanMount(item.Kind, next, slot))
                        Move(batch, item, next, slot++);
                    else Move(batch, item, 0, -1);
                }
                return ActionResult.Success;
            });

        public ActionResult Install(ModItem item, int hostId, int slot, bool swap = false) => Edit("install", item, batch =>
        {
            if (!Owned(item) || item.Kind == ItemKind.Material || item.IsActive || item.IsBroken ||
                item.IsInstalled && item.Kind == ItemKind.PermanentSystem ||
                slot < 0 || !host.CanMount(item.Kind, hostId, slot)) return Block("Unavailable equipment or slot.");
            var other = At(item.Kind, hostId, slot);
            if (other == item) return ActionResult.Reject("Already installed here.");
            if (other != null)
            {
                if (!swap || other.IsMissing || other.IsActive || other.Kind == ItemKind.PermanentSystem)
                    return Block("Slot occupied.");
                if (item.IsInstalled && !host.CanMount(other.Kind, item.HostId, item.Slot))
                    return Block("The previous slot is unavailable.");
                Move(batch, other, item.HostId, item.Slot);
            }
            Move(batch, item, hostId, slot);
            return ActionResult.Success;
        });

        public ActionResult Remove(ModItem item) => Edit("remove", item, batch =>
        {
            if (item == null || !items.Contains(item) || !item.IsInstalled || item.IsActive ||
                item.Kind == ItemKind.PermanentSystem && !item.IsMissing)
                return Block("Not removable.");
            Move(batch, item, 0, -1);
            return ActionResult.Success;
        });

        private void Move(Batch batch, ModItem item, int target, int slot)
        {
            var row = batch.Change(item, slot >= 0 ? ItemOperation.Installed : ItemOperation.Removed);
            row.Slot = slot;
            row.Host = target;
            row.Armed = false;
            bool powered = slot >= 0 && !item.IsMissing && !item.IsBroken && host.Powered(item.Kind, target, slot);
            if (row.Powered != powered)
                batch.Change(item, powered ? ItemOperation.Powered : ItemOperation.Unpowered).Powered = powered;
        }

        public ActionResult Arm(ModItem item, bool armed = true) => Edit("arm", item, batch =>
        {
            if (!Owned(item) || !item.IsInstalled || item.IsActive || item.IsBroken) return Block("Cannot change armed state.");
            batch.Change(item, armed ? ItemOperation.Armed : ItemOperation.Disarmed).Armed = armed;
            return ActionResult.Success;
        });

        public ActionResult Activate(ModItem item, object target = null) => Edit("activate", item, batch =>
        {
            if (!Owned(item) || !item.IsInstalled || item.IsBroken || !host.Powered(item.Kind, item.HostId, item.Slot))
                return Block("Upgrade missing, broken or unpowered.");
            var spec = item.Definition.Upgrade;
            if (item.IsActive || item.Cooldown > 0) return Block("Already in use or cooling down.");
            if (spec.RequiresArming && !item.IsArmed) return Block("Arm the upgrade first.");
            int capacity = item.Capacity;
            if (capacity > 0 && item.Charges <= 0) return Block("Out of charges.");
            var request = new ActivationRequest(item, target);
            Equipment.Activating.Raise(request);
            if (request.IsCancelled) return ActionResult.Reject(request.Reason, ActionStatus.Cancelled);
            if (item.Definition?.Upgrade != spec || !host.Powered(item.Kind, item.HostId, item.Slot))
                return Block("Upgrade or power changed.");
            bool failed = spec.FailureChance > 0 && host.Roll() < spec.FailureChance;
            var row = batch.Change(item, failed ? ItemOperation.Broken : ItemOperation.Activated, target);
            row.Uses = checked(row.Uses + 1);
            row.LastMission = host.MissionId;
            row.History.Add((row.LastMission ?? "map") + (failed ? " failed" : " activated"));
            if (row.History.Count > 32) row.History.RemoveAt(0);
            if (capacity > 0) row.Charges--;
            if (failed)
            {
                Break(row, item, batch);
                batch.Outcome = ActionResult.Reject("Upgrade failed and broke.", ActionStatus.Failed);
            }
            else
            {
                row.Powered = true;
                row.Active = spec.Duration;
                row.Cooldown = row.Scale(spec.Cooldown, true);
                Wear(batch, item, row, spec.WearPerUse);
            }
            return ActionResult.Success;
        });

        public ActionResult Cancel(ModItem item) => Edit("cancel", item, batch =>
        {
            if (item == null || !items.Contains(item) || !item.IsActive) return Block("No active use.");
            batch.Change(item, ItemOperation.Cancelled).Active = 0;
            return ActionResult.Success;
        });

        public ActionResult Break(ModItem item) => Edit("break", item, batch =>
        {
            if (!Owned(item) || item.IsBroken || item.Kind == ItemKind.Material) return Block("No working upgrade.");
            Break(batch.Change(item, ItemOperation.Broken), item, batch);
            return ActionResult.Success;
        });

        private static void Break(ItemData row, ModItem item, Batch batch)
        {
            row.Wear = 1;
            row.Armed = false;
            if (row.Active > 0) batch.Change(item, ItemOperation.Cancelled).Active = 0;
            if (row.Powered) batch.Change(item, ItemOperation.Unpowered).Powered = false;
        }

        private static void Wear(Batch batch, ModItem item, ItemData row, float amount)
        {
            float extra = row.Scale(amount, false);
            if (extra <= 0) return;
            row.Wear = Math.Min(1, row.Wear + extra);
            batch.Change(item, row.Wear >= 1 ? ItemOperation.Broken : ItemOperation.Worn);
            if (row.Wear >= 1) Break(row, item, batch);
        }

        public ActionResult Repair(ModItem item) => Edit("repair", item, batch =>
        {
            if (!Owned(item) || item.Wear <= 0 || item.Kind == ItemKind.Material) return Block("No damage to repair.");
            batch.Scrap = -item.Definition.Upgrade.RepairPrice;
            var row = batch.Change(item, ItemOperation.Repaired);
            row.Wear = 0;
            if (!row.Powered && item.IsInstalled && host.Powered(item.Kind, item.HostId, item.Slot))
                batch.Change(item, ItemOperation.Powered).Powered = true;
            return ActionResult.Success;
        });

        public ActionResult Recharge(ModItem item, int amount) => Edit("recharge", item, batch =>
        {
            if (!Owned(item) || item.Kind == ItemKind.Material || amount <= 0 || amount > item.Capacity - item.Charges)
                return Block("Invalid refill.");
            batch.Scrap = checked(-amount * item.Definition.Upgrade.ChargePrice);
            batch.Change(item, ItemOperation.Recharged).Charges += amount;
            return ActionResult.Success;
        });

        public ActionResult Modify(ModItem item, string modificationId) => Edit("modify", item, batch =>
        {
            var spec = Equipment.Modifications.Get(modificationId);
            if (spec == null || !Owned(item) || item.IsActive || item.Kind == ItemKind.Material ||
                item.Stacks(modificationId) >= spec.MaxStacks || !spec.Eligible(item))
                return Block("Modification unavailable, incompatible or at its stack limit.");
            foreach (var ingredient in spec.ingredients)
            {
                var result = batch.Take(ingredient.Id, ingredient.Count);
                if (!result.Succeeded) return result;
            }
            batch.Scrap = -spec.Price;
            var row = batch.Change(item, ItemOperation.Modified, modificationId);
            row.Mods.Add(modificationId);
            row.Charges = Math.Min(row.Capacity, checked(row.Charges + spec.ExtraCharges));
            row.Scale(item.Definition.Upgrade.Cooldown, true);
            row.Scale(1, false);
            return ActionResult.Success;
        });

        internal ActionResult Travel(int days)
        {
            if (days <= 0 || items.Count == 0) return ActionResult.Success;
            return Edit("travel", days, batch =>
            {
                foreach (var item in items)
                {
                    if (!item.IsInstalled || item.IsMissing || item.IsBroken ||
                        !host.CanMount(item.Kind, item.HostId, item.Slot)) continue;
                    var row = batch.Change(item, ItemOperation.Updated);
                    row.Days = checked(row.Days + days);
                    Wear(batch, item, row, item.Definition.Upgrade.WearPerDay * days);
                }
                return ActionResult.Success;
            });
        }
    }
}
