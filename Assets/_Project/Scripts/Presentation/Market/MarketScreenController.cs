using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MarketScreenController : CustomMonoBehaviour
{
    // Existing scene bindings remain valid; the legacy list is retired by the shared view.
    [SerializeField] private GameObject marketScreenRoot;
    [SerializeField] private TMP_Text cargoText;
    [SerializeField] private Transform itemsContent;
    [SerializeField] private MarketItemRowView marketItemRowPrefab;
    [SerializeField] private Button backButton;
    [SerializeField] private MarketVisualCatalog2A marketVisuals;
    private IPlanetMarketService _market;
    private int _purchaseQuantity = 1, _saleQuantity = 1, _purchaseMaximum, _saleMaximum;
    private IGameSessionService _session;
    private IConfigService _config;
    private StartingPathService _startingPath;
    private SimpleEventBus _events;
    private MarketPanelView2A _view;
    private bool _initialized, _subscribed, _busy, _dirty, _warehouse;
    private bool? _warehouseBeforeHull;
    private bool _tutorialMarketActive, _tutorialQuantityChosen;
    private bool _tutorialSaleActive;
    private MarketKindFilter2A _kind = MarketKindFilter2A.All;
    private string _category = "all", _leftKey, _rightKey, _location;
    private GameRuntimeState _boundState;
    private MarketRuntimeData _boundMarket;
    private long _revision;
    private readonly List<MarketCardData2A> _offers = new List<MarketCardData2A>(), _owned = new List<MarketCardData2A>();
    private readonly List<MarketCardData2A> _left = new List<MarketCardData2A>(), _right = new List<MarketCardData2A>();
    private readonly List<KeyValuePair<string, string>> _categories = new List<KeyValuePair<string, string>>();
    private readonly List<WeaponType> _alliedWeaponTypes = new List<WeaponType>();
    private readonly HashSet<string> _seen = new HashSet<string>();
    private bool Visible => _initialized && isActiveAndEnabled && _view != null && _view.IsReady;
    public void Initialize()
    {
        if (_initialized) return;
        var registry = Bootstrapper.Instance.ServiceRegistry;
        _market = registry.Get<IPlanetMarketService>(); _session = registry.Get<IGameSessionService>();
        _config = registry.Get<IConfigService>(); _events = registry.Get<SimpleEventBus>();
        _startingPath = registry.Get<StartingPathService>();
        MarketScreenRules2A.CollectAlliedWeaponTypes(_config.EquipmentCatalog, _alliedWeaponTypes);
        TMP_Text template = cargoText != null ? cargoText : GetComponentInChildren<TMP_Text>(true);
        if (template == null && marketItemRowPrefab != null) template = marketItemRowPrefab.GetComponentInChildren<TMP_Text>(true);
        if (template == null && transform.parent != null) template = transform.parent.GetComponentInChildren<TMP_Text>(true);
        _view = GetComponent<MarketPanelView2A>() ?? gameObject.AddComponent<MarketPanelView2A>();
        _view.Build(template, SelectKind,
            category => { _category = category; Refresh(); RememberTutorialPurchaseSelection(); _view.ResetScrolls(); },
            warehouse => { _warehouseBeforeHull = null; SetStorage(warehouse); Refresh(); _view.ResetScrolls(); },
            SelectOffer, SelectOwnedItem,
            () => Execute(true), () => Execute(false), Transfer, ChangePurchaseQuantity, MaxPurchaseQuantity, ChangeSaleQuantity, MaxSaleQuantity, MinPurchaseQuantity, MinSaleQuantity);
        _initialized = true; Subscribe(); RequestRefresh();
    }
    private void OnEnable() { if (_initialized) { Subscribe(); RequestRefresh(); } }
    private void OnDisable() { Unsubscribe(); _boundState = null; _boundMarket = null; _tutorialMarketActive = _tutorialSaleActive = false; }
    private void OnDestroy() { _initialized = false; Unsubscribe(); }
    private void Subscribe()
    {
        if (_subscribed || !Visible || _events == null) return;
        _events.Subscribe<MarketEnteredEvent>(Entered); _events.Subscribe<MarketStateChangedEvent>(Changed);
        _events.Subscribe<CargoChangedEvent>(CargoChanged); _events.Subscribe<CreditsChangedEvent>(CreditsChanged);
        _events.Subscribe<ActiveShipChangedEvent>(ShipChanged); _subscribed = true;
    }
    private void Unsubscribe()
    {
        if (!_subscribed || _events == null) return;
        _events.Unsubscribe<MarketEnteredEvent>(Entered); _events.Unsubscribe<MarketStateChangedEvent>(Changed);
        _events.Unsubscribe<CargoChangedEvent>(CargoChanged); _events.Unsubscribe<CreditsChangedEvent>(CreditsChanged);
        _events.Unsubscribe<ActiveShipChangedEvent>(ShipChanged); _subscribed = false;
    }
    private void Entered(MarketEnteredEvent evt) => RequestRefresh();
    private void CargoChanged(CargoChangedEvent evt) => RequestRefresh();
    private void CreditsChanged(CreditsChangedEvent evt) => RequestRefresh();
    private void ShipChanged(ActiveShipChangedEvent evt) => RequestRefresh();
    private void Changed(MarketStateChangedEvent evt)
    {
        if (_boundMarket != null && evt.SystemId == _boundMarket.SystemId && evt.PlanetId == _boundMarket.PlanetId) RequestRefresh();
    }
    private void RequestRefresh() { if (!_busy && Visible) _dirty = true; }
    private bool _guideUpgrade;
    private bool ShouldGuideUpgrade => _startingPath?.GuideUpgradeMarket == true;
    private void LateUpdate()
    {
        if (_initialized && Visible && !_busy && (_dirty || _guideUpgrade != ShouldGuideUpgrade))
            Refresh();
    }

    private void SelectKind(MarketKindFilter2A kind)
    {
        _kind = kind;
        _category = "all";
        UseHullStorageDefault(kind == MarketKindFilter2A.Hulls ||
            (kind == MarketKindFilter2A.All && Find(_left, _leftKey)?.Hull == true));
        _startingPath?.ObserveTutorialGoodsFilter(kind == MarketKindFilter2A.Goods);
        Refresh();
        RememberTutorialPurchaseSelection();
        _view.ResetCategoryScroll();
        _view.ResetScrolls();
    }

    private void SetStorage(bool warehouse)
    {
        _warehouse = warehouse;
        _saleQuantity = 1;
        _rightKey = null;
    }

    private void UseHullStorageDefault(bool hull)
    {
        if (hull)
        {
            _warehouseBeforeHull ??= _warehouse;
            if (!_warehouse) SetStorage(true);
        }
        else if (_warehouseBeforeHull is bool previous)
        {
            _warehouseBeforeHull = null;
            if (_warehouse != previous) SetStorage(previous);
        }
    }

    public void Refresh()
    {
        if (!Visible || _busy) return;
        _dirty = false;
        bool tutorialMarket = _startingPath?.ShouldHighlightTutorialMarket == true;
        bool tutorialSale = _startingPath?.ShouldGuideTradeSale == true;
        var state = _session.State; var player = state?.Player;
        string location = player == null ? "" : player.CurrentSystemId + "|" + player.CurrentPlanetId + "|" + player.CurrentStationId;
        bool newContext = _location != location || !ReferenceEquals(_boundState, state);
        if (newContext)
        {
            _purchaseQuantity = 1;
            _leftKey = null;
            _warehouseBeforeHull = null;
            SetStorage(false);
            UseHullStorageDefault(_kind == MarketKindFilter2A.Hulls);
            _location = location;
        }
        bool restoreSale = tutorialSale && (!_tutorialSaleActive || newContext);
        if (restoreSale)
        {
            _kind = MarketKindFilter2A.Goods;
            _category = "all";
            _warehouseBeforeHull = null;
            SetStorage(false);
        }
        _tutorialSaleActive = tutorialSale;
        bool restoreTutorial = tutorialMarket && (!_tutorialMarketActive || newContext);
        if (restoreTutorial)
        {
            _kind = _startingPath.ShouldRestoreTutorialGoodsFilter ? MarketKindFilter2A.Goods : MarketKindFilter2A.All;
            _category = "all";
            UseHullStorageDefault(false);
            _leftKey = null;
            _purchaseQuantity = 1;
            _tutorialQuantityChosen = false;
        }
        _tutorialMarketActive = tutorialMarket;
        _boundState = state; _boundMarket = _market.CurrentMarket;
        bool station = !string.IsNullOrEmpty(player?.CurrentStationId);
        var stationConfig = StationLocationRules.GetDockedStation(
            player, _config.GetStarSystemConfigById(player?.CurrentSystemId));
        var planet = !station ? _config.GetPlanetConfigById(player?.CurrentPlanetId) : null;
        var illustration = stationConfig?.MarketIllustration ?? planet?.PlanetTypeConfig?.MarketIllustration ??
            marketVisuals?.Get(planet, stationConfig);
        _view.SetHeader(illustration);
        _guideUpgrade = ShouldGuideUpgrade;
        BuildOffers(); BuildOwned(); BuildCategories();
        _left.Clear(); _right.Clear();
        foreach (var item in _offers) if (item.Matches(_kind, _category)) _left.Add(item);
        foreach (var item in _owned) if (item.Matches(_kind, _category)) _right.Add(item);
        if (restoreTutorial && _startingPath.ShouldRestoreTutorialFoodSelection)
        {
            _leftKey = _left.Find(item => item.Id == _startingPath.TutorialCommodityId)?.Key;
            int savedQuantity = _startingPath.TutorialMarketPurchaseQuantity;
            _tutorialQuantityChosen = savedQuantity > 0;
            _purchaseQuantity = Math.Max(1, savedQuantity);
        }
        if (restoreSale && _startingPath.TutorialTradeSaleQuantity > 0)
        {
            _rightKey = _right.Find(item => item.Id == _startingPath.TutorialCommodityId)?.Key;
            _saleQuantity = _startingPath.TutorialTradeSaleQuantity;
        }
        if (Find(_left, _leftKey) == null) _leftKey = null;
        if (Find(_right, _rightKey) == null) _rightKey = null;
        _view.SetFilters(_kind, _categories, _category, _warehouse, station);
        _view.SetCards(_left, _right, _leftKey, _rightKey);
        var buy = Find(_left, _leftKey); var sell = Find(_right, _rightKey);
        _purchaseMaximum = buy == null ? 0 : buy.Equipment ? 1 : _market.GetMaximumTradeQuantity(buy.Id, true, _warehouse);
        // The right selector serves both sale and storage transfer; it must not depend on market demand or wallet headroom.
        _saleMaximum = sell == null ? 0 : sell.Equipment ? 1 : Math.Max(0, sell.TradeableQuantity >= 0 ? sell.TradeableQuantity : sell.Quantity);
        if (tutorialSale && !_warehouse && sell?.Id == _startingPath.TutorialCommodityId)
            _saleMaximum = Math.Min(_saleMaximum, _startingPath.TutorialTradeLotSize);
        _purchaseQuantity = buy != null && (buy.Equipment || buy.Component) ? 1 : ClampQuantity(_purchaseQuantity, _purchaseMaximum);
        _saleQuantity = sell != null && sell.Equipment ? 1 : ClampQuantity(_saleQuantity, _saleMaximum);
        int quotedPurchaseQuantity = Math.Max(1, _purchaseQuantity);
        long totalPrice = buy == null ? 0 : buy.Equipment ? buy.Price : _market.GetTotalPrice(buy.Id, quotedPurchaseQuantity, true);
        long salePrice = sell == null ? 0 : sell.Equipment ? sell.Price : _market.GetTotalPrice(sell.Id, _saleQuantity, false);
        bool canBuy = buy != null && buy.Quantity > 0 && (buy.Hull ? _market.CanTradeHull(buy.Id, true, _warehouse) : buy.Equipment ? _market.CanTradeEquipment(buy.Id, true, _warehouse) : _market.CanTrade(buy.Id, _purchaseQuantity, true, _warehouse));
        bool canSell = sell != null && (sell.Hull ? _market.CanTradeHull(sell.Id, false, _warehouse) : sell.Equipment ? _market.CanTradeEquipment(sell.Id, false, _warehouse) : _market.CanTrade(sell.Id, _saleQuantity, false, _warehouse));
        bool canTransfer = sell != null && !sell.Hull && !sell.Locked &&
            _market.CanTransfer(sell.Id, sell.Equipment, !_warehouse, sell.Equipment ? 1 : _saleQuantity);
        string buyInfo = buy == null ? "Выберите товар на рынке" : "";
        string sellInfo = sell?.Locked == true ? "Миссионный груз" : "";
        string purchaseBlockReason = null;
        if (buy != null && buy.Quantity < quotedPurchaseQuantity)
            purchaseBlockReason = "Товар закончился на рынке";
        else if (!canBuy && player != null && buy != null && totalPrice > 0)
        {
            if (player.Credits < totalPrice)
                purchaseBlockReason = "Недостаточно кредитов";
            else if (!_warehouse && !buy.Hull && _market.IsPurchaseBlockedByCargo(buy.Id, quotedPurchaseQuantity, buy.Equipment))
                purchaseBlockReason = "Недостаточно места в трюме";
        }
        _view.SetPurchase(buy != null && !buy.Equipment && !buy.Component, _purchaseQuantity, _purchaseMaximum, totalPrice, purchaseBlockReason);
        _view.SetSale(sell != null && !sell.Equipment, _saleQuantity, _saleMaximum, salePrice);
        bool tutorialFoodSelected = tutorialMarket && buy?.Id == _startingPath.TutorialCommodityId;
        bool choosingTutorialQuantity = tutorialFoodSelected && !_tutorialQuantityChosen && _purchaseMaximum > 1;
        bool mayBuy = !tutorialFoodSelected || (_kind == MarketKindFilter2A.Goods && !choosingTutorialQuantity);
        _view.SetActions(buyInfo, sellInfo, canBuy && mayBuy, canSell, canTransfer);
        _view.ShowUpgradeCaption(_guideUpgrade && _kind == MarketKindFilter2A.Weapons);
        if (_guideUpgrade)
            _view.RefreshUpgradeFilter(_kind);
        else if (tutorialSale)
            _view.RefreshTutorialSale(_kind, _startingPath.TutorialCommodityId, _right, sell?.Id, _warehouse,
                _category != "all");
        else
            _view.RefreshTutorialPurchase(tutorialMarket, _kind, tutorialMarket ? _startingPath.TutorialCommodityId : null,
                _left, buy?.Id, choosingTutorialQuantity);
        _revision = _boundMarket?.Revision ?? -1;
    }
    private static bool IsVisibleMarketGoods(ItemConfig item) =>
        item != null && item.ItemCategory != ItemCategory.Fuel &&
        !LocationServicePrices.IsServiceItem(item.Id);

    private void BuildOffers()
    {
        _offers.Clear(); if (_boundMarket == null) return;
        foreach (var entry in _market.GetItems())
            if (IsVisibleMarketGoods(entry?.ItemConfig)) _offers.Add(Goods(entry.ItemConfig, entry.Quantity, true));
        if (_tutorialMarketActive)
        {
            int foodIndex = _offers.FindIndex(item => item.Id == _startingPath.TutorialCommodityId);
            if (foodIndex > 0)
            {
                var food = _offers[foodIndex];
                _offers.RemoveAt(foodIndex);
                _offers.Insert(0, food);
            }
        }
        int upgradeIndex = _offers.Count;
        bool guideWeapons = _guideUpgrade && _kind == MarketKindFilter2A.Weapons;
        foreach (var listing in _boundMarket.Equipment)
        {
            if (listing?.Equipment == null || !listing.Allied || listing.ExpiresAtSeconds <= _boundMarket.ElapsedSeconds)
                continue;
            var card = Equipment(listing.Equipment, true);
            if (guideWeapons && _startingPath.IsActualUpgrade(listing.Equipment) &&
                _market.CanTradeEquipment(card.Id, true, _warehouse))
                _offers.Insert(upgradeIndex++, card);
            else
                _offers.Add(card);
        }
        foreach (var listing in _boundMarket.Hulls)
            if (listing?.Hull != null && listing.ExpiresAtSeconds > _boundMarket.ElapsedSeconds) _offers.Add(Hull(listing.Hull, true));
    }
    private void BuildOwned()
    {
        _owned.Clear(); if (_boundMarket == null) return;
        var ship = _session.State?.Player?.GetActiveShip();
        var cargo = _warehouse ? _boundMarket.PersonalStorage : ship?.Cargo;
        var equipment = _warehouse ? _boundMarket.PersonalEquipment : ship?.CargoEquipment;
        _seen.Clear();
        if (cargo?.entries != null)
            foreach (var entry in cargo.entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.ItemId) || !_seen.Add(entry.ItemId)) continue;
                int quantity = cargo.GetQuantity(entry.ItemId); var config = _config.GetItemConfigById(entry.ItemId);
                if (quantity > 0 && IsVisibleMarketGoods(config) && config is not ShipEquipmentConfig)
                {
                    var card = Goods(config, quantity, false);
                    card.TradeableQuantity = cargo.GetTradeableQuantity(entry.ItemId);
                    _owned.Add(card);
                }
            }
        var hulls = _warehouse ? _boundMarket.PersonalHulls : ship?.CargoHulls;
        if (hulls != null)
            foreach (var hull in hulls) if (hull != null) _owned.Add(Hull(hull, false));
        if (equipment != null) foreach (var item in equipment) if (item != null) _owned.Add(Equipment(item, false));
    }
    private MarketCardData2A Goods(ItemConfig config, int quantity, bool buy)
    {
        var component = config as ShipEquipmentConfig;
        return new MarketCardData2A {
            Key = "goods:" + config.Id, Id = config.Id, Title = config.DisplayName, Icon = config.Icon, Quantity = quantity,
            Component = component != null, Price = _market.GetPrice(config.Id, buy), CargoSize = config.CargoSize,
            CategoryKey = component != null ? MarketScreenRules2A.ComponentCategory(component.Slot) : "goods:" + config.ItemCategory,
            CategoryTitle = MarketScreenRules2A.GoodsName(config.ItemCategory),
            Info = HangarScreenController.WithDescription(config.Description, HangarScreenController.CargoSpaceLine(config.CargoSize)),
            CurrentDurability = component?.MaximumDurability ?? 0,
            MaximumDurability = component?.MaximumDurability ?? 0 };
    }
    private MarketCardData2A Equipment(SystemNpcWeaponRuntimeState item, bool buy)
    {
        if (item.IsComponent)
        {
            var component = _config.GetItemConfigById(item.ComponentConfigId) as ShipEquipmentConfig;
            var card = MarketCardData2A.ForComponent(item, component, LevelColor(component?.Level ?? 1));
            card.Price = _market.EquipmentPrice(item, buy);
            return card;
        }
        var config = _config.GetWeaponConfigById(item.WeaponConfigId);
        WeaponType type = config != null ? config.WeaponType : item.RolledStats.WeaponType;
        Sprite icon = config != null ? config.Icon : null;
        if (icon == null && marketVisuals != null) icon = type == WeaponType.Missile ? marketVisuals.MissileIcon : marketVisuals.EquipmentIcon;
        return new MarketCardData2A { Key = "equipment:" + item.InstanceId, Id = item.InstanceId,
            Title = config != null ? config.DisplayName : item.WeaponConfigId, Equipment = true, Icon = icon, Quantity = 1,
            Level = config?.Level ?? item.RolledStats.Level, LevelColor = LevelColor(config?.Level ?? item.RolledStats.Level),
            Info = HangarScreenController.WeaponInfo(item, config),
            Price = _market.EquipmentPrice(item, buy), CargoSize = item.RolledStats.CargoSize > 0 ? item.RolledStats.CargoSize : config?.CargoSize ?? 1,
            CurrentDurability = item.CurrentDurability, MaximumDurability = item.MaximumDurability, CategoryKey = "equipment:" + type, CategoryTitle = MarketScreenRules2A.EquipmentName(type) };
    }
    private MarketCardData2A Hull(HullEquipmentRuntimeState item, bool buy)
    {
        var config = _market.GetHullConfig(item.ConfigId);
        return new MarketCardData2A { Key = "hull:" + item.InstanceId, Id = item.InstanceId, Equipment = true, Hull = true,
            HullConfig = config,
            Title = config != null ? config.DisplayName : item.ConfigId,
            Icon = config?.Icon, Quantity = 1,
            Level = config?.Level ?? 0, LevelColor = LevelColor(config?.Level ?? 1),
            Info = HangarScreenController.WithDescription(config?.Description, $"Вместимость трюма: {item.CargoCapacity}"),
            Price = _market.HullPrice(item, buy),
            CurrentDurability = item.CurrentDurability, MaximumDurability = item.MaximumDurability,
            CategoryKey = "equipment:hull", CategoryTitle = "Корпус" };
    }
    private Color LevelColor(int level) => _config.GameVisualConfig?.GetEquipmentLevelColor(level) ?? Color.white;

    private void BuildCategories()
    {
        MarketScreenRules2A.BuildCategories(_kind, _offers, _owned, _categories, _seen, _alliedWeaponTypes);
        bool found = false;
        foreach (var pair in _categories) if (pair.Key == _category) { found = true; break; }
        if (!found) _category = "all";
    }

    private static MarketCardData2A Find(List<MarketCardData2A> items, string key) => key == null ? null : items.Find(x => x.Key == key);
    private bool HasCurrentContext() => ReferenceEquals(_boundState, _session.State) && ReferenceEquals(_boundMarket, _market.CurrentMarket);
    private static int ClampQuantity(long quantity, int maximum) => maximum <= 0 ? 0 : (int)Math.Max(1, Math.Min(maximum, quantity));

    private void RememberTutorialPurchaseSelection()
    {
        if (!_tutorialMarketActive) return;
        bool selected = Find(_left, _leftKey)?.Id == _startingPath.TutorialCommodityId;
        _startingPath.ObserveTutorialFoodSelection(selected, selected && _tutorialQuantityChosen ? _purchaseQuantity : 0);
    }

    private void SelectOffer(string key)
    {
        if (_leftKey != key)
        {
            _purchaseQuantity = 1;
            _tutorialQuantityChosen = false;
            UseHullStorageDefault(Find(_left, key)?.Hull == true);
        }
        _leftKey = key;
        Refresh();
        RememberTutorialPurchaseSelection();
    }

    private void ChangePurchaseQuantity(int delta)
    {
        if (_busy || Find(_left, _leftKey)?.Equipment != false) return;
        int next = ClampQuantity((long)_purchaseQuantity + delta, _purchaseMaximum);
        if (next != _purchaseQuantity) _tutorialQuantityChosen = true;
        _purchaseQuantity = next;
        Refresh();
        RememberTutorialPurchaseSelection();
    }
    private void MaxPurchaseQuantity()
    {
        if (_busy || Find(_left, _leftKey)?.Equipment != false) return;
        if (_purchaseMaximum != _purchaseQuantity) _tutorialQuantityChosen = true;
        _purchaseQuantity = _purchaseMaximum; Refresh();
        RememberTutorialPurchaseSelection();
    }
    private void ChangeSaleQuantity(int delta)
    {
        if (_busy || Find(_right, _rightKey)?.Equipment != false) return;
        _saleQuantity = ClampQuantity((long)_saleQuantity + delta, _saleMaximum);
        Refresh();
        RememberTutorialSale();
    }
    private void MaxSaleQuantity()
    {
        if (_busy || Find(_right, _rightKey)?.Equipment != false) return;
        _saleQuantity = _saleMaximum; Refresh();
        RememberTutorialSale();
    }
    private void MinPurchaseQuantity()
    {
        if (_busy || Find(_left, _leftKey)?.Equipment != false) return;
        _purchaseQuantity = ClampQuantity(1, _purchaseMaximum); Refresh();
        RememberTutorialPurchaseSelection();
    }
    private void MinSaleQuantity()
    {
        if (_busy || Find(_right, _rightKey)?.Equipment != false) return;
        _saleQuantity = ClampQuantity(1, _saleMaximum); Refresh();
        RememberTutorialSale();
    }

    private void SelectOwnedItem(string key)
    {
        if (_rightKey != key)
        {
            var item = Find(_right, key);
            _saleQuantity = _tutorialSaleActive && !_warehouse && item?.Id == _startingPath.TutorialCommodityId
                ? _startingPath.TutorialTradeLotSize : 1;
        }
        _rightKey = key;
        Refresh();
        RememberTutorialSale();
    }

    private void RememberTutorialSale()
    {
        if (_tutorialSaleActive)
            _startingPath.ObserveTutorialTradeSaleQuantity(!_warehouse &&
                Find(_right, _rightKey)?.Id == _startingPath.TutorialCommodityId ? _saleQuantity : 0);
    }

    private void Execute(bool buy)
    {
        if (_busy || !Visible) return;
        var selected = Find(buy ? _left : _right, buy ? _leftKey : _rightKey); if (selected == null) return;
        if (!HasCurrentContext()) { Refresh(); return; }
        _busy = true;
        bool success = false;
        try
        {
            string operation = Guid.NewGuid().ToString("N"); string reason;
            int quantity = selected.Equipment || selected.Component ? 1 : buy ? _purchaseQuantity : _saleQuantity;
            long total = selected.Equipment ? selected.Price : _market.GetTotalPrice(selected.Id, quantity, buy);
            using (var observation = PlayerAnalyticsSafe.Observe(buy ? PlayerAnalyticsAction.BuyItem : PlayerAnalyticsAction.SellItem, selected.Id, quantity))
            {
                if (selected.Hull) success = _market.TradeHull(selected.Id, buy, operation, _revision, out reason, _warehouse);
                else if (selected.Equipment) success = _market.TradeEquipment(selected.Id, buy, operation, _revision, out reason, _warehouse);
                else { var result = _market.Trade(selected.Id, quantity, buy, operation, _revision, _warehouse); success = result.Success; reason = result.ErrorCode.ToString(); }
                if (success)
                {
                    if (buy) _purchaseQuantity = 1;
                    else _saleQuantity = 1;
                }
                observation.Complete(success, reason, success ? (int)Math.Min(int.MaxValue, total) : 0);
            }
            AppLog.Info(DebugLogChannel.Market, "[MARKET_UI_TRADE] Buy=" + buy + " | Quantity=" + quantity + " | Success=" + success + " | Reason=" + reason);
        }
        finally
        {
            _busy = false;
            Refresh();
            if (success)
            {
                if (buy) RememberTutorialPurchaseSelection();
                else RememberTutorialSale();
            }
        }
    }
    private void Transfer()
    {
        if (_busy || !Visible) return;
        var selected = Find(_right, _rightKey);
        if (selected == null || selected.Hull) return;
        if (!HasCurrentContext()) { Refresh(); return; }
        _busy = true;
        bool success = false;
        try
        {
            int quantity = selected.Equipment ? 1 : _saleQuantity;
            string operation = Guid.NewGuid().ToString("N");
            success = _market.Transfer(selected.Id, selected.Equipment, !_warehouse, quantity, operation, _revision, out string reason);
            if (success) _saleQuantity = 1;
            AppLog.Info(DebugLogChannel.Market, "[MARKET_UI_TRANSFER] Quantity=" + quantity + " | Success=" + success + " | Reason=" + reason);
        }
        finally
        {
            _busy = false;
            Refresh();
            if (success) RememberTutorialSale();
        }
    }
}
