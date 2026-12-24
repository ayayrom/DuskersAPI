using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace DuskersAPI
{
    internal static class EventCheckpoint
    {
        private static readonly Type[] known = {
            typeof(AsteroidEvent), typeof(AirlockSealFailEvent), typeof(CloseCommandEvent),
            typeof(DoorFailEvent), typeof(RoomDestroyEvent)
        };
        private static readonly FieldInfo events = StateFields.Field(typeof(GameEventManager), "gameEventList");
        private static readonly FieldInfo removal = StateFields.Field(typeof(GameEventManager), "gameEventToRemoveList");
        private static readonly FieldInfo random = StateFields.Field(typeof(BaseGameEvent), "rnd");
        private static readonly FieldInfo rocks = StateFields.Field(typeof(AsteroidEvent), "asteroidGroupList");
        private static readonly FieldInfo seals = StateFields.Field(typeof(AirlockSealFailEvent), "processingAirlocks");
        private static readonly FieldInfo primary = StateFields.Field(typeof(RoomDestroyEvent), "redRooms");
        private static readonly FieldInfo secondary = StateFields.Field(typeof(RoomDestroyEvent), "yellowRooms");
        private static readonly FieldInfo chance = StateFields.Field(typeof(RoomDestroyEvent), "chanceOfPickingYellowRoom");
        private static readonly FieldInfo dungeon = StateFields.Field(typeof(RoomDestroyEvent), "dungeonManager");
        private static readonly FieldInfo cooling = StateFields.Field(typeof(BaseGameEvent), "isCoolingDown");
        private static readonly FieldInfo elapsed = StateFields.Field(typeof(BaseGameEvent), "eventTimerCurrent");
        private static readonly FieldInfo nextEnemy = StateFields.Field(typeof(EnemyManager), "_nextUniqueEnemyId");
        private static readonly FieldInfo slimeTimer = StateFields.Field(typeof(EnemyManager), "_slimeSpawnCheckTimer");
        private static readonly FieldInfo slimeCount = StateFields.Field(typeof(EnemyManager), "_slimesSpawnedSoFar");

        private static T Get<T>(object value, string field) => (T)StateFields.Field(value.GetType(), field).GetValue(value);
        private static void Put(object value, string field, object data) => StateFields.Field(value.GetType(), field).SetValue(value, data);
        internal static bool Supports(Type type) => Array.IndexOf(known, type) >= 0;
        private static bool Native(BaseGameEvent e) => e != null && Supports(e.GetType());

        internal static void Write(BinaryWriter w)
        {
            var manager = GameEventManager.Instance;
            var pending = manager == null ? null : (List<BaseGameEvent>)removal.GetValue(manager);
            var list = Array.FindAll(Hazards.NativeEvents, Native);
            w.Size(list.Length, 256);
            foreach (var e in list)
            {
                w.Write(Array.IndexOf(known, e.GetType()));
                w.Write(pending != null && pending.Contains(e));
                w.Write((bool)cooling.GetValue(e));
                w.Write((float)elapsed.GetValue(e));
                w.Write(e.Probability);
                w.Write(e.CheckFrequency);
                w.Write(e.Cooldown);
                w.Write(e.OneTimeEvent);
                w.Write(e.DifficultyFactor);
                RandomState.Write(w, (Random)random.GetValue(e));
                if (e is RoomDestroyEvent)
                {
                    WriteRooms(w, (List<Room>)primary.GetValue(e));
                    WriteRooms(w, (List<Room>)secondary.GetValue(e));
                    w.Write((int)chance.GetValue(e));
                }
                if (e is AsteroidEvent || e is AirlockSealFailEvent) WritePending(w, e);
            }
            var enemies = EnemyManager.Instance;
            w.Write(enemies == null ? 0f : (float)slimeTimer.GetValue(enemies));
            w.Write(enemies == null ? 0 : (int)slimeCount.GetValue(enemies));
            w.Write(enemies == null ? 1 : (int)nextEnemy.GetValue(enemies));
            w.Write(GlobalSettings.CrippledCommandList?.Contains("close") == true);
        }

        private static void WriteRooms(BinaryWriter w, List<Room> rooms)
        {
            w.Size(rooms?.Count ?? 0, 1024);
            if (rooms != null) foreach (var room in rooms) w.Reference(room, false);
        }

        private static List<Room> ReadRooms(BinaryReader r)
        {
            int count = r.Number(0, 1024);
            if (count == 0) return null;
            var list = new List<Room>();
            for (int i = 0; i < count; i++)
            {
                var room = r.Reference<Room>(false);
                if (room.boardingVessel) throw new InvalidDataException("Invalid radiation target.");
                list.Add(room);
            }
            return list;
        }

        private static void WritePending(BinaryWriter w, BaseGameEvent e)
        {
            bool impact = e is AsteroidEvent;
            var list = (IList)(impact ? rocks : seals).GetValue(e);
            w.Size(list?.Count ?? 0, 1024);
            if (list == null) return;
            foreach (var item in list)
            {
                w.Reference(Get<Corridor>(item, impact ? "dockedCorridor" : "airlock"), impact);
                w.Write(Get<float>(item, impact ? "timerIncomming" : "timerToBreak"));
                if (impact)
                {
                    w.Write(Get<bool>(item, "warningFired"));
                    var rooms = Get<List<Room>>(item, "potRoomList");
                    var odds = Get<List<float>>(item, "potPerList");
                    w.Size(rooms.Count, 1024);
                    for (int i = 0; i < rooms.Count; i++) { w.Reference(rooms[i]); w.Write(odds[i]); }
                }
                else
                {
                    w.Write(Get<bool>(item, "hasShownSecondWarning"));
                    w.Write(Get<bool>(item, "isBreaking"));
                    w.Write(Get<bool>(item, "isPendingRestartEvent"));
                    w.Write(Get<float>(item, "timerToRestartEvent"));
                }
            }
        }

        private static IList ReadPending(BinaryReader r, bool impact, Random stream)
        {
            int count = r.Number(0, 1024);
            if (count == 0) return null;
            var type = (impact ? rocks : seals).FieldType;
            var entry = type.GetGenericArguments()[0];
            var result = (IList)Activator.CreateInstance(type);
            for (int i = 0; i < count; i++)
            {
                var corridor = r.Reference<Corridor>(impact);
                if (corridor != null && !corridor.IsAirlock) throw new InvalidDataException("Invalid event airlock.");
                float timer = r.Real(0, 10000000);
                if (impact)
                {
                    var item = Activator.CreateInstance(entry, new object[] { stream });
                    Put(item, "dockedCorridor", corridor);
                    Put(item, "timerIncomming", timer);
                    Put(item, "warningFired", r.Flag());
                    int length = r.Number(1, 1024);
                    var rooms = new List<Room>();
                    var odds = new List<float>();
                    for (int j = 0; j < length; j++)
                    {
                        rooms.Add(r.Reference<Room>());
                        odds.Add(r.Real(0, 1));
                    }
                    Put(item, "potRoomList", rooms);
                    Put(item, "potPerList", odds);
                    result.Add(item);
                }
                else
                {
                    var item = Activator.CreateInstance(entry, true);
                    Put(item, "airlock", corridor);
                    Put(item, "timerToBreak", timer);
                    Put(item, "hasShownSecondWarning", r.Flag());
                    bool breaking = r.Flag(), restarting = r.Flag();
                    if (breaking && restarting) throw new InvalidDataException("Conflicting airlock timers.");
                    Put(item, "isBreaking", breaking);
                    Put(item, "isPendingRestartEvent", restarting);
                    Put(item, "timerToRestartEvent", r.Real());
                    result.Add(item);
                }
            }
            return result;
        }

        // Stage new native data without AddEvent, which would run Initalize and
        // reroll hazards. Keep third-party event instances and their relative order.
        internal static void Read(BinaryReader r, List<Action> apply)
        {
            var manager = GameEventManager.Instance;
            int count = r.Number(0, 256);
            if (manager == null && count != 0) throw new InvalidDataException("Missing mission event manager.");
            var active = new List<BaseGameEvent>();
            var retiring = new List<BaseGameEvent>();
            var existing = new List<BaseGameEvent>(Hazards.NativeEvents);
            for (int i = 0; i < count; i++)
            {
                var type = known[r.Number(0, known.Length - 1)];
                var e = existing.Find(x => x != null && x.GetType() == type);
                if (e == null) e = (BaseGameEvent)Activator.CreateInstance(type, new object[] { 0 });
                else existing.Remove(e);
                active.Add(e);
                if (r.Flag()) retiring.Add(e);
                bool cooldown = r.Flag();
                float time = r.Real(0, 10000000), odds = r.Real(0, 100), frequency = r.Real(0, 10000000);
                float delay = r.Real(0, 10000000);
                bool once = r.Flag();
                float difficulty = r.Real();
                var stream = new RandomState(r).Create();
                apply.Add(() =>
                {
                    cooling.SetValue(e, cooldown);
                    elapsed.SetValue(e, time);
                    Put(e, "Probability", odds);
                    Put(e, "CheckFrequency", frequency);
                    Put(e, "Cooldown", delay);
                    Put(e, "OneTimeEvent", once);
                    Put(e, "DifficultyFactor", difficulty);
                    random.SetValue(e, stream);
                });
                if (e is RoomDestroyEvent)
                {
                    var red = ReadRooms(r);
                    var yellow = ReadRooms(r);
                    int percent = r.Number(0, 100);
                    if (red == null && yellow == null && !retiring.Contains(e))
                        throw new InvalidDataException("No eligible radiation targets.");
                    apply.Add(() =>
                    {
                        dungeon.SetValue(e, DungeonManager.Instance);
                        primary.SetValue(e, red ?? yellow);
                        secondary.SetValue(e, yellow);
                        chance.SetValue(e, percent);
                    });
                }
                if (e is AsteroidEvent || e is AirlockSealFailEvent)
                {
                    var items = ReadPending(r, e is AsteroidEvent, stream);
                    apply.Add(() => (e is AsteroidEvent ? rocks : seals).SetValue(e, items));
                }
            }
            float next = r.Real();
            int spawned = r.Number();
            int nextId = r.Number(1, 100000000);
            bool disabled = r.Flag();
            apply.Add(() =>
            {
                if (manager != null)
                {
                    var list = (List<BaseGameEvent>)events.GetValue(manager);
                    int index = 0;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!Native(list[i])) continue;
                        if (index < active.Count) list[i] = active[index++];
                        else list.RemoveAt(i--);
                    }
                    while (index < active.Count) list.Add(active[index++]);
                    var removed = (List<BaseGameEvent>)removal.GetValue(manager);
                    removed.RemoveAll(Native);
                    removed.AddRange(retiring);
                }
                if (EnemyManager.Instance != null)
                {
                    nextEnemy.SetValue(EnemyManager.Instance, nextId);
                    slimeTimer.SetValue(EnemyManager.Instance, next);
                    slimeCount.SetValue(EnemyManager.Instance, spawned);
                }
                if (disabled)
                {
                    if (GlobalSettings.CrippledCommandList == null) GlobalSettings.CrippledCommandList = new List<string>();
                    if (!GlobalSettings.CrippledCommandList.Contains("close")) GlobalSettings.CrippledCommandList.Add("close");
                }
                else GlobalSettings.CrippledCommandList?.RemoveAll(command => command == "close");
            });
        }
    }
}
