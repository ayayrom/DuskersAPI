using HarmonyLib;

namespace DuskersAPI
{
    internal static class GameHooks
    {
        internal static void Install(Harmony harmony)
        {
            Api.Install(harmony, "drones", typeof(SelectionPatch), typeof(DroneRoomPatch),
                typeof(DroneDeathPatch), typeof(DroneDamagePatch), typeof(ArrivalPatch));
            Api.Install(harmony, "navigation", typeof(DestinationPatch), typeof(EdgeCostPatch),
                typeof(CollisionPatch), typeof(RouteReplacementPatch));
            Api.Install(harmony, "rooms", typeof(RoomPatch));
            Api.Install(harmony, "doors", typeof(DoorEventPatch), typeof(DoorMotionPatch));
            Api.Install(harmony, "signals", typeof(SignalPatch));
            Api.Install(harmony, "cargo", typeof(CargoCapacityPatch), typeof(CargoSupplyPatch),
                typeof(CargoItemPatch), typeof(CollectPatch), typeof(FuelPatch));
            Api.Install(harmony, "mission-control", typeof(ExitCommandPatch), typeof(DeparturePatch),
                typeof(SummaryPatch), typeof(ReturnPatch), typeof(DefeatPatch), typeof(MissionMenuPatch));
            Api.Install(harmony, "equipment", typeof(EquipmentTravelPatch));
            Api.Install(harmony, "enemies", typeof(EnemyStartPatch), typeof(EnemyRoomPatch),
                typeof(SightPatch), typeof(LostSightPatch), typeof(BehaviorPatch), typeof(EnemyTargetPatch),
                typeof(EnemyDeathPatch), typeof(EnemyAttackPatch), typeof(ChargePatch), typeof(PatrolScanPatch));
            Api.Install(harmony, "vents", typeof(VentPatch));
            Api.Install(harmony, "loot", typeof(LootTransferPatch));
            Api.Install(harmony, "weapons", typeof(FlightPatch));
            Api.Install(harmony, "hazards", typeof(EnvironmentPatch), typeof(RadiationPatch),
                typeof(BreachPatch), typeof(SuctionPatch));
            Api.Install(harmony, "boards", typeof(ChooseEncounterPatch));
            Api.Install(harmony, "generation", typeof(GeneratorPatch), typeof(GenerationSettingsPatch), typeof(ScrapQuantityPatch));
            Api.Install(harmony, "travel", typeof(VisitPatch), typeof(JumpPatch), typeof(FleetRepairPatch));
            Api.Install(harmony, "devices", typeof(DevicePatch));
            Api.Install(harmony, "ship-systems", typeof(RecoveryRollPatch), typeof(CollectorPatch));
            Api.Install(harmony, "deployables", typeof(DropPatch), typeof(DeviceLinkPatch));
            Api.Install(harmony, "turrets", typeof(TurretAimPatch));
            Api.Install(harmony, "trading", typeof(StockPatch), typeof(TradePanelPatch));
            Api.Install(harmony, "progression", typeof(CampaignMapPatch), typeof(SurvivalPatch),
                typeof(ThreatPatch), typeof(DiscoveryPatch));
            Api.Install(harmony, "replays", typeof(GalaxyBuildPatch), typeof(GalaxySeedPatch),
                typeof(GalaxyLoadSeedPatch), typeof(SystemSeedPatch), typeof(StartLocationPatch));
            Api.Install(harmony, "maps", typeof(GalaxyLayoutPatch), typeof(MapViewPatch));
            Api.Install(harmony, "derelicts", typeof(DerelictChangesPatch), typeof(NurseryChangesPatch));
            Api.Install(harmony, "takeover", typeof(TakeoverReviewPatch), typeof(TakeoverButtonPatch), typeof(TakeoverCancelPatch));
            Api.Install(harmony, "stories", typeof(Journal), typeof(ReadLogPatch), typeof(HeaderPatch),
                typeof(ShipNamePatch), typeof(ManifestPatch), typeof(RandomManifestPatch));
            Api.Install(harmony, "training", typeof(TrainingPlanPatch), typeof(TrainingStartPatch), typeof(TrainingEndPatch));
            Api.Install(harmony, "guidance", typeof(ManualPatch), typeof(HintStartPatch), typeof(NoticePatch), typeof(AnswerPatch));
            Api.Install(harmony, "records", typeof(AchievementPatch));
            Api.Install(harmony, "console", typeof(SubmitPatch), typeof(CommandPatch), typeof(CommandResultPatch), typeof(PredictionPatch));
            Api.Install(harmony, "menus", typeof(OpenMenuPatch), typeof(BootPatch), typeof(BootEndPatch),
                typeof(ProgressPatch), typeof(LoadingTextPatch));
            Api.Install(harmony, "views", typeof(ViewPatch), typeof(VideoTimerPatch), typeof(SaveSignalPatch));
            Api.Install(harmony, "audio", typeof(InterferencePatch));
        }

        internal static void Started() => Screens.ObserveBoot(UnityEngine.Object.FindObjectOfType<BootScreen>());

        internal static void Load()
        {
            MissionControl.Load();
            Views.Load();
            foreach (var enemy in Enemies.All)
                if (enemy.IsCurrent) Enemies.Ready(enemy.Native);
            Enemies.LoadShip();
            Boards.Load();
            ShipGeneration.Finish();
            Deployment.Load();
        }
        internal static void Campaign(string id)
        {
            Journal.Dirty = true;
            Takeover.Clear();
            Travel.Abort();
            Fleet.Clear();
            Equipment.OnCampaign(id);
        }
        internal static void Stop()
        {
            Travel.Abort();
            Fleet.Clear();
            Equipment.Exit();
        }

        internal static void Update()
        {
            AssetScope.ExpireBursts();
            SoundTrack.Update();
            MicrophoneFaults.Update();
            Views.Update();
            SchematicLine.Update();
            ScreenMarker.Update();
            ScreenPanel.Update();
            Journal.Update();
            Controls.Update();
            Challenges.CheckDeadline();
            Travel.Update();
            Navigation.Update();
            Combat.Advance();
            if (World.IsLoaded && GlobalSettings.MissionStarted && !GlobalSettings.IsGamePaused &&
                !DungeonManager.Instance.IsExiting) Hazards.Advance(UnityEngine.Time.deltaTime);
            DoorTimers.Update();
            Equipment.Update();
            Boards.Update();
        }

        internal static void Unload()
        {
            Training.Current = null;
            Terminal.ClearSession();
            MicrophoneFaults.Clear();
            Views.Unload();
            MissionControl.Unload();
            Takeover.Unload();
            Boards.Unload();
            ShipGeneration.Reset();
            Enemies.Clear();
            Combat.Clear();
            Hazards.ClearTimers();
            DroneAbilities.Clear();
            Loot.bonuses.Clear();
            Equipment.Exit();
            DroneDeathPatch.Clear();
            Navigation.Clear();
            DoorTimers.Clear();
            DoorEventPatch.Clear();
        }
    }
}
