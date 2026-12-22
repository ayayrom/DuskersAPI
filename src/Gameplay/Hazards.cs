using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DuskersAPI
{
    [Flags]
    public enum RoomHazard
    {
        None = 0, LosingPressure = 1, Vacuum = 2, RegainingPressure = 4, Punctured = 8,
        RadiationWarning = 16, Flooding = 32, Irradiated = 64, Venting = 128, Decontaminating = 256
    }

    public sealed class HazardChange
    {
        public RoomHandle Room { get; }
        public RoomHazard Previous { get; }
        public RoomHazard Current { get; }

        internal HazardChange(Room room, RoomHazard previous, RoomHazard current)
        { Room = World.Wrap(room); Previous = previous; Current = current; }
    }

    public sealed class RadiationRequest : Cancellable
    {
        public RoomHandle Room { get; }
        public string Source { get; }
        public float Factor { get; set; }

        internal RadiationRequest(Room room, string reason, float factor)
        { Room = World.Wrap(room); Source = reason; Factor = factor; }
    }

    public static partial class Hazards
    {
        public static GameEvent<HazardChange> Changed { get; } = new GameEvent<HazardChange>("hazard.change");
        public static GameEvent<RadiationRequest> Radiating { get; } = new GameEvent<RadiationRequest>("hazard.radiate");
        public static GameEvent<RoomHandle> Impact { get; } = new GameEvent<RoomHandle>("hazard.impact");
        public static GameEvent<DroneHandle> Ejecting { get; } = new GameEvent<DroneHandle>("hazard.eject");

        internal static RoomHazard State(Room room)
        {
            RoomHazard state = RoomHazard.None;
            if (room.IsPendingDepressure) state |= RoomHazard.LosingPressure;
            if (room.IsDepressurized) state |= RoomHazard.Vacuum;
            if (room.IsPendingPressurize) state |= RoomHazard.RegainingPressure;
            if (room.IsPunctured) state |= RoomHazard.Punctured;
            if (room.IsInPreNaturalRadiationState) state |= RoomHazard.RadiationWarning;
            if (room.IsFillingWithRadiation) state |= RoomHazard.Flooding;
            if (room.IsRadiated) state |= RoomHazard.Irradiated;
            if (room.IsVentingRadiation) state |= RoomHazard.Venting;
            if (room.IsDecontaminating || room.IsPendingDecontaminate) state |= RoomHazard.Decontaminating;
            return state;
        }
    }

    public sealed partial class RoomHandle
    {
        private static readonly MethodInfo seal = AccessTools.PropertySetter(typeof(Room), "IsPunctured");
        private static readonly MethodInfo pressurize = AccessTools.Method(typeof(Room), "PressurizeRoom");
        private static readonly MethodInfo containment = AccessTools.Method(typeof(DungeonManager), "RadiationIsContained");
        private static readonly FieldInfo source = AccessTools.Field(typeof(Room), "radiationSourceFactor");
        public RoomHazard HazardsNow => Hazards.State(Native);
        public bool IsPunctured => Native.IsPunctured;
        public bool IsVacuum => Native.IsDepressurized;
        public bool IsContaminated => Native.IsFillingWithRadiation || Native.IsRadiated;
        public bool RadiationContained => (bool)containment.Invoke(DungeonManager.Instance, new object[] { Native });
        public float RadiationFactor => (float)source.GetValue(Native);

        public ActionResult Radiate(string reason, float factor = 1) => Act("hazard.radiate", room =>
        {
            if (!World.Positive(factor) || string.IsNullOrEmpty(reason)) return ActionResult.Reject("Supply a reason and positive factor.");
            if (IsContaminated || room.IsInPreNaturalRadiationState) return World.Blocked("Already contaminated or pending.");
            room.Radiate(reason, factor);
            return IsContaminated ? ActionResult.Success : ActionResult.Reject("Radiation prevented.", ActionStatus.Cancelled);
        });

        public ActionResult Decontaminate() => Act("hazard.decontaminate", room =>
        {
            if (!IsContaminated) return World.Blocked("No radiation to remove.");
            room.BeginDecontaminate();
            return ActionResult.Success;
        });

        public ActionResult Contain() => Act("hazard.contain", room =>
        {
            foreach (var door in Doors)
            {
                var result = door.Close();
                if (!result.Succeeded) return result;
            }
            return RadiationContained ? ActionResult.Success : World.Blocked("Unsealed opening.");
        });

        public ActionResult Vent(DoorHandle airlock) => Act("hazard.vent", room =>
        {
            if (airlock == null || !airlock.IsCurrent || !airlock.IsAirlock || airlock.IsDocked ||
                !room.corridors.Contains(airlock.Corridor)) return ActionResult.Reject("Select an undocked airlock in this room.");
            return airlock.Open(allowVacuum: true);
        });

        /// <summary>An impact can eject the room contents, destroy devices and expose connected rooms.</summary>
        public ActionResult Impact(string reason, int breakChance = 50, int openChance = 25, int radiationOnlyChance = 0) =>
            Act("hazard.impact", room =>
            {
                if (string.IsNullOrEmpty(reason) || breakChance < 0 || breakChance > 100 || openChance < 0 ||
                    openChance > 100 || radiationOnlyChance < 0 || radiationOnlyChance > 100)
                    return ActionResult.Reject("Supply an impact reason and percentages from 0 to 100.");
                if (IsBoardingVessel || IsPunctured) return World.Blocked("Choose an intact derelict room.");
                room.DestroyByImpact(reason, breakChance, openChance, radiationOnlyChance);
                return ActionResult.Success;
            });

        public ActionResult SealBreach(bool immediately = false) => Act("hazard.seal", room =>
        {
            if (room.IsPunctured) seal.Invoke(room, new object[] { false });
            room.PotentiallyNoLongerExposedToOutside();
            if (immediately)
            {
                pressurize.Invoke(room, null);
                if (!room.IsDepressurized) room.IsPendingPressurize = false;
            }
            if (room.IsDepressurized && !room.IsPendingPressurize)
                return World.Blocked("Another path to space remains open.");
            return ActionResult.Success;
        });
    }

    public sealed partial class DroneHandle
    {
        public bool BeingPulled => Native.isBeingPulledOut;
        public bool InSpace => Native.IsInSpace;
        public ActionResult PullToward(DoorHandle airlock) => Act("drone.suction", drone =>
        {
            if (airlock == null || !airlock.IsCurrent || !airlock.IsAirlock || airlock.IsDocked ||
                airlock.State != DoorState.Open || drone.CurrentRoom == null || !drone.CurrentRoom.corridors.Contains(airlock.Corridor))
                return World.Blocked("Requires an open, undocked airlock in this room.");
            drone.PullOutOfRoom(airlock.Corridor.transform.position, airlock.Corridor);
            return ActionResult.Success;
        });
        public ActionResult CancelSuction() => Act("drone.stop-suction", drone =>
        {
            if (!drone.isBeingPulledOut) return World.Blocked("Drone is not being pulled.");
            drone.CancelSuckOutOfRoom();
            return ActionResult.Success;
        });
    }
}
