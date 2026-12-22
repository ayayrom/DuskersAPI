using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuskersAPI
{
    public sealed partial class DroneHandle
    {
        public string MovementState => Native.brain.CurrentState;
        public ITowItem TowTarget => Native.ItemBeingTowed;

        public ActionResult Navigate(RoomHandle room, Vector2 point) => Follow(new RouteStop(room, point));

        public ActionResult Follow(params RouteStop[] stops) => Act("drone.navigate", drone =>
        {
            var failure = CanDrive(drone);
            return failure ?? Navigation.Begin(this, stops);
        });

        public ActionResult AvoidObstacles(bool enabled, bool walls = true) => Act("drone.avoid", drone =>
        {
            var steering = drone.brain.SteeringBehaviors;
            if (enabled) steering.ObstacleAvoidanceOn();
            else steering.ObstacleAvoidanceOff();
            if (walls) steering.WallAvoidanceOn();
            else steering.WallAvoidanceOff();
            return ActionResult.Success;
        });

        /// <summary>Run the installed tow upgrade, including native approach and range checks.</summary>
        public ActionResult Tow(ITowItem target) => Act("drone.tow", drone =>
        {
            var failure = CanDrive(drone);
            if (failure != null) return failure;
            if (target == null || ReferenceEquals(drone, target) || target.UnderlyingGameObject == null ||
                !target.CanBeTowed || target.IsBeingTowed || drone.ItemBeingTowed != null)
                return World.Blocked("Choose an available tow target.");
            foreach (var upgrade in drone.Upgrades)
            {
                if (!(upgrade is TowUpgrade tow) || !tow.PoweredUp || tow.IsActivated) continue;
                var command = new ExecutedCommand(new CommandDefinition(tow.CommandValue, ""),
                    new List<string> { target.TowId }, new List<int> { Number }, "tow " + target.TowId);
                tow.ExecuteCommand(command, false);
                if (ReferenceEquals(drone.ItemBeingTowed, target) || drone.brain.Target == target.UnderlyingGameObject)
                    return ActionResult.Success;
                if (tow.IsActivated) tow.CancelAbility();
                return World.Blocked("Tow target is out of reach or ambiguous.");
            }
            return World.Blocked("A powered tow upgrade is required.");
        });

        public ActionResult ReleaseTow() => Act("drone.release", drone =>
        {
            if (drone.ItemBeingTowed == null) return World.Blocked("Nothing is attached.");
            foreach (var upgrade in drone.Upgrades)
                if (upgrade is TowUpgrade tow && tow.IsActivated)
                {
                    tow.CancelAbility();
                    return ActionResult.Success;
                }
            return World.Blocked("No active tow upgrade.");
        });
    }
}
