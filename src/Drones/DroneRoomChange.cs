// Last edited: 2026-12-22T09:13:39Z by Aaron Ba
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
