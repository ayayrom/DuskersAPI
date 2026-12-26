namespace DuskersAPI
{
    public sealed class RoomInfo
    {
        internal int InstanceId { get; }
        public string MissionId { get; }
        public string Label { get; }
        public bool IsBoardingVessel { get; }
        public bool IsDiscovered { get; }
        public bool IsExplored { get; }
        public bool IsPowered { get; }
        public bool IsFlagged { get; }
        public bool ScannerBroken { get; }
        public bool MotionBroken { get; }

        internal bool Matches(Room room, string missionId) =>
            MissionId == missionId && InstanceId == room.GetInstanceID() &&
            IsBoardingVessel == room.boardingVessel && IsDiscovered == room.hasBeenDiscovered &&
            IsExplored == room.isExplored && IsPowered == room.isPowered && IsFlagged == room.isFlagged &&
            ScannerBroken == room.scannerBroken && MotionBroken == room.motionBroken && SameLabel(Label, room.LabelSimple);

        internal static bool SameLabel(string saved, string current)
        {
            if (saved == current) return true;
            if (saved == null || current == null || saved.Length != current.Length) return false;
            // Compare custom labels without allocating a normalized string on every sample.
            for (int i = 0; i < saved.Length; i++)
                if (saved[i] != (current[i] == '\0' ? '0' : current[i])) return false;
            return true;
        }

        internal RoomInfo(Room room)
        {
            InstanceId = room.GetInstanceID();
            MissionId = Mission.Id;
            Label = ReadLabel(room);
            IsBoardingVessel = room.boardingVessel;
            IsDiscovered = room.hasBeenDiscovered;
            IsExplored = room.isExplored;
            IsPowered = room.isPowered;
            IsFlagged = room.isFlagged;
            ScannerBroken = room.scannerBroken;
            MotionBroken = room.motionBroken;
        }

        internal static string ReadLabel(Room room)
        {
            // DungeonManager replaces '0' with NUL in some custom room labels.
            var label = room.LabelSimple;
            return label != null && label.IndexOf('\0') >= 0 ? label.Replace('\0', '0') : label;
        }
    }
}
