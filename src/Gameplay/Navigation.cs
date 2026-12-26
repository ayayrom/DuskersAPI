using System;
using System.Collections.Generic;
using Duskers.DroneStates;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed class RouteCost
    {
        public Waypoint From { get; }
        public Waypoint To { get; }
        public float Weight { get; set; }

        internal RouteCost(WaypointEdge edge, float weight)
        {
            From = edge.Start;
            To = edge.Destination;
            Weight = weight;
        }
    }

    public sealed class DroneCollision
    {
        public DroneHandle Drone { get; }
        public Vector3 Adjustment { get; }

        internal DroneCollision(Drone drone, Vector3 adjustment)
        {
            Drone = World.Wrap(drone);
            Adjustment = adjustment;
        }
    }

    public sealed class RouteStop
    {
        public RoomHandle Room { get; }
        public Vector2? Point { get; }
        public float DoorTimeout { get; }

        /// <summary>Use a world-space point in the room. A zero timeout permits indefinite door waits.</summary>
        public RouteStop(RoomHandle room, Vector2? point = null, float doorTimeout = 0)
        {
            Room = room;
            Point = point;
            DoorTimeout = doorTimeout;
        }

        internal ActionResult Validate()
        {
            if (Room == null || !Room.IsCurrent) return World.Stale();
            if (!World.Finite(DoorTimeout) || DoorTimeout < 0)
                return ActionResult.Reject("Use a nonnegative door wait.");
            if (Point.HasValue)
            {
                var position = Point.Value;
                var bounds = Room.Native.GetComponent<Collider>().bounds;
                if (!World.Finite(position.x) || !World.Finite(position.y) ||
                    !bounds.Contains(new Vector3(position.x, position.y, bounds.center.z)))
                    return ActionResult.Reject("Point must be inside the destination room.");
            }
            if (NavigationHelper.GetMainRoomWaypoint(Room.Native) == null)
                return World.Blocked("Room has no navigation waypoint.");
            return null;
        }
    }

    public static partial class Navigation
    {
        public static GameEvent<RouteCost> EdgeCost { get; } = new GameEvent<RouteCost>("route.cost");
        public static GameEvent<DroneCollision> Collision { get; } = new GameEvent<DroneCollision>("route.collision");
        public static GameEvent<DroneHandle> DoorWait { get; } = new GameEvent<DroneHandle>("route.door");
        public static GameEvent<DroneHandle> Blocked { get; } = new GameEvent<DroneHandle>("route.blocked");

        public static Waypoint[] Waypoints => World.IsLoaded ? NavigationHelper.GetWaypoints().ToArray() : new Waypoint[0];

        /// <summary>Resolve a route point by its map coordinates, including auxiliary door points
        /// created after the game builds its waypoint list. Returns null when no point matches.</summary>
        public static Waypoint FindWaypoint(Vector2 position, WaypointTypeEnum? kind = null)
        {
            if (!World.IsLoaded || !World.Finite(position.x) || !World.Finite(position.y)) return null;
            bool Matches(Waypoint p) => p != null && (!kind.HasValue || p.WaypointType == kind.Value) &&
                ((Vector2)p.transform.position - position).sqrMagnitude < 0.0001f;
            foreach (var node in NavigationHelper.GetWaypoints())
            {
                if (node == null) continue;
                if (Matches(node)) return node;
                if (Matches(node.AuxWaypoint)) return node.AuxWaypoint;
            }
            return null;
        }

        public static Waypoint[] Path(RoomHandle from, RoomHandle to, bool allowClosedDoors = false)
        {
            if (from == null || to == null || !from.IsCurrent || !to.IsCurrent) return new Waypoint[0];
            return Path(NavigationHelper.GetMainRoomWaypoint(from.Native),
                NavigationHelper.GetMainRoomWaypoint(to.Native), allowClosedDoors);
        }

        public static Waypoint[] Path(Waypoint start, Waypoint end, bool allowClosedDoors = false)
        {
            if (!World.IsLoaded || start == null || end == null) return new Waypoint[0];
            return NavigationHelper.FindPath(start, end, !allowClosedDoors)?.ToArray() ?? new Waypoint[0];
        }

        private sealed class Trip
        {
            internal DroneHandle Drone;
            internal RouteStop[] Stops;
            internal StateNavigatingPath State;
            internal int Index;
            internal bool Reached;
            internal float WaitingSince = -1;
            internal Waypoint Marker;

            internal void Start()
            {
                Reached = false;
                WaitingSince = -1;
                var drone = Drone.Native;
                State = drone.brain.StateNavigatingPath;
                var stop = Stops[Index];
                Marker = CreateMarker(stop);
                drone.ClearBraking();
                issuing = drone;
                try { drone.NavigateTo(stop.Room.Native); }
                finally { issuing = null; }
            }

            internal void Release()
            {
                if (Marker != null) UnityEngine.Object.Destroy(Marker.gameObject);
                Marker = null;
            }
        }

        private static readonly List<Trip> routes = new List<Trip>();
        private static Drone issuing;

        internal static ActionResult Begin(DroneHandle drone, RouteStop[] stops)
        {
            if (!Api.Supports("navigation")) return World.Blocked("Navigation hooks are unavailable.");
            if (stops == null || stops.Length == 0 || stops.Length > RouteQueue.MaxStops)
                return ActionResult.Reject("Supply between 1 and " + RouteQueue.MaxStops + " stops.");
            foreach (var stop in stops)
            {
                if (stop == null) return ActionResult.Reject("A route cannot contain an empty stop.");
                var failure = stop.Validate();
                if (failure != null) return failure;
            }
            Cancel(drone.Native);
            var trip = new Trip { Drone = drone, Stops = (RouteStop[])stops.Clone() };
            routes.Add(trip);
            try { trip.Start(); }
            catch
            {
                Remove(trip);
                throw;
            }
            return ActionResult.Success;
        }

        private static void Remove(Trip trip)
        {
            routes.Remove(trip);
            trip.Release();
        }

        internal static void Cancel(Drone drone)
        {
            if (ReferenceEquals(issuing, drone)) return;
            for (int i = routes.Count - 1; i >= 0; i--)
                if (routes[i].Drone.InstanceId == drone.GetInstanceID()) Remove(routes[i]);
        }

        internal static void Arrived(Drone drone)
        {
            foreach (var trip in routes)
                if (trip.Drone.InstanceId == drone.GetInstanceID()) trip.Reached = true;
        }

        internal static void AppendPoint(StateNavigatingPath state, List<Waypoint> path)
        {
            if (path == null || path.Count == 0) return;
            foreach (var trip in routes)
            {
                if (trip.State != state || trip.Marker == null) continue;
                // Preserve the native path through doors. Replace only the final room center.
                int last = path.Count - 1;
                if (path[last].Room == trip.Marker.Room && path[last].Door == null) path[last] = trip.Marker;
                else path.Add(trip.Marker);
                return;
            }
        }

        internal static void Update()
        {
            for (int i = routes.Count - 1; i >= 0; i--)
            {
                if (i >= routes.Count) continue;
                var trip = routes[i];
                try { Update(trip); }
                catch (Exception error)
                {
                    Remove(trip);
                    Api.Report(Plugin.PluginId, "route", error);
                }
            }
            UpdateOrders();
        }

        private static void Update(Trip trip)
        {
            if (!trip.Drone.IsCurrent || DungeonManager.Instance.IsExiting)
            {
                Remove(trip);
                return;
            }
            Drone drone = trip.Drone.Native;
            if (trip.Reached)
            {
                trip.Release();
                if (++trip.Index == trip.Stops.Length) { Remove(trip); return; }
                if (trip.Stops[trip.Index].Validate() == null && !drone.IsDead)
                {
                    trip.Start();
                    return;
                }
            }
            else if (drone.IsUnderPlayerControl || drone.IsDead)
            {
                Remove(trip);
                return;
            }
            else if (drone.brain.CurrentState == drone.brain.StateWaitingForDoorToOpen.StateId)
            {
                if (trip.WaitingSince < 0)
                {
                    trip.WaitingSince = GlobalSettings.MissionTime;
                    DoorWait.Raise(trip.Drone);
                    return;
                }
                float timeout = trip.Stops[trip.Index].DoorTimeout;
                if (timeout == 0 || GlobalSettings.MissionTime - trip.WaitingSince < timeout) return;
            }
            else if (drone.brain.CurrentState == trip.State.StateId)
            {
                trip.WaitingSince = -1;
                return;
            }
            Remove(trip);
            drone.StopPriorNavigation();
            Blocked.Raise(trip.Drone);
        }

        internal static void Clear()
        {
            sequences.Clear();
            foreach (var trip in routes) trip.Release();
            routes.Clear();
        }
    }

    [HarmonyPatch(typeof(Drone), nameof(Drone.NavigateTo))]
    internal static class RouteReplacementPatch
    {
        // A terminal or another mod can take over while an API queue is active.
        private static void Prefix(Drone __instance)
        {
            Navigation.Cancel(__instance);
            Gathering.Interrupt(__instance);
        }
    }

    [HarmonyPatch(typeof(StateNavigatingPath), "CalculateNavigationPath")]
    internal static class DestinationPatch
    {
        private static void Postfix(StateNavigatingPath __instance, List<Waypoint> ____currentPath) =>
            Navigation.AppendPoint(__instance, ____currentPath);
    }

    [HarmonyPatch(typeof(WaypointEdge), "get_Weight")]
    internal static class EdgeCostPatch
    {
        [ThreadStatic] private static bool reporting;
        private static void Postfix(WaypointEdge __instance, ref float __result)
        {
            if (reporting || Navigation.EdgeCost.Count == 0 || !World.IsLoaded) return;
            reporting = true;
            try
            {
                var cost = new RouteCost(__instance, __result);
                Navigation.EdgeCost.Raise(cost);
                if (World.Positive(cost.Weight)) __result = cost.Weight;
            }
            finally { reporting = false; }
        }
    }

    [HarmonyPatch(typeof(Drone), "ProcessCollisionBasedOnAngle")]
    internal static class CollisionPatch
    {
        private static void Postfix(Drone __instance, Vector3 __0)
        {
            if (Navigation.Collision.Count != 0 && World.IsLoaded)
                Navigation.Collision.Raise(new DroneCollision(__instance, __0));
        }
    }
}
