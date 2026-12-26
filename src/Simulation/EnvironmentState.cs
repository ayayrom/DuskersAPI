using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DuskersAPI
{
    internal static class EnvironmentState
    {
        private static readonly StateFields roomFields = new StateFields(typeof(Room),
            "scannerBroken", "motionBroken", "_isPowered", "_isExplored", "onSchematic", "hasBeenDiscovered",
            "isScanned", "isFlagged", "IsPunctured", "IsDepressurized", "IsPendingDepressure", "IsPendingPressurize",
            "IsInPreNaturalRadiationState", "IsFillingWithRadiation", "IsRadiated", "IsVentingRadiation",
            "IsPendingDecontaminate", "IsDecontaminating", "RadiationLikely", "RadiationPossible",
            "isInInitialExposure", "isPendingRadiationVenting", "isRadiatedDueToExposure", "willNaturalRadiationFail",
            "radiationSourceFactor", "preNaturalRadiationTimer", "destructionTimer", "destructionTime",
            "destructionAttackTimer", "destructionComtaminationTimer", "timerExposureEvents", "timerDecontaminateEvents");
        private static readonly StateFields doorFields = new StateFields(typeof(Door),
            "state", "powered", "isDead", "currentHitPoints", "IsDisconnected", "isDisconnecting",
            "IsTryingToOpen", "IsTryingToClose", "timerAnimate", "timerRetry", "pryAttemptPass",
            "isPartiallyOpen", "isPartiallyClosed", "isBlinkingAirlockSeal", "TimeStunned", "IsStunned");
        private static readonly StateFields corridorFields = new StateFields(typeof(Corridor),
            "isWelded", "_onSchematic", "hasBeenDiscovered", "_isExplored", "isSurroundedByRadiation");
        private static readonly System.Reflection.FieldInfo airlock = StateFields.Field(typeof(Room), "_openAirlock");

        internal static void Write(BinaryWriter w)
        {
            foreach (var room in World.Rooms)
            {
                roomFields.Write(w, room.Native);
                w.Reference(room.Native.openAirlock);
            }
            foreach (var handle in World.Doors)
            {
                var door = handle.Native;
                doorFields.Write(w, door);
                corridorFields.Write(w, door.corridor);
                w.Vector(door.sliderA.localPosition);
                w.Vector(door.sliderB.localPosition);
            }
        }

        internal static void Read(BinaryReader r, List<Action> apply)
        {
            foreach (var handle in World.Rooms)
            {
                var room = handle.Native;
                bool flagged = room.isFlagged, powered = room.isPowered;
                apply.Add(roomFields.Read(r, room));
                var opening = r.Reference<Corridor>();
                if (opening != null && !opening.IsAirlock) throw new InvalidDataException("Invalid pressure source.");
                apply.Add(() =>
                {
                    airlock.SetValue(room, opening);
                    if (room.labelTextObject != null && (flagged != room.isFlagged || powered != room.isPowered))
                        room.labelTextObject.color = room.isFlagged ? room.FlaggedRoomColor :
                            room.isPowered ? DungeonManager.Instance.SVPoweredRoom : DungeonManager.Instance.SVUnPoweredRoom;
                    room.RefreshCameraView();
                });
            }
            foreach (var handle in World.Doors)
            {
                var door = handle.Native;
                apply.Add(doorFields.Read(r, door));
                apply.Add(corridorFields.Read(r, door.corridor));
                var a = r.Vector();
                var b = r.Vector();
                if (a.sqrMagnitude > 10000 || b.sqrMagnitude > 10000)
                    throw new InvalidDataException("Invalid door slide position.");
                apply.Add(() =>
                {
                    door.sliderA.localPosition = a;
                    door.sliderB.localPosition = b;
                });
            }
        }
    }
}
