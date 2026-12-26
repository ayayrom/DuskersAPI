using System;
using System.Collections.Generic;
using System.IO;
using Duskers.DroneStates;
using UnityEngine;

namespace DuskersAPI
{
    /// <summary>The remaining DuskersAPI route, starting with the active leg. WaitingSince uses mission seconds
    /// or -1 when no door wait is in progress. Reached means the next tick should advance the queue.</summary>
    public sealed class RouteQueue
    {
        internal const int MaxStops = 1024;
        private readonly RouteStop[] stops;
        public RouteStop[] Stops => (RouteStop[])stops.Clone();
        public bool Reached { get; }
        public float WaitingSince { get; }

        public RouteQueue(RouteStop[] stops, bool reached, float waitingSince)
        {
            if (stops == null || stops.Length == 0 || stops.Length > MaxStops || !World.Finite(waitingSince) ||
                waitingSince > MissionControl.MaxSeconds || waitingSince < 0 && waitingSince != -1)
                throw new ArgumentException("Invalid route queue.");
            this.stops = (RouteStop[])stops.Clone();
            Reached = reached;
            WaitingSince = waitingSince;
        }
    }

    public static partial class Navigation
    {
        private static Waypoint CreateMarker(RouteStop stop)
        {
            if (!stop.Point.HasValue) return null;
            var marker = new GameObject("DuskersAPI destination") { hideFlags = HideFlags.HideAndDontSave };
            marker.transform.position = stop.Point.Value;
            var waypoint = marker.AddComponent<Waypoint>();
            waypoint.Room = stop.Room.Native;
            waypoint.WaypointType = WaypointTypeEnum.Temp;
            return waypoint;
        }

        public static RouteQueue QueueFor(DroneHandle drone)
        {
            if (drone == null || !drone.IsCurrent) return null;
            foreach (var trip in routes)
            {
                if (trip.Drone.InstanceId != drone.InstanceId || trip.Index >= trip.Stops.Length) continue;
                var remaining = new RouteStop[trip.Stops.Length - trip.Index];
                Array.Copy(trip.Stops, trip.Index, remaining, 0, remaining.Length);
                return new RouteQueue(remaining, trip.Reached, trip.WaitingSince);
            }
            return null;
        }

        private static void ValidateQueue(RouteQueue queue)
        {
            if (queue == null) return;
            foreach (var stop in queue.Stops)
                if (stop == null || stop.Validate() != null) throw new InvalidDataException("Invalid route stop.");
        }

        /// <summary>Reattach a validated queue without issuing another order. Pass null to clear it.
        /// Returns the temporary point waypoint for the first leg, if one was required.</summary>
        public static Waypoint RestoreQueue(DroneHandle drone, RouteQueue queue)
        {
            if (drone == null || !drone.IsCurrent || drone.Native.brain == null) throw new InvalidOperationException("Missing drone.");
            ValidateQueue(queue);
            StopOrders(drone.Native, true);
            Cancel(drone.Native);
            if (queue == null) return null;
            var trip = new Trip {
                Drone = drone, Stops = queue.Stops, State = drone.Native.brain.StateNavigatingPath,
                Reached = queue.Reached, WaitingSince = queue.WaitingSince
            };
            if (!trip.Reached) trip.Marker = CreateMarker(trip.Stops[0]);
            routes.Add(trip);
            return trip.Marker;
        }

        private static readonly System.Reflection.FieldInfo removing = StateFields.Field(typeof(DroneManager), "dronesToRemoveList");
        private static readonly System.Reflection.FieldInfo manual = StateFields.Field(typeof(Drone), "_underPlayerControl");
        private static readonly System.Reflection.FieldInfo busy = StateFields.Field(typeof(Drone), "currentlyProcessingACommand");

        private static DroneHandle[] RouteFleet()
        {
            // Collector and destruction remove drones from the roster at the end of the frame.
            var pending = (List<Drone>)removing.GetValue(DroneManager.Instance);
            return Array.FindAll(World.Drones, d => d.Native.brain != null && !pending.Contains(d.Native));
        }

        internal static void WriteRoutes(BinaryWriter w)
        {
            var fleet = RouteFleet();
            w.Size(fleet.Length, 128);
            foreach (var drone in fleet)
            {
                var brain = drone.Native.brain;
                w.Reference(drone.Native, false);
                var queue = QueueFor(drone);
                var stops = queue?.Stops;
                w.Size(stops?.Length ?? 0, RouteQueue.MaxStops);
                if (queue != null)
                {
                    w.Write(queue.Reached);
                    w.Write(queue.WaitingSince);
                    foreach (var stop in stops)
                    {
                        w.Reference(stop.Room.Native, false);
                        w.Write(stop.DoorTimeout);
                        w.Write(stop.Point.HasValue);
                        if (stop.Point.HasValue) { w.Write(stop.Point.Value.x); w.Write(stop.Point.Value.y); }
                    }
                }
                var state = MachineState.Current(MachineState.Machine(brain));
                // A pending command is local code. Only the two navigation states carry resumable legs.
                int mode = state is StateNavigatingPath ? 1 : state is StateWaitingForDoorToOpen ? 2 :
                    state == brain.StateIdle ? 0 : 3;
                w.Write(mode);
                if (mode == 0) w.Write(drone.Native.IsUnderPlayerControl);
                if (mode == 0 || mode == 3) continue;
                routeControls.Write(w, brain);
                w.Reference((StateFields.Field(state.GetType(), "_targetWaypoint").GetValue(state) as Waypoint)?.Room);
                if (mode == 2) waitingFields.Write(w, state);
                else
                {
                    pathFields.Write(w, state);
                    MachineState.WritePath(w, state);
                }
            }
        }

        private static readonly StateFields routeControls = new StateFields(typeof(DroneBrain), "WarnedAboutDoors",
            "IsRotating", "_startAngleRads", "_desiredAngleRads", "_rotateStep", "_rotateSpeed");
        private static readonly StateFields waitingFields = new StateFields(typeof(StateWaitingForDoorToOpen), "_roomPathReCheckTimer");
        private static readonly StateFields pathFields = new StateFields(typeof(StateNavigatingPath),
            "_initializedObjectiveTimer", "_objectiveTimer", "_closestDistanceToTarget");

        internal static void ReadRoutes(BinaryReader r, List<Action> apply)
        {
            int count = r.Number(0, 128);
            var expected = new HashSet<Drone>();
            foreach (var item in RouteFleet()) expected.Add(item.Native);
            if (count != expected.Count) throw new InvalidDataException("Reconcile the route roster before restoration.");
            for (int i = 0; i < count; i++)
            {
                var drone = r.Reference<Drone>(false);
                if (!expected.Remove(drone))
                    throw new InvalidDataException("Missing or duplicate drone on route.");
                var handle = World.Wrap(drone);
                var brain = drone.brain;
                var stops = new RouteStop[r.Number(0, RouteQueue.MaxStops)];
                RouteQueue queue = null;
                if (stops.Length != 0)
                {
                    bool reached = r.Flag();
                    float since = r.Real(-1, MissionControl.MaxSeconds);
                    for (int j = 0; j < stops.Length; j++)
                    {
                        var room = World.Wrap(r.Reference<Room>(false));
                        float timeout = r.Real(0, float.MaxValue);
                        Vector2? point = r.Flag() ? new Vector2(r.Real(), r.Real()) : (Vector2?)null;
                        stops[j] = new RouteStop(room, point, timeout);
                    }
                    queue = new RouteQueue(stops, reached, since);
                    ValidateQueue(queue);
                }
                int mode = r.Number(0, 3);
                var machine = MachineState.Machine(brain);
                // Local orders queued after capture must never run on arrival at a restored stop.
                // Exit the old state before replacing its steering target or destroying its marker.
                apply.Add(() =>
                {
                    float speed = drone.CurrentRawSpeed;
                    drone.StopPriorNavigation();
                    drone.CurrentRawSpeed = speed;
                    brain.SteeringBehaviors.AllOff();
                    brain.SteeringBehaviors.ClearTarget();
                    brain.ClearRotating();
                });
                if (mode == 0 || mode == 3)
                {
                    bool underControl = mode == 3 || r.Flag();
                    apply.Add(() =>
                    {
                        RestoreQueue(handle, queue);
                        manual.SetValue(drone, underControl);
                    });
                    continue;
                }
                apply.Add(routeControls.Read(r, brain));
                var destination = r.Reference<Room>();
                var target = destination == null ? null : NavigationHelper.GetMainRoomWaypoint(destination);
                if (target == null) throw new InvalidDataException("Missing navigation target.");
                var state = mode == 1 ? (IState)brain.StateNavigatingPath : brain.StateWaitingForDoorToOpen;
                apply.Add((mode == 1 ? pathFields : waitingFields).Read(r, state));
                var restore = mode == 1 ? MachineState.ReadPath(r, state, queue) : null;
                apply.Add(() =>
                {
                    var marker = RestoreQueue(handle, queue);
                    StateFields.Field(state.GetType(), "_targetWaypoint").SetValue(state, target);
                    manual.SetValue(drone, false);
                    busy.SetValue(drone, true);
                    restore?.Invoke(marker);
                    MachineState.Select(machine, state);
                });
            }
        }
    }

    internal static class MachineState
    {
        private static readonly System.Reflection.FieldInfo current = StateFields.Field(typeof(StateMachine), "_currentState");
        internal static StateMachine Machine(object brain) =>
            (StateMachine)StateFields.Field(brain.GetType(), "_stateMachine").GetValue(brain);
        internal static IState Current(StateMachine machine) => machine == null ? null : current.GetValue(machine) as IState;

        // EnterState can fire a weapon, choose a new victim or issue a command. Reattach
        // only the state machine's transition handler when restoring an already-running state.
        internal static void Select(StateMachine machine, IState state)
        {
            var old = Current(machine);
            if (old == state) return;
            if (old != null) old.ChangeState -= machine.ChangeState;
            current.SetValue(machine, state);
            if (state != null) state.ChangeState += machine.ChangeState;
        }

        internal static void WritePath(BinaryWriter w, IState state)
        {
            var path = (List<Waypoint>)StateFields.Field(state.GetType(), "_currentPath").GetValue(state);
            w.Write(path != null);
            if (path == null) return;
            w.Size(path.Count, 2048);
            foreach (var point in path)
            {
                w.Vector(point.transform.position);
                w.Write((int)point.WaypointType);
            }
        }

        internal static Action<Waypoint> ReadPath(BinaryReader r, IState state, RouteQueue queue)
        {
            var field = StateFields.Field(state.GetType(), "_currentPath");
            if (!r.Flag()) return _ => field.SetValue(state, null);
            int count = r.Number(0, 2048);
            var path = new List<Waypoint>(count);
            bool temporary = false;
            for (int i = 0; i < count; i++)
            {
                var position = r.Vector();
                var kind = r.Choice<WaypointTypeEnum>();
                if (kind == WaypointTypeEnum.Temp && i == count - 1 && queue != null &&
                    !queue.Reached && queue.Stops[0].Point is Vector2 point &&
                    (point - (Vector2)position).sqrMagnitude < 0.0001f)
                {
                    temporary = true;
                    continue;
                }
                var node = Navigation.FindWaypoint(position, kind);
                if (node == null) throw new InvalidDataException("Unknown " + kind + " waypoint " + (i + 1) + "/" +
                    count + " at " + position + " in " + state.GetType().Name + ".");
                path.Add(node);
            }
            return marker =>
            {
                if (temporary) path.Add(marker);
                field.SetValue(state, path);
            };
        }
    }
}
