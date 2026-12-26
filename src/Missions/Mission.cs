using System;
using System.Collections.ObjectModel;

namespace DuskersAPI
{
    /// <summary>Read mission state and subscribe to changes on Unity's main thread.</summary>
    public static class Mission
    {
        private static MissionMonitor active;
        private static ReadOnlyCollection<DroneInfo> previousDrones;
        private static Action<DroneRoomChange> roomChanged;
        private static Delegate[] roomListeners;
        private static Action<MissionSnapshot> unloaded;

        /// <summary>Read on the main thread. Null outside a loaded mission.</summary>
        public static MissionSnapshot Current => active?.Read(previousDrones);
        // A command can follow a drone switch or renumbering in the same frame.
        internal static MissionSnapshot ForCommand() => active?.Read(previousDrones, true);
        /// <summary>Unique to this mission attempt. Null between missions.</summary>
        // A new scene can be observable in Update before this monitor's LateUpdate.
        public static string Id => IsCurrent ? attemptId : null;
        private static string attemptId;
        internal static bool IsCurrent => active != null && active.IsCurrent;
        internal static void MarkClosing() => active?.MarkClosing();
        public static event Action<MissionSnapshot> Loaded;
        public static event Action<MissionSnapshot> Started;

        public static event Action<MissionSnapshot> Unloaded
        {
            add
            {
                // A late subscriber may join just before the dungeon disappears.
                if (unloaded == null && value != null) active?.Read(previousDrones);
                unloaded += value;
            }
            remove { unloaded -= value; }
        }

        public static event Action<DroneRoomChange> DroneRoomChanged
        {
            // Reuse a stable snapshot for each transition. A handler can
            // subscribe or unsubscribe without changing the current dispatch.
            add
            {
                roomChanged += value;
                roomListeners = roomChanged?.GetInvocationList();
            }
            remove
            {
                roomChanged -= value;
                roomListeners = roomChanged?.GetInvocationList();
                if (roomChanged == null) previousDrones = null;
            }
        }

        internal static Action<Exception> ReportError;

        internal static void Sample(MissionMonitor monitor, bool loading, bool starting)
        {
            if (loading)
            {
                attemptId = Guid.NewGuid().ToString("N");
                active = monitor;
                GameHooks.Load();
            }

            if (loading && Loaded != null) Raise(Loaded, Current);
            if (starting && Started != null) Raise(Started, Current);
            if (loading && Api.MissionLoaded.Count != 0) Api.MissionLoaded.Raise(Current);
            if (starting && Api.MissionStarted.Count != 0) Api.MissionStarted.Raise(Current);

            // Unload can happen after Unity has destroyed both managers.
            if (unloaded != null || Api.MissionUnloaded.Count != 0) monitor.Read(previousDrones);
            if (roomChanged == null) return;

            var before = previousDrones;
            var after = previousDrones = monitor.ReadDrones(before);
            if (before == null || ReferenceEquals(before, after)) return;

            // Match object identities, since fleet numbers can be reassigned.
            // Indexing avoids boxing enumerators on the game's Mono runtime.
            for (int i = 0; i < after.Count; i++)
            {
                for (int j = 0; j < before.Count; j++)
                {
                    if (after[i].InstanceId != before[j].InstanceId) continue;
                    if (after[i].RoomInstanceId != before[j].RoomInstanceId)
                        Notify(roomListeners, new DroneRoomChange(before[j], after[i]));
                    break;
                }
            }
        }

        internal static void Unload(MissionSnapshot last)
        {
            active = null;
            attemptId = null;
            ModStorage.EndMission();
            GameHooks.Unload();
            previousDrones = null;
            if (last == null) return;
            Raise(unloaded, last);
            Api.MissionUnloaded.Raise(last);
        }

        internal static void Raise<T>(Action<T> handlers, T value) =>
            Notify(handlers?.GetInvocationList(), value);

        private static void Notify<T>(Delegate[] handlers, T value)
        {
            if (handlers == null) return;
            foreach (Action<T> handler in handlers)
            {
                // A failing mod must not prevent other mods from observing the event.
                try { handler(value); }
                catch (Exception error) { ReportError?.Invoke(error); }
            }
        }
    }
}
