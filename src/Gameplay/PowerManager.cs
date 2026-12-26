using System.Collections.Generic;

namespace DuskersAPI
{
    public static partial class ShipSystems
    {
        private static ActionResult CheckInlet(RoomHandle source, out DungeonPowerInlet inlet)
        {
            inlet = null;
            var issue = World.CheckRoomLabel(source);
            if (issue != null) return issue;
            var room = source.Native;
            inlet = room.PowerInlet;
            if (inlet == null || !inlet.powered || inlet.IsDead || inlet.IsStunned ||
                room.GetRoomItem(typeof(DungeonPowerInlet), false) != inlet)
                return World.Blocked("Choose a known, powered inlet.");
            return null;
        }

        private static ActionResult CheckConnection(DungeonPowerInlet inlet, RoomHandle target)
        {
            var issue = World.CheckRoomLabel(target);
            if (issue != null) return issue;
            if (target.IsBoardingVessel || target.Native == inlet.roomLocation)
                return ActionResult.Reject("Select another room on the derelict.");
            return null;
        }

        /// <summary>Use the installed Power Manager to replace the grid. Omit the inlet's own room.
        /// The entire selection must fit and connect to the inlet through other selected rooms.</summary>
        public static ActionResult ReroutePower(RoomHandle source, params RoomHandle[] targets) =>
            Use(ShipUpgradeType.PowerManager, "ship.reroute", source, unit =>
            {
                var issue = CheckInlet(source, out var inlet);
                if (issue != null) return issue;
                if (targets == null || targets.Length == 0 || targets.Length >= inlet.RoomCount)
                    return ActionResult.Reject("Choose at least one room within the remaining inlet capacity.");
                var arguments = new List<string> { source.Native.Label };
                var pending = new HashSet<Room>();
                foreach (var target in targets)
                {
                    issue = CheckConnection(inlet, target);
                    if (issue != null) return issue;
                    var room = target.Native;
                    if (!pending.Add(room)) return ActionResult.Reject("Select each room once.");
                    if (arguments.Count == 1 && (room.Label[0] == '+' || room.Label[0] == '-' ||
                        "status".StartsWith(room.Label, System.StringComparison.OrdinalIgnoreCase)))
                        return World.Blocked("The Power Manager reserves this first target label.");
                    arguments.Add(room.Label);
                }

                // The native command clears the old grid before checking connectivity.
                var connected = new List<Room> { inlet.roomLocation };
                for (int i = 0; i < connected.Count && pending.Count != 0; i++)
                    foreach (var next in connected[i].getAdjacentRooms())
                        if (next != null && pending.Remove(next)) connected.Add(next);
                if (pending.Count != 0) return World.Blocked("The selected rooms do not form a connected grid.");
                Execute(unit, arguments, new List<int>());
                foreach (var room in connected)
                    if (!inlet.rooms.Contains(room) || !room.currentPowerSourceList.Contains(inlet))
                        return World.Blocked("Power reroute incomplete.");
                return ActionResult.Success;
            });

        /// <summary>Add or remove one Power Manager connection. Disconnecting a room may also cut off rooms beyond it.</summary>
        public static ActionResult SetPowerConnection(RoomHandle source, RoomHandle target, bool connected) =>
            Use(ShipUpgradeType.PowerManager, "ship.connection", source, unit =>
            {
                var issue = CheckInlet(source, out var inlet) ?? CheckConnection(inlet, target);
                if (issue != null) return issue;
                var room = target.Native;
                if (inlet.rooms.Contains(room) == connected) return ActionResult.Success;
                if (connected && (room.isPowered || inlet.rooms.Count >= inlet.RoomCount))
                    return World.Blocked("Choose an unpowered room and an inlet with spare capacity.");
                Execute(unit, new List<string> { source.Native.Label, (connected ? "+" : "-") + room.Label }, new List<int>());
                return inlet.rooms.Contains(room) == connected && room.currentPowerSourceList.Contains(inlet) == connected
                    ? ActionResult.Success : World.Blocked("Power connection unchanged.");
            });
    }
}
