using UnityEngine;
using UnityEngine.Serialization;

// Конфиг NewGameConfig содержит настройки соответствующей игровой системы и используется связанными сервисами и экранными представлениями.
[CreateAssetMenu(fileName = "NewGameConfig", menuName = "StarFrontier/Configs/Game/New game")]
public class NewGameConfig : BaseConfig
{
    [System.Serializable]
    public struct OpeningStartRules
    {
        public int GalaxyLevel;
        public int UnlockedSectors;
        public int SystemCount;
        public int HullLevel;
        public int EngineLevel;
        public int TankLevel;
        public int Astralites;
        public int TradingResearchLevel;
        public int MissionResearchLevel;
        public int OtherResearchLevel;
        public int WeaponCount;
        public int ExtraCargoCount;
        public int BrokenEngineSpeedPercent;
        public bool EnemiesInFirstSector;
    }

    [System.Serializable]
    public struct OpeningCompletionRules
    {
        public int GalaxyLevel;
        public int UnlockedSectors;
        public int SystemCount;
        public bool PreserveInventory;
        public bool PreserveDurability;
        public bool PreserveFuel;
        public bool OneTimeReward;
        public bool RemoveRestrictions;
    }

    public OpeningStartRules ModeledStart;
    public OpeningCompletionRules ModeledCompletion;

    [System.Serializable]
    public struct OpeningEquipmentBalance
    {
        public string ItemName;
        public BaseConfig EquipmentAsset;
        public string GrantStage;
        [Min(0)] public int PriceCredits;
        [Min(0)] public int StartCount;
        [Min(0)] public int TutorialCompletionCount;
        [Min(0)] public int FullRepairCredits;
    }

    public OpeningEquipmentBalance[] OpeningEquipment = System.Array.Empty<OpeningEquipmentBalance>();
    public ModeledAssetParameter[] OpeningModelParameters = System.Array.Empty<ModeledAssetParameter>();


    [Tooltip("Звёздная система, в которой начинается новая игра.")]
    public StarSystemConfig StartSystem;
    [Tooltip("Стартовый корабль игрока. Используется при создании состояния новой игры.")]
    public AllyConfig StarterShipConfig;
    [Tooltip("Стартовая позиция корабля игрока в системе при создании новой игры.")]
    public Vector3 StartShipPosition = new Vector3(0f, -360f, -2f);
    [Tooltip("Количество кредитов у игрока при начале новой игры.")]
    public int StartCredit = 1000;
    [Tooltip("Количество алмазов у игрока при начале обычной новой игры.")]
    [Min(0)] public int StartDiamonds = 10;
    [Min(1)] public int ShipRecoveryDiamondCost = 5;
    [Header("Стартовый путь игрока")]
    public StarSystemConfig OpeningSystem;
    public AllyConfig RangerShipReward;
    public WeaponConfig RangerWeaponReward;
    public WeaponConfig E02WeaponReward;
    public WeaponConfig EffectiveE02WeaponReward => E02WeaponReward != null ? E02WeaponReward : RangerWeaponReward;
    [Min(0)] public int RangerCreditReward;
    public bool UseOpeningBalance;
    [Min(0)] public int RangerDiamondReward;
    [Min(0)] public int RangerAstraliteReward;
    [Min(0)] public int TutorialCompletionCredits;
    [Min(0)] public int TutorialCompletionDiamonds;
    [Min(0)] public int TutorialCompletionAstralites;
    [Min(1)] public int TutorialFoodPrice = 5;

    public int EffectiveRangerDiamondReward => UseOpeningBalance ? RangerDiamondReward : StartDiamonds;
    public PlanetConfig FirstDeliveryPlanet;
    public ItemConfig FirstDeliveryCargo;
    public DeliveryMissionTemplateConfig FirstDeliveryTemplate;
    public PlanetConfig TradeOrigin;
    public PlanetConfig TradeDestination;
    public RouteConfig TradeRoute;
    public ItemConfig TradeCommodity;
    public ReconMissionTemplateConfig TrainingReconTemplate;
    public WeaponConfig TrainingTrophyWeapon;
    public RouteConfig SecondSectorGateway;
    [Range(0.01f, 0.9f)] public float TrainingDefeatHullFraction = 0.1f;
    [Range(0.1f, 1f)] public float TrainingDamageFraction = 0.5f;
    [Min(1)] public int TrainingCreditTrophy = 100;

    [Range(0.01f, 1f)] public float OpeningHullFraction = 0.5f;

    [FormerlySerializedAs("CurrentFuel")]
    [Tooltip("Начальный запас топлива. Ограничивается ёмкостью установленного бака.")]
    [Min(0)] public int StartFuel = 100;
}
