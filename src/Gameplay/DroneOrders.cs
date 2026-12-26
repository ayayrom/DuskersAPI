using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    public enum DroneOrderKind { Navigate, GatherAll, Generator, Interface, Pry, Tow, ReleaseTow, ScanSalvage }

    /// <summary>A local, deferred action. The drone checks targets and installed upgrades when the order runs.</summary>
    public sealed class DroneOrder
    {
        public DroneOrderKind Kind { get; }
        internal readonly Func<DroneHandle, ActionResult> Start;
        internal readonly Func<DroneHandle, bool> Complete;
        internal readonly DoorHandle Door;

        private DroneOrder(DroneOrderKind kind, Func<DroneHandle, ActionResult> start,
            Func<DroneHandle, bool> complete = null, DoorHandle door = null)
        { Kind = kind; Start = start; Complete = complete; Door = door; }

        public static DroneOrder Navigate(RoomHandle room, float doorTimeout = 0) =>
            new DroneOrder(DroneOrderKind.Navigate, drone => drone.Follow(new RouteStop(room, doorTimeout: doorTimeout)));

        public static DroneOrder GatherAll() => new DroneOrder(DroneOrderKind.GatherAll, drone => drone.GatherAll());
        public static DroneOrder ScanSalvage() => new DroneOrder(DroneOrderKind.ScanSalvage, drone => drone.ScanSalvage());

        public static DroneOrder Generator(bool enabled) => new DroneOrder(DroneOrderKind.Generator,
            drone => drone.Generator(enabled), drone => drone.Upgrade(DroneUpgradeType.Generator)?.IsActivated == enabled);

        public static DroneOrder Interface(bool enabled) => new DroneOrder(DroneOrderKind.Interface,
            drone => drone.Interface(enabled), drone => drone.Upgrade(DroneUpgradeType.Interface)?.IsActivated == enabled);

        public static DroneOrder Pry(DoorHandle door, bool allowVacuum = false) => new DroneOrder(DroneOrderKind.Pry,
            drone => drone.Pry(door, allowVacuum), drone => door.IsCurrent && door.State == DoorState.Open, door);

        public static DroneOrder Tow(ITowItem target) => new DroneOrder(DroneOrderKind.Tow,
            drone => drone.Tow(target), drone => ReferenceEquals(drone.TowTarget, target));

        public static DroneOrder ReleaseTow() => new DroneOrder(DroneOrderKind.ReleaseTow, drone => drone.ReleaseTow());
    }

    public sealed class DroneOrderResult
    {
        public DroneHandle Drone { get; }
        public DroneOrder Order { get; }
        public ActionResult Result { get; }

        internal DroneOrderResult(DroneHandle drone, DroneOrder order, ActionResult result)
        { Drone = drone; Order = order; Result = result; }
    }

    public sealed partial class DroneHandle
    {
        // Only the first action of a dispatched order inherits the queue
        // guard. A listener must remain free to stop it or issue a replacement.
        internal Func<bool> OrderPending;
        private ActionResult OrderAction(string name, Func<Drone, ActionResult> run)
        {
            var pending = OrderPending;
            if (pending == null) return Act(name, run);
            OrderPending = null;
            return Act(name, drone => pending() ? run(drone) :
                ActionResult.Reject("Order interrupted.", ActionStatus.Cancelled));
        }

        /// <summary>Append to this drone's queue. Start a new queue on an idle fleet drone.
        /// A failed or interrupted step discards the rest. CancelMovement stops the queue.</summary>
        public ActionResult QueueOrders(params DroneOrder[] orders) => Act("drone.queue", drone =>
        {
            if (!Api.Supports("drone-orders") || !Api.Supports("navigation") || IsSalvage)
                return World.Blocked("Order queues require a fleet drone and navigation hooks.");
            return Navigation.Enqueue(this, orders);
        });

        /// <summary>Local queued orders, including the current step. Checkpoints never transmit these orders.</summary>
        public DroneOrder[] PendingOrders => Navigation.Pending(this);
    }

    public static partial class Navigation
    {
        /// <summary>One result per completed step or interrupted head of a queue. Scene changes and
        /// restoring routes discard queued work silently.</summary>
        public static GameEvent<DroneOrderResult> OrderFinished { get; } = new GameEvent<DroneOrderResult>("drone.order");

        private sealed class Sequence
        {
            internal DroneHandle Drone;
            internal readonly Queue<DroneOrder> Orders = new Queue<DroneOrder>();
            internal bool Started;
            internal bool Interrupted;
            internal int LastFrame = -1;
            internal Trip Trip;
            internal ExecutedCommand Approach;
        }

        private static readonly List<Sequence> sequences = new List<Sequence>();

        private static Sequence SequenceFor(int id)
        {
            foreach (var entry in sequences) if (entry.Drone.InstanceId == id) return entry;
            return null;
        }

        internal static DroneOrder[] Pending(DroneHandle drone) =>
            drone.IsCurrent ? SequenceFor(drone.InstanceId)?.Orders.ToArray() ?? new DroneOrder[0] : new DroneOrder[0];

        internal static ActionResult Enqueue(DroneHandle handle, DroneOrder[] orders)
        {
            var entry = SequenceFor(handle.InstanceId);
            if (orders == null || orders.Length == 0 || orders.Length > RouteQueue.MaxStops - (entry?.Orders.Count ?? 0) ||
                Array.Exists(orders, item => item == null))
                return ActionResult.Reject("Supply a non-empty list of orders. The queue holds up to 1024.");
            if (entry == null)
            {
                var drone = handle.Native;
                var issue = DroneHandle.CanDrive(drone);
                if (issue != null) return issue;
                if (drone.isGatheringLoot || drone.brain.CurrentState != drone.brain.StateIdle.StateId || QueueFor(handle) != null)
                    return World.Blocked("Start a queue on an idle drone.");
                entry = new Sequence { Drone = handle };
                sequences.Add(entry);
            }
            foreach (var order in orders) entry.Orders.Enqueue(order);
            return ActionResult.Success;
        }

        private static ActionResult Interrupted() => ActionResult.Reject("Order interrupted.", ActionStatus.Cancelled);

        // A native stop clears the gatherer's flags just like a successful final pickup.
        // Record the interruption before that happens and report it after the state change.
        internal static void InterruptGather(Drone drone)
        {
            if (sequences.Count == 0 || MissionCheckpoint.Restoring) return;
            var entry = SequenceFor(drone.GetInstanceID());
            if (entry != null && entry.Started && entry.Orders.Peek().Kind == DroneOrderKind.GatherAll)
                entry.Interrupted = true;
        }

        internal static void StopOrders(Drone drone, bool silent = false)
        {
            if (sequences.Count == 0) return;
            var entry = SequenceFor(drone.GetInstanceID());
            if (entry == null) return;
            if (silent || MissionCheckpoint.Restoring) sequences.Remove(entry);
            else Finish(entry, Interrupted());
        }

        private static void Finish(Sequence entry, ActionResult result)
        {
            // A GameActions listener can stop the queue during dispatch.
            if (!sequences.Contains(entry)) return;
            var order = entry.Orders.Dequeue();
            entry.Started = false;
            entry.Trip = null;
            entry.Approach = null;
            if (!result.Succeeded || entry.Orders.Count == 0) sequences.Remove(entry);
            if (OrderFinished.Count != 0) OrderFinished.Raise(new DroneOrderResult(entry.Drone, order, result));
        }

        private static void UpdateOrders()
        {
            if (sequences.Count == 0 || !World.IsLoaded || !GlobalSettings.MissionStarted ||
                GlobalSettings.IsGamePaused || DungeonManager.Instance.IsExiting) return;
            for (int i = sequences.Count - 1; i >= 0; i--)
            {
                if (i >= sequences.Count) continue;
                var entry = sequences[i];
                // Listeners may remove another drone's sequence during the event.
                if (entry.LastFrame == UnityEngine.Time.frameCount) continue;
                entry.LastFrame = UnityEngine.Time.frameCount;
                try { Advance(entry); }
                catch (Exception error)
                {
                    Api.Report(Plugin.PluginId, "drone.order", error);
                    Finish(entry, ActionResult.Reject(error.Message, ActionStatus.Failed));
                }
            }
        }

        private static void Advance(Sequence entry)
        {
            var handle = entry.Drone;
            if (!handle.IsCurrent) { Finish(entry, World.Stale()); return; }
            var drone = handle.Native;
            var order = entry.Orders.Peek();
            if (entry.Interrupted || drone.IsDead || drone.IsInSpace || drone.IsDisabledButAlive ||
                drone.IsStunned || drone.IsBeingTowed || drone.isBeingPulledOut || drone.IsUnderShipControl || handle.IsSalvage)
            { Finish(entry, Interrupted()); return; }
            if (!entry.Started)
            {
                if (drone.brain.CurrentState != drone.brain.StateIdle.StateId || drone.isGatheringLoot || drone.isPumpingFuel)
                { Finish(entry, Interrupted()); return; }
                entry.Started = true;
                handle.OrderPending = () => sequences.Contains(entry);
                ActionResult result;
                try { result = order.Start(handle); }
                finally { handle.OrderPending = null; }
                if (!sequences.Contains(entry)) return;
                if (!result.Succeeded) { Finish(entry, result); return; }
                if (order.Kind == DroneOrderKind.Navigate)
                    entry.Trip = routes.Find(route => route.Drone.InstanceId == handle.InstanceId);
                entry.Approach = DroneHandle.PendingCommand(drone);
            }

            if (order.Kind == DroneOrderKind.Navigate)
            {
                if (entry.Trip != null && routes.Contains(entry.Trip)) return;
                Finish(entry, entry.Trip?.Reached == true ? ActionResult.Success : Interrupted());
                return;
            }
            var command = DroneHandle.PendingCommand(drone);
            if (order.Kind == DroneOrderKind.GatherAll)
            {
                if (entry.Approach != null && drone.IsUnderPlayerControl && !drone.isPumpingFuel)
                { Finish(entry, Interrupted()); return; }
                if (drone.isGatheringLoot || drone.isPumpingFuel) return;
            }
            if (command != null)
            {
                if (!ReferenceEquals(command, entry.Approach)) Finish(entry, Interrupted());
                return;
            }
            if (order.Door?.IsCurrent == true && order.Door.Native.IsTryingToOpen) return;
            Finish(entry, order.Complete == null || order.Complete(handle) ? ActionResult.Success : Interrupted());
        }
    }
}
