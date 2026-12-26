using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    public static partial class World
    {
        public static RoomHandle BoardingRoom => IsLoaded ? Wrap(DungeonManager.Instance.BoardingVessel) : null;

        // Native room commands resolve a label again, even with a live handle.
        internal static ActionResult CheckRoomLabel(RoomHandle target)
        {
            if (target == null || !target.IsCurrent) return Stale();
            var room = target.Native;
            if (string.IsNullOrEmpty(room.Label)) return Blocked("Room has no command label.");
            foreach (var other in DungeonManager.Instance.rooms)
                if (other != null && other != room && string.Equals(other.Label, room.Label, StringComparison.OrdinalIgnoreCase))
                    return Blocked("Room label is ambiguous.");
            return null;
        }

        public static ActionResult ClearRoomFlags() => GameActions.Run("room.clear-flags", null, () =>
        {
            if (!IsLoaded || DungeonManager.Instance.IsExiting) return Blocked("Open a mission.");
            var rooms = DungeonManager.Instance.rooms;
            foreach (var room in rooms)
                if (room != null && room.isFlagged && room.labelTextObject == null)
                    return Blocked("A flagged room has no schematic label.");
            foreach (var room in rooms)
                if (room != null && room.isFlagged) room.ClearRoomFlag();
            return ActionResult.Success;
        });

        public static RoomHandle RoomAt(Vector2 position)
        {
            if (!IsLoaded || !Finite(position.x) || !Finite(position.y)) return null;
            foreach (var room in DungeonManager.Instance.rooms)
            {
                if (room == null) continue;
                var bounds = room.GetComponent<Collider>().bounds;
                if (bounds.Contains(new Vector3(position.x, position.y, bounds.center.z))) return Wrap(room);
            }
            return null;
        }
    }

    public sealed partial class RoomHandle
    {
        public Bounds Bounds => Native.GetComponent<Collider>().bounds;
        public Vector3 Center => Bounds.center;
        public bool IsBoardingVessel => Native.boardingVessel;
        public bool IsVisible => Native.IsVisible;
        public bool IsScanned => Native.isScanned;
        public bool IsOnSchematic => Native.onSchematic;
        public bool IsFlagged => Native.isFlagged;
        public bool IsPowered => Native.isPowered;
        public bool IsDiscovered => Native.hasBeenDiscovered;
        public bool IsExplored => Native.isExplored;
        public Waypoint[] Waypoints => Native.Waypoints?.ToArray() ?? new Waypoint[0];
        public Corridor[] Corridors => Native.corridors?.ToArray() ?? new Corridor[0];
        public RoomItem[] Items => Native.roomItems?.ToArray() ?? new RoomItem[0];
        public PowerInletHandle Inlet => PowerInletHandle.Wrap(Native.PowerInlet);
        public PowerInletHandle[] PossibleSources => PowerInletHandle.WrapAll(Native.potentialPowerSourceList);
        public PowerInletHandle[] Sources => PowerInletHandle.WrapAll(Native.currentPowerSourceList);

        public RoomHandle[] Adjacent
        {
            get
            {
                var result = new List<RoomHandle>();
                foreach (var room in Native.getAdjacentRooms())
                    if (room != null) result.Add(World.Wrap(room));
                return result.ToArray();
            }
        }

        public DroneHandle[] Occupants
        {
            get
            {
                var room = Native;
                var drones = new List<DroneHandle>();
                var fleet = DroneManager.Instance;
                if (fleet.dronesList != null)
                    foreach (var drone in fleet.dronesList)
                        if (drone != null && drone.CurrentRoom == room) drones.Add(World.Wrap(drone));
                if (fleet.LootableDronesList != null)
                    foreach (var drone in fleet.LootableDronesList)
                        if (drone != null && drone.CurrentRoom == room) drones.Add(World.Wrap(drone));
                return drones.ToArray();
            }
        }

        public BaseEnemy[] Enemies
        {
            get
            {
                var room = Native;
                var enemies = new List<BaseEnemy>();
                var manager = EnemyManager.Instance;
                if (manager != null && manager.Enemies != null)
                    foreach (var enemy in manager.Enemies)
                        if (enemy != null && enemy.CurrentRoom == room) enemies.Add(enemy);
                return enemies.ToArray();
            }
        }

        public T[] ItemsOfType<T>() where T : RoomItem
        {
            var items = new List<T>();
            foreach (var item in Items)
                if (item != null && item is T match) items.Add(match);
            return items.ToArray();
        }

        public ActionResult Relabel(int number) => Act("room.label", room =>
        {
            if (number < 1 || number > 9999) return ActionResult.Reject("Use a room number from 1 to 9999.");
            string label = "r" + number.ToString(CultureInfo.InvariantCulture);
            var other = World.FindRoom(label);
            if (other != null && other.Native != room) return ActionResult.Reject("That room number is already used.");
            room.Label = room.LabelSimple = label;
            if (room.labelTextObject != null) room.labelTextObject.text = label;
            var manager = DungeonManager.Instance;
            manager.LastRevealedRoomNumber = Math.Max(manager.LastRevealedRoomNumber, number);
            return ActionResult.Success;
        });

        /// <summary>Set the schematic flag. Repeating the same value leaves the flag and label alone.</summary>
        public ActionResult SetFlagged(bool flagged) => Act("room.flag", room =>
        {
            if (room.isFlagged == flagged) return ActionResult.Success;
            if (room.labelTextObject == null) return World.Blocked("Room has no schematic label.");
            if (flagged) room.ToggleRoomFlag();
            else room.ClearRoomFlag();
            return room.isFlagged == flagged ? ActionResult.Success : World.Blocked("Room flag unchanged.");
        });

        public ActionResult Discover() => Act("room.discover", room =>
        {
            if (!room.hasBeenDiscovered)
                AccessTools.Method(typeof(Room), "MarkAsDiscovered").Invoke(room, null);
            room.ExternallyMarkAsOnSchematic();
            return ActionResult.Success;
        });

        public ActionResult SetExplored(bool explored) => Act("room.explore", room =>
        {
            if (explored) room.ExternallyMarkAsExplored();
            else room.isExplored = false;
            room.RefreshCameraView();
            return ActionResult.Success;
        });

        public ActionResult SetVisible(bool visible) => Act("room.visible", room =>
        {
            if (visible) room.Show();
            else room.Hide();
            return ActionResult.Success;
        });

        public ActionResult Scan(bool useLocalScanner = true) => Act("room.scan", room =>
        {
            if (useLocalScanner && room.scannerBroken) return World.Blocked("The local scanner is broken.");
            room.scan(useLocalScanner);
            return room.isScanned ? ActionResult.Success : World.Blocked("Scan failed.");
        });

        /// <summary>Direct room override. Use the inlet for a persistent routing change.</summary>
        public ActionResult SetPower(bool powered) => Act("room.power", room =>
        {
            if (room.isPowered != powered) room.power(null, powered);
            return room.isPowered == powered ? ActionResult.Success : World.Blocked("Power unchanged.");
        });

        public bool ScannerBroken => Native.scannerBroken;
        public bool MotionBroken => Native.motionBroken;

        public ActionResult SetSensorOutage(bool scannerBroken, bool motionBroken) => Act("room.sensors", room =>
        {
            room.scannerBroken = scannerBroken;
            room.motionBroken = motionBroken;
            return ActionResult.Success;
        });
    }

    public sealed class PowerInletHandle : MissionObject<DungeonPowerInlet>
    {
        private PowerInletHandle(DungeonPowerInlet value) : base(value) { }
        internal static PowerInletHandle Wrap(DungeonPowerInlet value) => value == null ? null : new PowerInletHandle(value);
        internal static PowerInletHandle[] WrapAll(List<DungeonPowerInlet> values)
        {
            var result = new List<PowerInletHandle>();
            if (values != null)
                foreach (var item in values)
                    if (item != null) result.Add(Wrap(item));
            return result.ToArray();
        }

        internal override bool Contains(DungeonPowerInlet value) => value.roomLocation != null &&
            (value.roomLocation.PowerInlet == value || value.roomLocation.roomItems.Contains(value));

        public bool IsPowered => Native.powered;
        /// <summary>Native Power Manager capacity, including the room that contains the inlet.</summary>
        public int Capacity => Native.RoomCount;
        public int PoweredCount
        {
            get
            {
                var inlet = Native;
                int count = 0;
                foreach (var room in inlet.rooms)
                    if (room != null && room.isPowered && room.currentPowerSourceList.Contains(inlet)) count++;
                return count;
            }
        }
        public RoomHandle Room => World.Wrap(Native.roomLocation);
        public RoomHandle[] Connections
        {
            get
            {
                var rooms = new List<RoomHandle>();
                foreach (var room in Native.rooms)
                    if (room != null) rooms.Add(World.Wrap(room));
                return rooms.ToArray();
            }
        }

        public ActionResult SetPower(bool powered) => Act("inlet.power", inlet =>
        {
            if (powered && (inlet.IsDead || inlet.IsStunned)) return World.Blocked("Inlet unavailable.");
            if (inlet.powered == powered) return ActionResult.Success;
            if (powered) inlet.PowerUp(null);
            else inlet.PowerDown(null);
            return inlet.powered == powered ? ActionResult.Success : World.Blocked("Power unchanged.");
        });

        public ActionResult Route(RoomHandle room, bool connected) => Act("inlet.route", inlet =>
        {
            if (room == null || !room.IsCurrent) return World.Stale();
            if (!inlet.powered) return World.Blocked("Power the inlet first.");
            bool changed = connected ? inlet.PowerUpRoom(room.Native) : inlet.PowerDownRoom(room.Native);
            return changed ? ActionResult.Success : World.Blocked("No eligible connection.");
        });
    }

    public sealed partial class DroneHandle
    {
        public ActionResult Generator(bool enabled) => OrderAction("drone.generator", drone =>
        {
            if (drone.IsDead || IsSalvage) return World.Blocked("Choose a working fleet drone.");
            foreach (var upgrade in drone.Upgrades)
            {
                if (!(upgrade is GeneratorUpgrade generator) || !generator.PoweredUp || generator.IsBroken) continue;
                if (!enabled)
                {
                    CancelApproach(generator);
                    if (!generator.IsActivated) return ActionResult.Success;
                    generator.CancelAbility();
                    return !generator.IsActivated ? ActionResult.Success : World.Blocked("Generator is still active.");
                }
                if (generator.IsActivated) return ActionResult.Success;
                var issue = CanDrive(drone);
                if (issue != null) return issue;
                var inlet = drone.CurrentRoom?.PowerInlet;
                if (inlet == null || inlet.IsDead || inlet.IsStunned || inlet.powered)
                    return World.Blocked("Choose a room with an available, unpowered inlet.");
                // In 1.205 the explicit 'on' branch activates the ability without
                // attaching the inlet. The ordinary command establishes both ends.
                bool walking = Approach(generator, inlet.gameObject, () => inlet != null &&
                    drone.CurrentRoom?.PowerInlet == inlet && !inlet.powered && !inlet.IsDead && !inlet.IsStunned);
                return generator.IsActivated && inlet.powered || walking
                    ? ActionResult.Success : World.Blocked("No usable generator inlet.");
            }
            return World.Blocked("A powered generator upgrade is required.");
        });
    }
}
