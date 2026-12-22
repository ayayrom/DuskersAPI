namespace DuskersAPI
{
    public sealed class DroneRoomChange
    {
        public DroneInfo Before { get; }
        public DroneInfo After { get; }

        internal DroneRoomChange(DroneInfo before, DroneInfo after)
        {
            Before = before;
            After = after;
        }
    }
}
