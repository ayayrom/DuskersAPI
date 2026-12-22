using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed class NativeSignal
    {
        public GeneralEventType Type { get; }
        public EventArgs Arguments { get; }
        public object Sender { get; }
        public object Data => (Arguments as GeneralEventArgs)?.Data;

        internal NativeSignal(GeneralEventType type, EventArgs arguments, object sender)
        {
            Type = type;
            Arguments = arguments;
            Sender = sender;
        }
    }

    public static partial class World
    {
        public static GameEvent<NativeSignal> Signal { get; } = new GameEvent<NativeSignal>("game.signal");
        public static GameEvent<DoorHandle> Undocking { get; } = new GameEvent<DoorHandle>("boarding.undock");
        public static GameEvent<DoorHandle> Docked { get; } = new GameEvent<DoorHandle>("boarding.dock");

        public static DoorHandle DockedAirlock
        {
            get
            {
                if (!IsLoaded || BoardingShip.Instance == null) return null;
                var link = BoardingShip.Instance.CurrentAirlock;
                return link == null || link.door == null ? null : new DoorHandle(link.door);
            }
        }
    }

    public sealed partial class DoorHandle
    {
        /// <summary>Ask the game to move the boarding ship. A blocked departure requires explicit confirmation.</summary>
        public ActionResult Dock(bool confirmBlockedDeparture = false) => Act("boarding.dock", door =>
        {
            var ship = BoardingShip.Instance;
            if (!IsAirlock || IsDocked || ship == null || ship.IsRedockingShip || !door.corridor.IsVisible ||
                !door.corridor.onSchematic) return World.Blocked("Choose a visible, unoccupied airlock.");
            if (GlobalSettings.GameState.ThePlayer.CurrentDockedDungeon == null)
                return World.Blocked("No active boarding target.");
            var command = new ExecutedCommand(new CommandDefinition("dock", ""),
                new List<string> { door.LabelSimple }, new List<int>(), "dock " + Label)
                { RequestConfirmed = confirmBlockedDeparture };
            ship.ExecuteCommand(command, false);
            if (command.RequestConfirmation && !confirmBlockedDeparture)
                return World.Blocked("Current airlock cannot close. Confirm departure to continue.");
            return ship.destinationAirlock == door.corridor || ship.CurrentAirlock == door.corridor
                ? ActionResult.Success : World.Blocked("Docking request refused.");
        });
    }

    [HarmonyPatch(typeof(EventManager), "Publish", new[] { typeof(GeneralEventType), typeof(EventArgs), typeof(object) })]
    internal static class SignalPatch
    {
        private static void Postfix(EventManager __instance, GeneralEventType __0, EventArgs __1, object __2)
        {
            if (!GameThread.IsCurrent) return;
            if (World.Signal.Count > 0) World.Signal.Raise(new NativeSignal(__0, __1, __2 ?? __instance));
            if (__0 == GeneralEventType.Undocking && World.Undocking.Count > 0)
                World.Undocking.Raise(World.DockedAirlock);
            if (__0 == GeneralEventType.ReDocked && World.Docked.Count > 0)
                World.Docked.Raise(World.DockedAirlock);
        }
    }
}
