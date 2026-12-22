using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    /// <summary>Detached from Unity. Suitable for reading after a scene change.</summary>
    public sealed class MissionSummary
    {
        public string MissionId { get; }
        public string CampaignId { get; }
        public string Scene { get; }
        public string ShipName { get; }
        public int ShipId { get; }
        public MissionOutcome Outcome { get; }
        public string Reason { get; }
        public float Seconds { get; }
        public int[] StrandedDroneIds { get; }
        public string[] AbandonedEquipment { get; }
        public string[] Changes { get; }
        public int ScrapCollected { get; }
        public int PropulsionCollected { get; }
        public int JumpCollected { get; }
        public int CargoChange { get; }
        private readonly int[] deltas;

        public int Change(Supply resource) => deltas[(int)resource];

        internal MissionSummary(MissionRecord record, MissionOutcome outcome, string reason)
        {
            MissionId = record.Id;
            CampaignId = record.CampaignId;
            Scene = record.Scene;
            ShipName = record.ShipName;
            ShipId = record.ShipId;
            Outcome = outcome;
            Reason = reason;
            Seconds = record.Seconds;
            StrandedDroneIds = record.Stranded.ToArray();
            AbandonedEquipment = record.Abandoned.ToArray();
            Changes = record.Changes.ToArray();
            ScrapCollected = record.Scrap;
            PropulsionCollected = record.Propulsion;
            JumpCollected = record.Jump;
            CargoChange = record.CargoDelta;
            deltas = (int[])record.Deltas.Clone();
        }
    }

    internal sealed class MissionRecord
    {
        internal readonly string Id = Mission.Id, CampaignId = Campaign.Id, Scene = MissionControl.Scene;
        internal readonly int ShipId;
        internal readonly int[] Participants;
        internal readonly StarSystemInfo System;
        internal readonly string ShipName;
        internal bool Finished;
        internal float Seconds;
        internal readonly List<int> Stranded = new List<int>();
        internal readonly List<string> Abandoned = new List<string>(), Changes = new List<string>();
        internal int Scrap, Propulsion, Jump, CargoDelta;
        internal readonly int[] Deltas = new int[5];
        private readonly int[] starting = new int[5];
        private readonly int cargoCount;
        private readonly int initialScrap, initialPropulsion, initialJump;
        private bool departing;

        internal MissionRecord()
        {
            var ship = GlobalSettings.GameState?.ThePlayer?.CurrentDockedDungeon;
            System = ship?.Parent;
            Participants = Array.ConvertAll(World.Drones, d => d.PersistentId);
            ShipId = ship?.InternalId ?? -1;
            ShipName = ship?.Name ?? "";
            var inventory = Cargo.Native;
            if (inventory == null) return;
            cargoCount = inventory.InventoryCount;
            initialScrap = GameSaveFile.Get("ST_CUR_SCRAP_COL", 0);
            initialPropulsion = GameSaveFile.Get("ST_CUR_PFUEL_COL", 0);
            initialJump = GameSaveFile.Get("ST_CUR_JFUEL_COL", 0);
            for (int i = 0; i < starting.Length; i++) starting[i] = Cargo.Read(inventory, (Supply)i);
        }

        internal void Depart(List<Drone> transported, List<ShipUpgradeInGameObject> equipment, List<Drone> collected)
        {
            if (departing || !World.IsLoaded) return;
            Stranded.Clear();
            Abandoned.Clear();
            var manager = DungeonManager.Instance;
            foreach (var drone in DroneManager.Instance.dronesList)
            {
                if (drone == null || drone.CurrentRoom == manager.BoardingVessel || GlobalSettings.CommandeeringShip ||
                    transported?.Contains(drone) == true || collected?.Contains(drone) == true) continue;
                Stranded.Add(drone.InternalID);
                if (drone.Upgrades == null) continue;
                foreach (var upgrade in drone.Upgrades)
                    if (upgrade != null) Abandoned.Add(upgrade.Name);
            }
            if (manager.ShipUpgrades == null || GlobalSettings.CommandeeringShip) return;
            foreach (var item in manager.ShipUpgrades)
                if (item != null && item.ThisUpgrade != null && item.roomLocation != manager.BoardingVessel &&
                    equipment?.Contains(item) != true) Abandoned.Add(item.ThisUpgrade.Name);
        }

        internal MissionSummary Snapshot(MissionOutcome outcome = MissionOutcome.Active, string reason = "")
        {
            if (World.IsLoaded)
            {
                if (!departing) Depart(null, null, null);
                Seconds = MissionControl.Seconds;
                var inventory = Cargo.Native;
                if (inventory != null)
                {
                    Scrap = GameSaveFile.Get("ST_CUR_SCRAP_COL", 0) - initialScrap;
                    Propulsion = GameSaveFile.Get("ST_CUR_PFUEL_COL", 0) - initialPropulsion;
                    Jump = GameSaveFile.Get("ST_CUR_JFUEL_COL", 0) - initialJump;
                    CargoDelta = inventory.InventoryCount - cargoCount;
                    for (int i = 0; i < starting.Length; i++)
                        Deltas[i] = Cargo.Read(inventory, (Supply)i) - starting[i];
                }
            }
            return new MissionSummary(this, outcome, reason);
        }

        internal void LockDeparture() { departing = true; }
    }
}
