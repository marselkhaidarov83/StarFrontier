using System.Collections.Generic;
using UnityEngine;

// Конфиг описывает состав галактики: какие сектора входят в игру.
// Используется при создании состояния новой игры, построении карты галактики,
// маршрутов и списка систем.
[CreateAssetMenu(fileName = "GalaxyConfig", menuName = "StarFrontier/Configs/Galaxy/Galaxy")]
public class GalaxyConfig : BaseConfig
{
    [System.Serializable]
    public struct EconomyRules
    {
        public float SaleFraction;
        public float RepairFraction;
        public int FuelPriceCredits;
        public float AmmoPriceCreditsPerCharge;
        public int AstralitesPerLiberation;
        public float OfflineCapHours;
        public float ScienceReductionPerUnit;
        public float MaxScienceReduction;
        public float MarketFeeFraction;
        public int MinutesPerAccelerationDiamond;
        public bool NpcWearEnabled;
        public bool EnemiesInFirstSector;
        public float SoloCollectionShare;
        public float DefenseCollectionShare;
        public float LiberationCollectionShare;
    }

    public EconomyRules ModeledEconomyRules;

    [System.Serializable]
    public struct WearBalanceRule
    {
        public string EquipmentType;
        public string Unit;
        public string Trigger;
        public bool HasBaseResource;
        [Min(0)] public float BaseResource;
    }

    [System.Serializable]
    public struct LootBalanceRule
    {
        public string Rule;
        public float[] Values;
    }

    [System.Serializable]
    public struct ScienceBalanceLevel
    {
        [Range(1, 10)] public int GalaxyLevel;
        [Min(0)] public float PowerProxy;
        [Range(0, 1)] public float DurationReduction;
    }

    [Tooltip(
        "Список секторов галактики. " +
        "Используется при создании состояния галактики, построении карты, маршрутов и поиске систем по их коду.")]
    public List<SectorConfig> Sectors = new();
    public ModeledAssetParameter[] PopulationModelParameters = System.Array.Empty<ModeledAssetParameter>();
    public ModeledAssetParameter[] EconomyModelParameters = System.Array.Empty<ModeledAssetParameter>();
    public WearBalanceRule[] ModeledWearRules = System.Array.Empty<WearBalanceRule>();
    public float[] ModeledWearResourceByLevel = System.Array.Empty<float>();
    public LootBalanceRule[] ModeledLootRules = System.Array.Empty<LootBalanceRule>();
    public ScienceBalanceLevel[] ModeledScienceByGalaxyLevel = System.Array.Empty<ScienceBalanceLevel>();

}
