using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuskersAPI
{
    public static partial class World
    {
        /// <summary>Known, free tow targets, including disabled drones and loose ship upgrades.
        /// The tow upgrade still checks the selected drone's reach and ability to move.</summary>
        public static ITowItem[] TowTargets
        {
            get
            {
                var result = new List<ITowItem>();
                if (IsLoaded && TowManager.Instance != null && TowManager.Instance.knownTowableItems != null)
                    foreach (var item in TowManager.Instance.knownTowableItems)
                        if (item is UnityEngine.Object native && native != null && item.CanBeTowed &&
                            !item.IsBeingTowed && MissionEntities.Identify(native) != null && !result.Contains(item))
                            result.Add(item);
                return result.ToArray();
            }
        }
    }

    public sealed partial class DroneHandle
    {
        /// <summary>Native movement state, or null until a newly spawned drone initializes.</summary>
        public string MovementState => Native.brain?.CurrentState;
        public ITowItem TowTarget => Native.ItemBeingTowed;
        public bool IsGathering => Native.isGatheringLoot;
        public bool IsPumpingFuel => Native.isPumpingFuel;

        /// <summary>Use the gatherer to approach available fuel and collect visible scrap in the current room.</summary>
        public ActionResult GatherAll() => Use(DroneUpgradeType.Gatherer, "drone.gather-all", item =>
        {
            var drone = item.drone;
            var issue = CanDrive(drone);
            if (issue != null) return issue;
            var room = drone.CurrentRoom;
            if (room == null || drone.isGatheringLoot || PendingCommand(drone) != null)
                return World.Blocked("Choose an idle drone in a room.");
            var pump = room.GetRoomItem(typeof(FuelAccess), false) as FuelAccess;
            bool fuel = pump != null && (pump.hasFuel || !pump.hasBeenAccessedAtLeastOnce);
            if (fuel && (pump.IsDead || pump.IsStunned)) return World.Blocked("The room's fuel pump is offline.");
            if (!fuel && !room.GetRoomItems<LootItem>(typeof(LootItem), false).Exists(l => !l.collected && l.CanGather()))
                return World.Blocked("No accessible fuel or scrap in this room.");
            bool walking = false;
            if (fuel)
                walking = Approach(item, pump.gameObject, () => pump != null && !pump.IsDead && !pump.IsStunned &&
                    drone.CurrentRoom == room && room.GetRoomItem(typeof(FuelAccess), false) == pump, "all");
            else Execute(item, "all");
            return drone.isGatheringLoot || drone.isPumpingFuel || walking
                ? ActionResult.Success : World.Blocked("Gatherer could not start.");
        });

        /// <summary>Approach the room's known terminal and use the drone's interface, or disconnect it.</summary>
        public ActionResult Interface(bool enabled) => Use(DroneUpgradeType.Interface, "drone.interface", item =>
        {
            if (!enabled)
            {
                CancelApproach(item);
                if (!item.IsActivated) return ActionResult.Success;
                item.CancelAbility();
                return !item.IsActivated ? ActionResult.Success : World.Blocked("Interface is still active.");
            }
            if (item.IsActivated) return ActionResult.Success;
            var drone = item.drone;
            var issue = CanDrive(drone);
            if (issue != null) return issue;
            var terminal = NearestTerminal(drone);
            if (terminal == null || !terminal.Powered || terminal.IsStunned || terminal.IsDead)
                return World.Blocked("Find a working, powered terminal in this room.");
            bool walking = Approach(item, terminal.gameObject, () => terminal != null && terminal.Powered &&
                !terminal.IsStunned && !terminal.IsDead && NearestTerminal(drone) == terminal, "on");
            return item.IsActivated || walking ?
                ActionResult.Success : World.Blocked("Interface unavailable.");
        });

        /// <summary>Run the drone's native pry command, including the approach to the selected door.</summary>
        public ActionResult Pry(DoorHandle door, bool allowVacuum = false) => Use(DroneUpgradeType.Pry, "drone.pry", item =>
        {
            var drone = item.drone;
            if (door == null || !door.IsCurrent) return World.Stale();
            var panel = door.Native;
            if (drone.CurrentRoom == null || !panel.corridor.containsRoom(drone.CurrentRoom) ||
                panel.state != DoorState.Closed || !DoorHandle.HasUniqueLabel(panel, true))
                return World.Blocked("Choose a closed door in this room.");
            var issue = CanDrive(drone) ?? door.CheckSafety(allowVacuum) ?? DoorHandle.CanMove(panel, false);
            if (issue != null) return issue;
            string label = panel.LabelSimple;
            bool walking = Approach(item, panel.corridor.gameObject, () =>
                door.IsCurrent && panel.state == DoorState.Closed && panel.LabelSimple == label &&
                panel.corridor.containsRoom(drone.CurrentRoom) && DoorHandle.HasUniqueLabel(panel, true) &&
                (allowVacuum || !door.ExposesVacuum) && DoorHandle.CanMove(panel, false) == null, label);
            return panel.state == DoorState.Open || panel.IsTryingToOpen || walking ?
                ActionResult.Success : World.Blocked("Pry did not start.");
        });

        public ActionResult Navigate(RoomHandle room, Vector2 point) => Follow(new RouteStop(room, point));

        public ActionResult Follow(params RouteStop[] stops) => OrderAction("drone.navigate", drone =>
        {
            var failure = CanDrive(drone);
            return failure ?? Navigation.Begin(this, stops);
        });

        public ActionResult AvoidObstacles(bool enabled, bool walls = true) => Act("drone.avoid", drone =>
        {
            if (drone.brain == null) return World.Blocked("Wait for the drone to finish spawning.");
            var steering = drone.brain.SteeringBehaviors;
            if (enabled) steering.ObstacleAvoidanceOn();
            else steering.ObstacleAvoidanceOff();
            if (walls) steering.WallAvoidanceOn();
            else steering.WallAvoidanceOff();
            return ActionResult.Success;
        });

        /// <summary>Run the installed tow upgrade, including native approach and range checks.</summary>
        public ActionResult Tow(ITowItem target) => OrderAction("drone.tow", drone =>
        {
            var failure = CanDrive(drone);
            if (failure != null) return failure;
            if (target is UnityEngine.Object native && (native == null || MissionEntities.Identify(native) == null))
                return World.Stale();
            if (target == null || ReferenceEquals(drone, target) || target.UnderlyingGameObject == null ||
                !target.CanBeTowed || target.IsBeingTowed || drone.ItemBeingTowed != null)
                return World.Blocked("Choose an available tow target.");
            foreach (var upgrade in drone.Upgrades)
            {
                if (!(upgrade is TowUpgrade tow) || !tow.PoweredUp || tow.IsBroken || tow.IsActivated) continue;
                string name = TowName(target);
                if (string.IsNullOrEmpty(name) || name == "all" || !TowMatches(tow, target, name, false))
                    return World.Blocked("Choose a tow target with an unambiguous name.");
                var body = target.UnderlyingGameObject;
                bool walking = Approach(tow, body, () => body != null && target.CanBeTowed && !target.IsBeingTowed &&
                    drone.ItemBeingTowed == null && TowName(target) == name && TowMatches(tow, target, name, true), name.ToLower());
                if (ReferenceEquals(drone.ItemBeingTowed, target) || walking)
                    return ActionResult.Success;
                if (tow.IsActivated) tow.CancelAbility();
                return World.Blocked("Tow target is out of reach or ambiguous.");
            }
            return World.Blocked("A powered tow upgrade is required.");
        });

        public ActionResult ReleaseTow() => OrderAction("drone.release", drone =>
        {
            if (drone.ItemBeingTowed == null)
            {
                if (drone.GetUpgrade(DroneUpgradeType.Tow) is TowUpgrade pending && CancelApproach(pending))
                    return ActionResult.Success;
                return World.Blocked("Nothing is attached.");
            }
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
