using System;

namespace DuskersAPI
{
    public enum ChallengeLevel { Normal, Easy, Hard }

    /// <summary>Native difficulty settings in the modded profile. Apply before generation.</summary>
    public sealed class DifficultyPreset
    {
        public ChallengeLevel Scrap { get; set; }
        public ChallengeLevel UpgradeWear { get; set; }
        public SlimeDifficulty Slime { get; set; } = SlimeDifficulty.Normal;
        public bool Radiation { get; set; } = true;
        public bool Vents { get; set; } = true;
        public bool BlockingDrones { get; set; } = true;
        public bool ObstaclesInStartRoom { get; set; }
        public bool ObstaclesInOtherRooms { get; set; } = true;
        public bool EasyFirstGalaxy { get; set; }
        public bool AirlockWarnings { get; set; }
        public bool ResetEnemies { get; set; }
        public bool EnemyReticles { get; set; } = true;
        public bool AbnormalRevisits { get; set; }

        public static ContentRegistry<DifficultyPreset> Presets { get; } = new ContentRegistry<DifficultyPreset>();
        public static GameEvent<DifficultyPreset> Applied { get; } = new GameEvent<DifficultyPreset>("difficulty.applied");

        public static DifficultyPreset Current
        {
            get
            {
                if (!GameThread.IsCurrent || GameSaveFile.Instance == null) return null;
                return new DifficultyPreset
                {
                    Scrap = (ChallengeLevel)GameSaveFile.Get("DIFF_SCRAP", 0),
                    UpgradeWear = (ChallengeLevel)GameSaveFile.Get("DIFF_UPG", 0),
                    Slime = DifficultyOptions.SlimeDifficulty,
                    Radiation = GameSaveFile.Get("D_RAD", true),
                    Vents = GameSaveFile.Get("D_VENT", true),
                    BlockingDrones = GameSaveFile.Get("D_BLKDRONE", true),
                    ObstaclesInStartRoom = GameSaveFile.Get("D_BLKOBJ_F", false),
                    ObstaclesInOtherRooms = GameSaveFile.Get("D_BLKOBJ_O", true),
                    EasyFirstGalaxy = GameSaveFile.Get("DIFF_GLXY", false),
                    AirlockWarnings = GameSaveFile.Get("DIFF_W_AR", false),
                    ResetEnemies = GameSaveFile.Get("D_ENMYRST", false),
                    EnemyReticles = GameSaveFile.Get("D_ENMYREC", true),
                    AbnormalRevisits = GameSaveFile.Get("D_ABN_RVT", false)
                };
            }
        }

        public ActionResult Apply() => GameActions.Run("difficulty.apply", this, () =>
        {
            if (GameSaveFile.Instance == null || GlobalSettings.IsTutorial) return World.Blocked("No campaign settings.");
            if (!Enum.IsDefined(typeof(ChallengeLevel), Scrap) || !Enum.IsDefined(typeof(ChallengeLevel), UpgradeWear) ||
                !Enum.IsDefined(typeof(SlimeDifficulty), Slime)) return ActionResult.Reject("Unknown difficulty level.");
            GameSaveFile.BeginBatch();
            try
            {
                GameSaveFile.Save("DIFF_SCRAP", (int)Scrap);
                GameSaveFile.Save("DIFF_UPG", (int)UpgradeWear);
                if (DifficultyOptions.SlimeDifficulty != Slime)
                    HarmonyLib.AccessTools.PropertySetter(typeof(DifficultyOptions), "SlimeDifficulty")
                        .Invoke(null, new object[] { Slime });
                GameSaveFile.Save("D_RAD", Radiation);
                GameSaveFile.Save("D_VENT", Vents);
                GameSaveFile.Save("D_BLKDRONE", BlockingDrones);
                GameSaveFile.Save("D_BLKOBJ_F", ObstaclesInStartRoom);
                GameSaveFile.Save("D_BLKOBJ_O", ObstaclesInOtherRooms);
                GameSaveFile.Save("DIFF_GLXY", EasyFirstGalaxy);
                GameSaveFile.Save("DIFF_W_AR", AirlockWarnings);
                GameSaveFile.Save("D_ENMYRST", ResetEnemies);
                GameSaveFile.Save("D_ENMYREC", EnemyReticles);
                GameSaveFile.Save("D_ABN_RVT", AbnormalRevisits);
            }
            finally { GameSaveFile.EndBatch(); }
            Applied.Raise(Current);
            return ActionResult.Success;
        });
    }
}
