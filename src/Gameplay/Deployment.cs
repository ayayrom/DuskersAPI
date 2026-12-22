using UnityEngine;

namespace DuskersAPI
{
    /// <summary>Initial placement for a single mission. Valid only inside Boarding.Deploying.</summary>
    public sealed class Deployment
    {
        public DungeonInfo Ship { get; }
        private bool closed;

        private Deployment(DungeonInfo ship) { Ship = ship; }

        public ActionResult Place(DroneHandle drone, RoomHandle room, float? heading = null) =>
            GameActions.Run("boarding.place", drone, () =>
            {
                if (closed || drone == null || !drone.IsCurrent || room == null || !room.IsCurrent) return World.Stale();
                if (drone.IsSalvage || heading.HasValue && !World.Finite(heading.Value))
                    return ActionResult.Reject("Use a fleet drone and a heading in degrees.");
                var unit = drone.Native;
                if (!room.Native.PickSafeLocationForDrone(unit, out var position)) return World.Blocked("No safe position.");
                unit.MoveToPosition(position);
                unit.CurrentCorridor = null;
                unit.CurrentRoom = room.Native;
                if (heading.HasValue) unit.SetRotation(Quaternion.AngleAxis(heading.Value, Vector3.forward));
                return ActionResult.Success;
            });

        internal static void Load()
        {
            if (Boarding.Deploying.Count == 0 || GlobalSettings.IsTutorial) return;
            var target = Cargo.Player?.CurrentDockedDungeon;
            if (target == null) return;
            var deployment = new Deployment(target);
            try { Boarding.Deploying.Raise(deployment); }
            finally { deployment.closed = true; }
        }
    }
}
