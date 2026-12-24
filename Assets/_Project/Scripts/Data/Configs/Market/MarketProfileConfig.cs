using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class MarketGalaxyLevelSettings
{
    [InspectorName("Уровень рынка"), Min(1)] public int GalaxyLevel = 1;
    [Min(0.01f)] public float IntervalSeconds = 60;
    [Min(0)] public int HullOfferCount;
    [Min(0)] public int WeaponOfferCount;
    [Min(0)] public int EquipmentOfferCount;
    public List<MarketItemEntry> Items = new List<MarketItemEntry>();
    public List<MarketEquipmentRule> Equipment = new List<MarketEquipmentRule>();
    public List<MarketHullRule> Hulls = new List<MarketHullRule>();
}

[Serializable]
public sealed class MarketEquipmentRule : MarketEquipmentCatalogEntry
{
    [Min(0)] public int Weight = 100;
}

[Serializable]
public sealed class MarketHullRule : MarketHullCatalogEntry
{
    [Min(0)] public int Weight = 100;
}

[CreateAssetMenu(fileName = "MarketProfile", menuName = "StarFrontier/Configs/Market/MarketProfile")]
public class MarketProfileConfig : BaseConfig
{
    [Serializable]
    public struct ModeledCommodity
    {
        public int MarketLevel;
        public ItemConfig Item;
        public int BasePrice;
        public int MaximumPrice;
        public int Quantity;
        public int StockChange;
        public int MaximumStock;
        public bool HasItemAssumptions;
        public int UnlockLevel;
        public float Scale;
        public int Mass;
        public bool Legal;
    }

    public ModeledCommodity[] ModeledCommodities = Array.Empty<ModeledCommodity>();

    [Tooltip("Период полной замены непроданных корпусов, оружия и оборудования.")]
    [Min(1)] public int OfferRefreshIntervalSeconds = 300;
    public List<MarketGalaxyLevelSettings> GalaxyLevels = new List<MarketGalaxyLevelSettings>();

    // Highest configured level <= current; sparse tables intentionally inherit the previous tier.
    public MarketGalaxyLevelSettings GetLevel(int level) => FindLevel(GalaxyLevels, level);

    private static MarketGalaxyLevelSettings FindLevel(List<MarketGalaxyLevelSettings> levels, int level)
    {
        MarketGalaxyLevelSettings found = null;
        int requested = Math.Max(1, level);
        if (levels != null)
            for (int i = 0; i < levels.Count; i++)
            {
                var row = levels[i];
                if (row != null && row.GalaxyLevel <= requested && (found == null || row.GalaxyLevel > found.GalaxyLevel)) found = row;
            }
        return found;
    }
}
