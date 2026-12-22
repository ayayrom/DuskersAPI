using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DuskersAPI
{
    public sealed partial class EnemyHandle
    {
        /// <summary>Opt in a named custom enemy to returning on later visits to this ship.</summary>
        public ActionResult Persist(bool enabled = true) => Act("enemy.persist", enemy =>
        {
            if (IsDead || TypeId == null || Kind == EnemyKind.Swarm && !IsAlpha)
                return World.Blocked("Choose a live custom enemy or swarm alpha.");
            return Enemies.Remember(enemy, enabled);
        });

        public string PersistenceKey => Enemies.Detail(Native)?.PersistenceKey;
    }

    public static partial class Enemies
    {
        private static readonly Dictionary<string, ContentState> saves = new Dictionary<string, ContentState>();
        private static ModStorage store;
        private static string key;

        internal static void LoadShip()
        {
            store = null;
            saves.Clear();
            var ship = Cargo.Player?.CurrentDockedDungeon;
            if (ship == null || EnemyManager.Instance == null) return;
            try
            {
                var storage = ModStorage.Open(Plugin.PluginId, SaveScope.Campaign);
                key = "enemies." + ship.InternalId.ToString(CultureInfo.InvariantCulture);
                string data = storage.Read(key);
                if (!string.IsNullOrEmpty(data))
                    foreach (string line in data.Split('\n'))
                    {
                        var state = ContentState.Parse(line);
                        if (state.Schema != 1 || string.IsNullOrEmpty(state["key"]) || state.Integer("index", -1) < 0 ||
                            !World.Positive(state.Number("health"))) throw new InvalidDataException("Invalid saved enemy.");
                        saves.Add(state["key"], state);
                    }
                store = storage;
                foreach (var state in new List<ContentState>(saves.Values))
                {
                    // Undiscovered rooms have no label, and discovery order can
                    // change the labels. Use the board's room index first.
                    var rooms = DungeonManager.Instance.rooms;
                    int index = state.Integer("index");
                    var room = index < rooms.Length ? World.Wrap(rooms[index]) : World.FindRoom(state["room"]);
                    if (room == null || Types.Get(state.Id) == null || !Spawn(state.Id, room, out var enemy).Succeeded) continue;
                    Detail(enemy.Native, true).PersistenceKey = state["key"];
                    Health.SetValue(enemy.Native, Math.Min(enemy.MaxHealth, state.Number("health")));
                }
            }
            catch (Exception error)
            {
                store = null;
                Api.Report(Plugin.PluginId, "enemy.load", error);
            }
        }

        internal static ActionResult Remember(BaseEnemy enemy, bool enable)
        {
            if (store == null || !store.IsCurrent || enemy.CurrentRoom == null)
                return World.Blocked("No persistent ship or room.");
            var info = Detail(enemy, true);
            var prior = info.PersistenceKey;
            var name = prior ?? Guid.NewGuid().ToString("N");
            saves.TryGetValue(name, out var before);
            info.PersistenceKey = enable ? name : null;
            if (!enable) saves.Remove(name);
            try { WriteShip(); }
            catch
            {
                info.PersistenceKey = prior;
                if (before == null) saves.Remove(name);
                else saves[name] = before;
                throw;
            }
            return ActionResult.Success;
        }

        private static void WriteShip()
        {
            foreach (var pair in tracked)
            {
                var enemy = pair.Key;
                var detail = pair.Value;
                if (detail.PersistenceKey == null) continue;
                if (enemy == null || detail.Removed || enemy.IsDead && !(enemy is SlimeEnemy slime && slime.IsHibernating))
                {
                    saves.Remove(detail.PersistenceKey);
                    continue;
                }
                if (enemy.CurrentRoom == null) continue;
                int index = Array.IndexOf(DungeonManager.Instance.rooms, enemy.CurrentRoom);
                if (index < 0) continue;
                var record = new ContentState(detail.Id)
                {
                    ["key"] = detail.PersistenceKey,
                    ["room"] = RoomInfo.ReadLabel(enemy.CurrentRoom)
                };
                record.Set("index", index);
                record.Set("health", enemy.CurrentHitPoints > 0 ? enemy.CurrentHitPoints : enemy.TotalHitpoints);
                saves[detail.PersistenceKey] = record;
            }
            var lines = new List<string>();
            foreach (var state in saves.Values) lines.Add(state.Serialize());
            store.Write(key, string.Join("\n", lines.ToArray()));
        }

        internal static void SaveShip()
        {
            if (store == null || saves.Count == 0 || !store.IsCurrent) return;
            try { WriteShip(); }
            catch (Exception error) { Api.Report(Plugin.PluginId, "enemy.save", error); }
        }
    }
}
