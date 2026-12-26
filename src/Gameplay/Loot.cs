using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public static class Loot
    {
        internal static readonly Dictionary<LootItem, Ingredient> bonuses = new Dictionary<LootItem, Ingredient>();
        public static ContentRegistry<LootTable> Tables { get; } = new ContentRegistry<LootTable>();
        public static GameEvent<LootHandle> Dropped { get; } = new GameEvent<LootHandle>("loot.drop");
        public static GameEvent<Ingredient> Delivered { get; } = new GameEvent<Ingredient>("loot.delivered");
        internal static bool Contains(LootItem item)
        {
            var items = DungeonManager.Instance?.LootItems;
            return item != null && !item.collected && items != null && Array.IndexOf(items, item) >= 0;
        }

        public static LootHandle[] All
        {
            get
            {
                var list = new List<LootHandle>();
                if (World.IsLoaded && DungeonManager.Instance.LootItems != null)
                    foreach (var loot in DungeonManager.Instance.LootItems)
                        if (loot != null && !loot.collected) list.Add(new LootHandle(loot));
                return list.ToArray();
            }
        }

        public static ActionResult Place(RoomHandle room, Vector2 position, out LootHandle placed,
            bool hidden = false, string table = null, int seed = 0)
        {
            LootHandle item = null;
            var result = GameActions.Run("loot.place", room, () =>
            {
                if (room == null || !room.IsCurrent || DungeonManager.Instance.IsExiting) return World.Stale();
                if (!World.Finite(position.x) || !World.Finite(position.y) ||
                    !room.Bounds.Contains(new Vector3(position.x, position.y, room.Center.z)))
                    return ActionResult.Reject("Choose a point inside this room.");
                var choices = Tables.Get(table);
                if (table != null && choices == null) return World.Blocked("Loot table unavailable.");
                var manager = DungeonManager.Instance;
                int count = manager.LootItems?.Length ?? 0;
                manager.PlaceLootInRoom(room.Native, hidden, new Vector3(position.x, position.y, 0),
                    false, new System.Random(seed));
                if (manager.LootItems == null || count >= manager.LootItems.Length) return World.Blocked("No drop.");
                var loot = manager.LootItems[count];
                var bonus = choices?.Roll(seed);
                if (bonus != null) bonuses.Add(loot, bonus);
                item = new LootHandle(loot);
                Dropped.Raise(item);
                return ActionResult.Success;
            });
            placed = item;
            return result;
        }

        internal static void Death(BaseEnemy enemy)
        {
            var table = Enemies.Detail(enemy)?.Spec?.LootTable;
            if (table == null || Tables.Get(table) == null || enemy.CurrentRoom == null) return;
            var room = World.Wrap(enemy.CurrentRoom);
            var point = room.Bounds.ClosestPoint(enemy.Position);
            Place(room, point, out _, table: table, seed: enemy.Id);
        }
    }

    public sealed class LootHandle : MissionObject<LootItem>
    {
        internal LootHandle(LootItem loot) : base(loot) { }
        internal override bool Contains(LootItem item) => Loot.Contains(item);

        public Ingredient Bonus => Loot.bonuses.TryGetValue(Native, out var item) ? item : null;
        public RoomHandle Room => World.Wrap(Native.roomLocation);
        public Vector3 Position => Native.transform.position;
        public bool Hidden => !Native.DefaultVisible;
        public bool Visible => Native.Show;
        public bool CanGather => Native.CanGather();

        public ActionResult SetHidden(bool hidden) => Act("loot.visibility", item =>
        {
            item.DefaultVisible = !hidden;
            if (hidden) item.DisableUI();
            else item.EnableUI();
            item.UpdateCameraView();
            return ActionResult.Success;
        });

        public ActionResult SetBonus(Ingredient contents) => Act("loot.contents", item =>
        {
            if (contents == null) Loot.bonuses.Remove(item);
            else
            {
                if (Equipment.Items.Get(contents.Id) == null) return World.Blocked("Unknown item.");
                Loot.bonuses[item] = contents;
            }
            return ActionResult.Success;
        });
    }

    public sealed partial class DroneHandle
    {
        /// <summary>Instantly gather one discovered scrap pile in this room.</summary>
        public ActionResult Gather(LootHandle loot) => Act("drone.gather", drone =>
        {
            if (loot == null || !loot.IsCurrent) return World.Stale();
            var item = loot.Native;
            if (!item.Show || item.roomLocation == null || item.roomLocation != drone.CurrentRoom ||
                drone.IsDead || IsSalvage || drone.isGatheringLoot || drone.isPumpingFuel)
                return World.Blocked("Choose visible scrap in the drone's room.");
            var gatherer = drone.Upgrades.Find(upgrade => upgrade is GathererUpgrade && !upgrade.IsBroken) as GathererUpgrade;
            if (gatherer == null) return World.Blocked("A working gatherer is required.");
            item.Collect();
            gatherer.ExternalScrapAdd(item);
            item.GetComponent<Renderer>().enabled = false;
            return ActionResult.Success;
        });
    }

    // The game clears each returning gatherer when synchronizing mission drones.
    [HarmonyPatch(typeof(GathererUpgrade), "ClearLoot")]
    internal static class LootTransferPatch
    {
        private static void Prefix(GathererUpgrade __instance)
        {
            if (Loot.bonuses.Count == 0 || !World.IsLoaded || !DungeonManager.Instance.IsExiting) return;
            foreach (var scrap in __instance.LootItems.ToArray())
            {
                if (scrap == null || !Loot.bonuses.TryGetValue(scrap, out var contents)) continue;
                Loot.bonuses.Remove(scrap);
                if (Equipment.Current?.Grant(contents.Id, contents.Count).Succeeded == true)
                    Loot.Delivered.Raise(contents);
            }
        }
    }
}
