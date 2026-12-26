using System;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public sealed partial class DroneHandle
    {
        public bool IsSelected => Native == DroneManager.Instance.CurrentDrone;
        public bool IsManual => Native.IsUnderPlayerControl;
        public float Health => Native.CurrentHitPoints;
        public float MaxHealth => Native.TotalHitpoints;
        public float Speed => Native.CurrentMaxSpeed;
        public int Slots => Native.NumberOfUpgradeSlots;

        internal static ActionResult CanDrive(Drone drone)
        {
            if (!GlobalSettings.MissionStarted) return World.Blocked("Start the mission before moving.");
            if (drone.brain == null) return World.Blocked("Wait for the drone to finish spawning.");
            if (drone.IsDead || drone.IsDisabledButAlive || drone.IsStunned || drone.isPumpingFuel ||
                drone.IsBeingTowed || drone.IsInSpace || drone.IsUnderShipControl || drone.isBeingPulledOut)
                return World.Blocked("The drone cannot move under its own power.");
            return null;
        }

        private ActionResult Drive(string name, Action<Drone> action) => Act("drone." + name, drone =>
        {
            var failure = CanDrive(drone);
            if (failure != null) return failure;
            action(drone);
            return ActionResult.Success;
        });

        public ActionResult Select() => Act("drone.select", drone =>
        {
            if (IsSalvage || drone.IsDead || drone.InterfaceDisconnected || !drone.IsVisible)
                return World.Blocked("Drone unavailable for selection.");
            var manager = DroneManager.Instance;
            manager.SetDroneNumber(drone.DroneNumber);
            return manager.CurrentDrone == drone ? ActionResult.Success : World.Blocked("Selection refused.");
        });

        /// <summary>One frame of native movement. Call once per frame while held.</summary>
        public ActionResult Move(bool reverse = false) => Drive("move", drone =>
        {
            drone.ClearBraking();
            if (reverse) drone.moveBackwards();
            else drone.moveForward();
        });

        public ActionResult Turn(float degrees)
        {
            if (!World.Finite(degrees)) return ActionResult.Reject("Expected a finite angle.");
            return Drive("turn", drone => drone.RotateDeg(degrees));
        }

        public ActionResult Brake() => Drive("brake", drone =>
        {
            Stop(drone);
            drone.ApplyForce(Vector3.zero, false, true);
            drone.CurrentRawSpeed = 0;
            drone.isMoving = drone.isMovingForwardBack = false;
        });

        public ActionResult Navigate(RoomHandle destination) => Follow(new RouteStop(destination));

        private static void Stop(Drone drone)
        {
            Navigation.Cancel(drone);
            drone.StopPriorNavigation();
            drone.SetUnderPlayerControl();
            drone.CurrentRawSpeed = 0;
            drone.isMoving = drone.isMovingForwardBack = false;
            Navigation.StopOrders(drone);
        }

        public ActionResult CancelMovement() => Act("drone.stop", drone =>
        {
            if (drone.brain == null) return World.Blocked("Wait for the drone to finish spawning.");
            Stop(drone);
            drone.ClearBraking();
            return ActionResult.Success;
        });

        public ActionResult Damage(float amount, DamageType type = DamageType.Physical, ICombatTarget attacker = null) =>
            Act("drone.damage", drone =>
            {
                if (!World.Positive(amount) || !Enum.IsDefined(typeof(DamageType), type))
                    return ActionResult.Reject("Expected positive damage and a known type.");
                if (drone.IsDead) return World.Blocked("Drone is already down.");
                drone.TakeDamage(amount, type, attacker);
                return ActionResult.Success;
            });

        public ActionResult Repair(float amount) => Act("drone.repair", drone =>
        {
            if (!World.Positive(amount)) return ActionResult.Reject("Repair amount must be positive.");
            if (drone.IsDead) return World.Blocked("Revive the drone first.");
            float before = drone.CurrentHitPoints;
            drone.OverrideCurrentHitpoints(Math.Min(before + amount, drone.TotalHitpoints));
            if (before != drone.CurrentHitPoints) World.DroneRepaired.Raise(this);
            return ActionResult.Success;
        });

        public ActionResult Disable() => Act("drone.disable", drone =>
        {
            if (drone.IsDead || IsSalvage) return World.Blocked("Drone is already down.");
            Stop(drone);
            drone.IsDisabledButAlive = true;
            drone.Kill(true, false);
            return ActionResult.Success;
        });

        public ActionResult Revive(float health) => Act("drone.revive", drone =>
        {
            if (!World.Positive(health) || health > drone.TotalHitpoints)
                return ActionResult.Reject("Choose health between zero and the drone maximum.");
            if (!drone.IsDead || IsSalvage || drone.IsInSpace || drone.IsBeingTowed)
                return World.Blocked("Choose a downed fleet drone and release any tow.");
            DroneDeathPatch.Revive(drone, health);
            World.DroneRevived.Raise(this);
            return ActionResult.Success;
        });

        public ActionResult SelfDestruct() => Drive("self-destruct", drone => drone.SelfDestruct());

        /// <summary>Swap two occupied fleet positions. Native extraction matches the roster by number.</summary>
        public ActionResult SwapNumber(int number) => Act("drone.swap-number", drone =>
        {
            var manager = DroneManager.Instance;
            var other = World.FindDrone(number)?.Native;
            if (other == null || IsSalvage || other == drone)
                return ActionResult.Reject("Choose a different numbered fleet drone.");
            int before = drone.DroneNumber;
            if (!GlobalSettings.IsTutorial)
            {
                var fleet = GlobalSettings.GameState.ThePlayer.Drones;
                var first = fleet.Find(x => x != null && x.InternalID == drone.InternalID);
                var second = fleet.Find(x => x != null && x.InternalID == other.InternalID);
                if (drone.InternalID <= 0 || other.InternalID <= 0 || first == null || second == null ||
                    first.DroneNumber != before || second.DroneNumber != number)
                    return World.Blocked("Campaign roster and mission fleet disagree.");
                first.DroneNumber = number;
                second.DroneNumber = before;
                Swap(fleet, first, second);
            }
            drone.SetDroneNumber(number);
            other.SetDroneNumber(before);
            Swap(manager.dronesList, drone, other);
            Swap(manager.IDronesList, drone, other);
            if (manager.CurrentDrone == drone || manager.CurrentDrone == other)
                manager.SetDroneNumber(manager.CurrentDrone.DroneNumber);
            return ActionResult.Success;
        });

        private static void Swap<T>(System.Collections.Generic.List<T> list, T first, T second)
        {
            if (list == null) return;
            int a = list.IndexOf(first), b = list.IndexOf(second);
            if (a < 0 || b < 0) return;
            list[a] = second;
            list[b] = first;
        }

        public ActionResult Rename(string name) => Act("drone.rename", drone =>
        {
            if (string.IsNullOrEmpty(name) || name.Trim().Length == 0 || name.Length > 40 ||
                name.IndexOfAny(new[] { '|', '=', ':', '\n', '\r', '\0' }) >= 0)
                return ActionResult.Reject("Use a short drone name without save delimiters.");
            foreach (var other in DroneManager.Instance.dronesList)
                if (other != null && other != drone &&
                    string.Equals(name.Trim(), other.DroneName, StringComparison.OrdinalIgnoreCase))
                    return ActionResult.Reject("Another drone has that name.");
            drone.DroneName = name.Trim();
            AccessTools.Field(typeof(Drone), "_guiDroneNote").SetValue(drone, null);
            AccessTools.Field(typeof(Drone), "_TowId").SetValue(drone, "");
            return ActionResult.Success;
        });

        /// <summary>Change base stats. Refuses to hide occupied slots.</summary>
        public ActionResult Configure(float maxHealth, float speed, int slots) => Act("drone.configure", drone =>
        {
            if (!World.Positive(maxHealth) || !World.Positive(speed) || slots < 1 ||
                slots > GlobalSettings.Constants.MAX_DRONE_UPGRADE_SLOT_COUNT)
                return ActionResult.Reject("Expected positive health and speed and 1 to 4 slots.");
            for (int i = slots; i < drone.Upgrades.Count; i++)
                if (drone.Upgrades[i] != null) return World.Blocked("Remove upgrades from the disabled slots first.");
            while (drone.Upgrades.Count < slots) drone.Upgrades.Add(null);
            drone.NumberOfUpgradeSlots = slots;
            drone.OverrideTotalHitpoints(maxHealth);
            drone.OverrideCurrentHitpoints(Math.Min(drone.CurrentHitPoints, maxHealth));
            drone.OriginalSpeed = speed;
            AccessTools.Method(typeof(Drone), "UpdateSpeed").Invoke(drone, null);
            return ActionResult.Success;
        });

        public ActionResult SetHandling(EngineTypeEnum engine, float veer, float pitch) =>
            Act("drone.handling", drone =>
            {
                if (!Enum.IsDefined(typeof(EngineTypeEnum), engine) || !World.Finite(veer) || !World.Finite(pitch))
                    return ActionResult.Reject("Invalid handling traits.");
                drone.engineType = engine;
                drone.TraitVeer = drone.TraitPermVeer = veer;
                drone.TraitPitchOffset = pitch;
                return ActionResult.Success;
            });

        /// <summary>Bring salvage back to the boarding vessel for the native end-of-mission recovery step.</summary>
        public ActionResult Recover() => Act("drone.recover", drone =>
        {
            if (!IsSalvage || drone.ignoreOnExit || drone.IsInSpace || drone.IsBeingTowed)
                return World.Blocked("Choose untowed salvage still on the ship.");
            if (!GlobalSettings.IsTutorial && GlobalSettings.GameState.ThePlayer.Drones.Count >= 7)
                return World.Blocked("No reserve drone slots available.");
            Room vessel = DungeonManager.Instance.BoardingVessel;
            if (vessel == null || !vessel.PickSafeLocationForDrone(drone, out var position))
                return World.Blocked("No safe location on the boarding vessel.");
            drone.MoveToPosition(position);
            drone.CurrentRoom = vessel;
            drone.CurrentCorridor = null;
            World.DroneRecovered.Raise(this);
            return ActionResult.Success;
        });

        /// <summary>Request native removal. The manager finalizes it during its next update.</summary>
        public ActionResult Remove() => Act("drone.remove", drone =>
        {
            if (PendingTransport != null) return World.Blocked("Wait for the scheduled transport to finish.");
            if (drone.IsBeingTowed || drone.ItemBeingTowed != null || IsSelected)
                return World.Blocked("Select a different drone and release any tow first.");
            drone.Vaporize(false);
            return ActionResult.Success;
        });
    }

    public static partial class World
    {
        public static ActionResult SpawnSalvage(RoomHandle room, bool repairable, out DroneHandle created)
        {
            DroneHandle result = null;
            var status = GameActions.Run("drone.spawn-salvage", room, () =>
            {
                if (room == null || !room.IsCurrent) return Stale();
                if (DungeonManager.Instance.IsExiting) return Blocked("Mission is ending.");
                var manager = DroneManager.Instance;
                int count = manager.LootableDronesList.Count;
                int number = 5;
                foreach (var other in manager.LootableDronesList)
                    if (other != null) number = Math.Max(number, other.DroneNumber + 1);
                // PlaceLootableDroneInRoom rerolls upgrades on every existing salvage drone.
                // Use the single-object placement method with a tested free footprint.
                var bounds = new Bounds(room.Native.transform.position, new Vector3(1, 1, 1));
                if (!room.Native.PickSafeLocationForBounds(bounds, out var position))
                    return Blocked("No safe salvage spawn location.");
                manager.PlaceLootableDrone(number, room.Native, position, true, repairable);
                if (manager.LootableDronesList.Count <= count) return Blocked("No salvage spawn location.");
                result = Wrap(manager.LootableDronesList[count]);
                return ActionResult.Success;
            });
            created = result;
            return status;
        }
    }
}
