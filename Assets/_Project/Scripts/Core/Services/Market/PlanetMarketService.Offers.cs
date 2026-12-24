using System;
using System.Collections.Generic;
using System.Linq;

public sealed partial class PlanetMarketService
{
    private static int EquipmentOfferPrice(MarketEquipmentCatalogEntry rule)
    {
        int value = EquipmentBalancePrice.For(rule.Component != null ? (BaseConfig)rule.Component : rule.Weapon).Purchase;
        return value > 0 ? value : rule.NewPrice;
    }

    private static int HullOfferPrice(MarketHullCatalogEntry rule) =>
        rule.Hull.BalancePrice.Purchase > 0 ? rule.Hull.BalancePrice.Purchase : rule.NewPrice;

    internal bool TryDebugRefreshOffers(out string result)
    {
        if (_advancing || _committing || !Current(out var market, out var profile))
        {
            result = "Пристыкуйся к станции или сядь на планету с рынком.";
            return false;
        }

        var settings = profile.GetLevel(MarketLevel);
        if (settings == null)
        {
            result = "Для текущего уровня рынка не настроен ассортимент.";
            return false;
        }

        StartOfferBatch(market, profile, settings);
        AddMissingTutorialUpgradeOffers(market, profile);
        _events?.PublishSafely(new MarketStateChangedEvent(market.SystemId, market.PlanetId), _ => { });
        _events?.PublishSafely(new SaveNeedEvent("debug_refresh_market_offers"), _ => { });
        result = $"Ассортимент рынка обновлён. Корпуса: {market.Hulls.Count}, оружие и модули: {market.Equipment.Count}.";
        return true;
    }

    private void StartOfferBatch(MarketRuntimeData market, MarketProfileConfig profile, MarketGalaxyLevelSettings settings)
    {
        market.EquipmentPendingSeconds = 0;
        market.OfferRefreshRemainder = 0;
        market.OfferRefreshSequence++;
        RefreshOffers(market, profile, settings, market.ElapsedSeconds);
        _equipmentDeadlines.Remove(market);
    }

    private void AddMissingTutorialUpgradeOffers(MarketRuntimeData market, MarketProfileConfig profile)
    {
        var path = StartingPath;
        if (path?.IsShoppingForUpgrade != true) return;
        var offered = new HashSet<string>();
        foreach (var listing in market.Equipment)
            if (listing?.Allied == true && listing.ExpiresAtSeconds > market.ElapsedSeconds &&
                listing.Equipment != null && path.CanBuyTutorialUpgrade(EquipmentPrice(listing.Equipment, true)) &&
                path.IsActualUpgrade(listing.Equipment) && CanCarryEquipment(listing.Equipment))
                offered.Add(listing.Equipment.EquipmentConfigId);
        if (offered.Count >= 3) return;
        var rules = profile.GetLevel(MarketLevel)?.Equipment;
        if (rules == null) return;
        foreach (var rule in rules.Where(rule => rule?.Allied == true && rule.Weapon != null && ValidEquipmentRule(rule, MarketLevel))
            .OrderBy(EquipmentOfferPrice).ThenBy(rule => rule.EquipmentId, StringComparer.Ordinal))
        {
            if (offered.Contains(rule.EquipmentId) || !path.CanBuyTutorialUpgrade(EquipmentOfferPrice(rule))) continue;
            string id = OfferId(market, "starting_upgrade_" + rule.EquipmentId, 0);
            if (market.Equipment.Any(listing => listing?.Equipment?.InstanceId == id) ||
                Ship?.CargoEquipment?.Exists(item => item?.InstanceId == id) == true ||
                Ship?.InstalledComponents?.Exists(item => item?.InstanceId == id) == true ||
                Ship?.InstalledWeapons?.Exists(item => item?.InstanceId == id) == true) continue;

            SystemNpcWeaponRuntimeState item = CreateMarketEquipment(rule, id);
            if (!path.IsActualUpgrade(item) || !CanCarryEquipment(item)) continue;
            market.Equipment.Add(new MarketEquipmentListing
            {
                Equipment = item, Allied = true, NewPrice = EquipmentOfferPrice(rule),
                ExpiresAtSeconds = NextOfferExpiry(market, profile)
            });
            market.Revision++;
            _equipmentDeadlines.Remove(market);
            if (offered.Add(rule.EquipmentId) && offered.Count >= 3) break;
        }
    }

    private static double NextOfferExpiry(MarketRuntimeData market, MarketProfileConfig profile) =>
        market.ElapsedSeconds + Math.Max(0, Math.Max(1, profile.OfferRefreshIntervalSeconds) -
            market.OfferRefreshRemainder - market.EquipmentPendingSeconds);

    private static void RefreshOffers(MarketRuntimeData market, MarketProfileConfig profile,
        MarketGalaxyLevelSettings settings, double refreshAt) =>
        RefreshOffers(market, profile.Id, settings, refreshAt, Math.Max(1, profile.OfferRefreshIntervalSeconds));

    private static void RefreshOffers(MarketRuntimeData market, string profileId,
        MarketGalaxyLevelSettings settings, double refreshAt, int period)
    {
        // Only stock on sale is replaced. Purchased items and personal warehouses remain independent.
        market.Equipment.Clear();
        market.Hulls.Clear();
        market.OffersInitialized = true;
        market.Revision++;
        if (settings == null) return;

        var random = new System.Random(ShipEquipmentConfig.StableSeed(
            profileId + "|" + market.SystemId + "|" + market.PlanetId + "|" + market.OfferRefreshSequence));
        double expiry = refreshAt + period;
        var hulls = (settings.Hulls ?? new List<MarketHullRule>())
            .Where(rule => ValidHullRule(rule, settings.GalaxyLevel) && rule.Weight > 0).ToList();
        var weapons = (settings.Equipment ?? new List<MarketEquipmentRule>())
            .Where(rule => ValidEquipmentRule(rule, settings.GalaxyLevel) && rule.Allied &&
                rule.Component == null && rule.Weapon != null && rule.Weight > 0).ToList();
        var components = (settings.Equipment ?? new List<MarketEquipmentRule>())
            .Where(rule => ValidEquipmentRule(rule, settings.GalaxyLevel) && rule.Allied &&
                rule.Component != null && rule.Weight > 0).ToList();

        for (int i = 0; i < Math.Max(0, settings.HullOfferCount) && hulls.Count > 0; i++)
        {
            var rule = PickWeighted(hulls, random, candidate => candidate.Weight);
            string id = OfferId(market, "hull", i);
            market.Hulls.Add(new MarketHullListing
            {
                Hull = rule.Hull.CreateRuntimeState(id), NewPrice = HullOfferPrice(rule), ExpiresAtSeconds = expiry
            });
        }
        AddEquipmentOffers(market, weapons, Math.Max(0, settings.WeaponOfferCount), "weapon", random, expiry);
        AddEquipmentOffers(market, components, Math.Max(0, settings.EquipmentOfferCount), "equipment", random, expiry);
    }

    // Sampling with replacement: every listing is a separate item with its own rolled statistics.
    private static void AddEquipmentOffers(MarketRuntimeData market, List<MarketEquipmentRule> pool,
        int count, string group, System.Random random, double expiry)
    {
        for (int i = 0; i < count && pool.Count > 0; i++)
        {
            var rule = PickWeighted(pool, random, candidate => candidate.Weight);
            string id = OfferId(market, group, i);
            var item = CreateMarketEquipment(rule, id);
            market.Equipment.Add(new MarketEquipmentListing
            {
                Equipment = item, NewPrice = EquipmentOfferPrice(rule), Allied = true, ExpiresAtSeconds = expiry
            });
        }
    }

    private static SystemNpcWeaponRuntimeState CreateMarketEquipment(MarketEquipmentRule rule, string id)
    {
        if (rule.Component != null) return SystemNpcWeaponRuntimeState.NewComponent(rule.Component, id);
        return new SystemNpcWeaponRuntimeState
        {
            InstanceId = id, WeaponConfigId = rule.Weapon.Id,
            RolledStats = rule.Weapon.RollRuntimeStats(ShipEquipmentConfig.StableSeed(id)), SlotIndex = -1,
            CurrentDurability = rule.Weapon.MaximumDurability, MaximumDurability = rule.Weapon.MaximumDurability
        };
    }

    private static string OfferId(MarketRuntimeData market, string group, int index) =>
        "market:" + market.SystemId + ":" + market.PlanetId + ":batch:" + market.OfferRefreshSequence + ":" + group + ":" + index;

    private static T PickWeighted<T>(List<T> items, System.Random random, Func<T, int> weight)
    {
        long total = 0;
        foreach (var item in items) total += Math.Max(0, weight(item));
        long roll = (long)(random.NextDouble() * total);
        foreach (var item in items)
        {
            roll -= Math.Max(0, weight(item));
            if (roll < 0) return item;
        }
        return items[items.Count - 1];
    }
}
