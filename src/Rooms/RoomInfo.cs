// Last edited: 2026-12-22T09:13:39Z by Aaron Ba
namespace DuskersAPI
{
    public sealed class RoomInfo
    {
        public string Label { get; }
        public bool IsBoardingVessel { get; }
        public bool IsDiscovered { get; }
        public bool IsExplored { get; }
        public bool IsPowered { get; }

        internal RoomInfo(Room room)
        {
            Label = ReadLabel(room);
            IsBoardingVessel = room.boardingVessel;
            IsDiscovered = room.hasBeenDiscovered;
            IsExplored = room.isExplored;
            IsPowered = room.isPowered;
        }

        internal static string ReadLabel(Room room)
        {
            // DungeonManager replaces '0' with NUL in some custom room labels.
            var label = room.LabelSimple;
            return label != null && label.IndexOf('\0') >= 0 ? label.Replace('\0', '0') : label;
        }
    }
}
