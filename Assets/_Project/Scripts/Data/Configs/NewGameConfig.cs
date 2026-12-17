using UnityEngine;
using UnityEngine.Serialization;

// Конфиг NewGameConfig содержит настройки соответствующей игровой системы и используется связанными сервисами и экранными представлениями.
[CreateAssetMenu(fileName = "NewGameConfig", menuName = "StarFrontier/Configs/Game/New game")]
public class NewGameConfig : BaseConfig
{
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
    [Min(0)] public int RangerCreditReward;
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
    [Min(1)] public int TrainingDroneHull = 45;
    [Min(0)] public int TrainingDroneShield = 12;
    [Range(0.01f, 0.9f)] public float TrainingDefeatHullFraction = 0.1f;
    [Range(0.1f, 1f)] public float TrainingDamageFraction = 0.5f;
    [Min(1)] public int TrainingCreditTrophy = 100;

    [Range(0.01f, 0.99f)] public float OpeningHullFraction = 0.5f;

    [FormerlySerializedAs("CurrentFuel")]
    [Tooltip("Начальный запас топлива. Ограничивается ёмкостью установленного бака.")]
    [Min(0)] public int StartFuel = 100;
}
