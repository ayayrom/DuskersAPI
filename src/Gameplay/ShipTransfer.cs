using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DuskersAPI
{
    public sealed class TakeoverCheck
    {
        private static readonly Type flag = typeof(bool).MakeByRefType();
        private static readonly MethodInfo check = AccessTools.Method(typeof(DungeonManager), "CanCommandeer",
            new[] { flag, flag, flag, flag, flag });

        public DungeonInfo Ship { get; }
        public bool Explored { get; }
        public bool EnemiesCleared { get; }
        public bool RadiationContained { get; }
        public bool RadiationLimited { get; }
        public bool AirlocksClosed { get; }
        public bool Eligible => Reason == null;
        public string Reason { get; }
        public int ExcessScrap { get; }
        public int SlotChange { get; }

        internal TakeoverCheck(DungeonInfo target)
        {
            Ship = target;
            object[] values = { false, false, false, false, false };
            bool safe = (bool)check.Invoke(DungeonManager.Instance, values);
            Explored = (bool)values[0];
            EnemiesCleared = (bool)values[1];
            RadiationContained = (bool)values[2];
            RadiationLimited = (bool)values[3];
            AirlocksClosed = (bool)values[4];
            ExcessScrap = Math.Max(0, Cargo.Native.Scrap - target.ScrapMax);
            SlotChange = target.ShipUpgradeSlots - ShipSystems.Ship.ShipUpgradeSlots;
            if (GlobalSettings.gameMode == GameModeEnum.DailyChallenge) Reason = "Takeovers are disabled in daily challenges.";
            else if (!Derelicts.Target(target) || target.DungeonType == DungeonTypeEnum.Station ||
                target.Definition.Key == null || target.Definition.Key.suppressCommandeer)
                Reason = "This type of ship cannot be commandeered.";
            else if (target.IsQuarantined) Reason = "The ship is quarantined.";
            else if (!safe)
            {
                if (!Explored) Reason = "Explore every room.";
                else if (!EnemiesCleared) Reason = "Eliminate all threats.";
                else if (!RadiationContained) Reason = "Seal irradiated rooms.";
                else if (!RadiationLimited) Reason = "More than half the ship is irradiated.";
                else Reason = "Close all other airlocks.";
            }
        }
    }

    /// <summary>Snapshot of identifiers and counts, independent of the ship objects the native swap mutates.</summary>
    public sealed class ShipManifest
    {
        private readonly int[] amounts = new int[5];
        private readonly int[] drones;
        private readonly string[] cargo;
        private readonly string[] installed;
        public int ShipId { get; }
        public string Name { get; }
        public int[] DroneIds => (int[])drones.Clone();
        public string[] CargoKeys => (string[])cargo.Clone();
        public string[] InstalledKeys => (string[])installed.Clone();
        public int Stock(Supply resource) => amounts[(int)resource];

        internal ShipManifest()
        {
            var ship = ShipSystems.Ship;
            ShipId = ship.InternalId;
            Name = ship.Name;
            drones = Array.ConvertAll(Fleet.Members, d => d.InternalID);
            var spare = new List<string>();
            foreach (var item in Cargo.Items) if (item != null) spare.Add(item.GroupKey);
            cargo = spare.ToArray();
            installed = Array.ConvertAll(ShipSystems.Installed, item => item.GroupKey);
            for (int i = 0; i < amounts.Length; i++) amounts[i] = Cargo.Get((Supply)i);
        }
    }

    public sealed class TakeoverRequest : Cancellable
    {
        public TakeoverCheck Check { get; }
        public ShipManifest Current { get; } = new ShipManifest();
        internal TakeoverRequest(TakeoverCheck check) { Check = check; }
    }

    public sealed class ShipTransfer
    {
        public ShipManifest Before { get; }
        public ShipManifest After { get; }
        public ActionResult ModEquipment { get; }
        public int Change(Supply resource) => After.Stock(resource) - Before.Stock(resource);
        internal ShipTransfer(ShipManifest before, ActionResult equipment)
        {
            Before = before;
            After = new ShipManifest();
            ModEquipment = equipment;
        }
    }
}
