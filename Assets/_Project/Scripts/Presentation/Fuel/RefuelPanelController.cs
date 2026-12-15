using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RefuelPanelController : MonoBehaviour
{
    private enum TankSource { Ship, Cargo, Warehouse }
    private const int FuelTankSlot = ShipLoadoutRules.FirstComponentSlot + (int)ShipComponentSlot.FuelTank;

    // Existing scene references supply the font; the shared layout replaces these controls at runtime.
    [SerializeField] private TMP_Text fuelText;
    [SerializeField] private TMP_Text refuelCostText;
    [SerializeField] private TMP_Text refuelWarningText;
    [SerializeField] private Slider refuelCountSlider;
    [SerializeField] private Button refuelButton;

    private SimpleEventBus eventBus;
    private IRefuelService _refuelService;
    private IStoredTankRefuelService _storedTankService;
    private IHangarService _hangar;
    private IPlanetMarketService _market;
    private IConfigService _config;
    private StartingPathService _startingPath;
    private IGameSessionService gameSessionService;
    private Func<Sprite> _shipSprite, _headerSprite;
    private RefuelPanelView2A _view;
    private GameRuntimeState _boundState;
    private string _shipId, _location;
    private readonly List<StoredFuelTank> _storedTanks = new();
    private readonly List<MarketCardData2A> _tankCards = new();
    private TankSource _source;
    private SystemNpcWeaponRuntimeState _selectedTank, _installedTank;
    private int _targetFuel, _currentFuel, _capacity, _unitPrice;
    private bool IsWarehouse => _source == TankSource.Warehouse;
    private bool _initialized, _busy, _rendering, _subscribed, _destroying;
    private bool IsTutorialRefuel => _source == TankSource.Ship && _startingPath?.ShouldHighlightTutorialRefuel == true;
    private int MinimumTargetFuel => IsTutorialRefuel
        ? Mathf.Clamp(_startingPath.JumpFuelRequired, _currentFuel, _capacity) : _currentFuel;
    private bool CanUseView => this != null && !_destroying && _initialized && isActiveAndEnabled &&
        _view != null && _view.IsReady;

    public void Initialize()
    {
        if (_initialized) return;
        var r = Bootstrapper.Instance.ServiceRegistry;
        var config = r.Get<IConfigService>();
        var session = r.Get<IGameSessionService>();
        r.TryGet<StartingPathService>(out _startingPath);
        var government = FindFirstObjectByType<PlanetGovernmentMissionPresenter>(FindObjectsInactive.Include);
        Initialize(r.Get<IRefuelService>(), session, r.Get<SimpleEventBus>(),
            () => { var ship = session.State?.Player?.GetActiveShip(); var data = ship != null ? config.GetAllyConfigById(ship.AllyConfigId) : null;
                return data != null ? data.CombatSprite ?? data.MapSprite ?? data.Icon : null; },
            () =>
            {
                var player = session.State?.Player;
                var station = StationLocationRules.GetDockedStation(
                    player, config.GetStarSystemConfigById(player?.CurrentSystemId));
                var planet = string.IsNullOrEmpty(player?.CurrentStationId) ? config.GetPlanetConfigById(player?.CurrentPlanetId) : null;
                var fallback = government != null ? government.CurrentLocationIllustration : null;
                return station?.StationTypeConfig?.RefuelIllustration ??
                    planet?.PlanetTypeConfig?.RefuelIllustration ?? fallback;
            }, r.Get<IHangarService>(), r.Get<IPlanetMarketService>(), config);
    }

    public void Initialize(IRefuelService service, IGameSessionService session, SimpleEventBus events,
        Func<Sprite> shipSprite, Func<Sprite> headerSprite,
        IHangarService hangar = null, IPlanetMarketService market = null, IConfigService config = null)
    {
        if (_initialized) return;
        _refuelService = service; gameSessionService = session; eventBus = events;
        _storedTankService = service as IStoredTankRefuelService;
        _hangar = hangar; _market = market; _config = config;
        _shipSprite = shipSprite; _headerSprite = headerSprite;
        _view = GetComponent<RefuelPanelView2A>() ?? gameObject.AddComponent<RefuelPanelView2A>();
        var legacyHandle = refuelCountSlider != null && refuelCountSlider.handleRect != null
            ? refuelCountSlider.handleRect.GetComponent<Image>() : null;
        _view.Build(fuelText, legacyHandle != null ? legacyHandle.sprite : null, SelectSource, SelectTank, HandleTankAction);
        fuelText = _view.Level; refuelCostText = _view.Cost; refuelWarningText = _view.Warning;
        refuelCountSlider = _view.Slider; refuelButton = _view.Refuel;
        refuelCountSlider.onValueChanged.AddListener(UpdateQuantity);
        refuelButton.onClick.AddListener(HandleRefuelClicked);
        _initialized = true;
        SubscribeToEvents();
        Refresh(false, true);
    }
    private void OnEnable()
    {
        if (!_initialized) return;
        SubscribeToEvents();
        Refresh(false, true);
    }
    private void OnDisable()
    {
        UnsubscribeFromEvents();
        _boundState = null; _shipId = null; _location = null;
        _selectedTank = null; _installedTank = null;
    }
    private void OnDestroy()
    {
        _destroying = true; _initialized = false;
        UnsubscribeFromEvents();
        if (refuelCountSlider != null) refuelCountSlider.onValueChanged.RemoveListener(UpdateQuantity);
        if (refuelButton != null) refuelButton.onClick.RemoveListener(HandleRefuelClicked);
        _shipSprite = null; _headerSprite = null; _boundState = null;
    }
    private void SubscribeToEvents()
    {
        if (_subscribed || eventBus == null || !CanUseView) return;
        eventBus.Subscribe<RefuelEnteredEvent>(OnRefuelEntered);
        eventBus.Subscribe<FuelChangedEvent>(OnFuelChanged);
        eventBus.Subscribe<CreditsChangedEvent>(OnCreditsChanged);
        eventBus.Subscribe<ActiveShipChangedEvent>(OnActiveShipChanged);
        eventBus.Subscribe<CargoChangedEvent>(OnCargoChanged);
        eventBus.Subscribe<ShipStatsChangedEvent>(OnShipStatsChanged);
        eventBus.Subscribe<MarketStateChangedEvent>(OnMarketStateChanged);
        _subscribed = true;
    }
    private void UnsubscribeFromEvents()
    {
        if (!_subscribed || eventBus == null) return;
        eventBus.Unsubscribe<RefuelEnteredEvent>(OnRefuelEntered);
        eventBus.Unsubscribe<FuelChangedEvent>(OnFuelChanged);
        eventBus.Unsubscribe<CreditsChangedEvent>(OnCreditsChanged);
        eventBus.Unsubscribe<ActiveShipChangedEvent>(OnActiveShipChanged);
        eventBus.Unsubscribe<CargoChangedEvent>(OnCargoChanged);
        eventBus.Unsubscribe<ShipStatsChangedEvent>(OnShipStatsChanged);
        eventBus.Unsubscribe<MarketStateChangedEvent>(OnMarketStateChanged);
        _subscribed = false;
    }
    private void RefreshFromEvent(bool keepSelection = false)
    {
        if (!CanUseView) { UnsubscribeFromEvents(); return; }
        if (!_busy) Refresh(keepSelection);
    }
    private void OnRefuelEntered(RefuelEnteredEvent evt)
    {
        if (!CanUseView) { UnsubscribeFromEvents(); return; }
        Refresh(false, true);
        AppLog.Info(DebugLogChannel.UI, typeof(RefuelPanelController), "Shared refuel panel opened | Location=" + _location + " | TargetFuel=" + _targetFuel);
    }
    private void OnFuelChanged(FuelChangedEvent evt) => RefreshFromEvent();
    private void OnCreditsChanged(CreditsChangedEvent evt) => RefreshFromEvent(true);
    private void OnActiveShipChanged(ActiveShipChangedEvent evt) => RefreshFromEvent();
    private void OnCargoChanged(CargoChangedEvent evt) => RefreshFromEvent(true);
    private void OnShipStatsChanged(ShipStatsChangedEvent evt) => RefreshFromEvent();
    private void OnMarketStateChanged(MarketStateChangedEvent evt)
    {
        var player = gameSessionService.State?.Player;
        if (player == null || evt.SystemId != player.CurrentSystemId) return;
        string location = string.IsNullOrEmpty(player.CurrentStationId) ? player.CurrentPlanetId : "station:" + player.CurrentStationId;
        if (evt.PlanetId == location) RefreshFromEvent(true);
    }
    private static string Location(PlayerState player) => player == null ? string.Empty :
        player.CurrentSystemId + "|" + player.CurrentPlanetId + "|" + player.CurrentStationId;

    public void Refresh() => Refresh(false);
    private void Refresh(bool keepSelection, bool selectMaximum = false)
    {
        if (!CanUseView || _refuelService == null) return;
        var state = gameSessionService.State;
        var player = state?.Player;
        var ship = player?.GetActiveShip();
        bool same = ReferenceEquals(_boundState, state) && _shipId == ship?.ShipId && _location == Location(player);
        if (!same)
        {
            _source = TankSource.Ship;
            _selectedTank = null;
            _view.ResetTankClick();
        }
        _boundState = state; _shipId = ship?.ShipId; _location = Location(player);
        var previousTank = _selectedTank;
        Sprite preview = RefreshTanks(player, ship);
        _unitPrice = _refuelService.GetFuelUnitPrice();
        int defaultTarget = IsTutorialRefuel
            ? Mathf.Clamp(_startingPath.TutorialRefuelTarget, MinimumTargetFuel, _capacity)
            : selectMaximum ? _capacity : _currentFuel;
        _targetFuel = keepSelection && same && ReferenceEquals(previousTank, _selectedTank)
            ? Mathf.Clamp(_targetFuel, MinimumTargetFuel, _capacity) : defaultTarget;
        _view.SetSprites(_headerSprite?.Invoke(), preview);
        Render();
    }

    private Sprite RefreshTanks(PlayerState player, ShipRuntimeData ship)
    {
        _tankCards.Clear();
        _storedTanks.Clear();
        Sprite preview = null;
        int selected = -1;
        _capacity = _currentFuel = 0;
        _installedTank = ShipLoadoutRules.Component(ship, ShipComponentSlot.FuelTank);
        if (_source == TankSource.Ship)
        {
            _selectedTank = null;
            _capacity = Mathf.Max(0, ship?.FuelCapacity ?? 0);
            _currentFuel = Mathf.Clamp(ship?.CurrentFuel ?? 0, 0, _capacity);
            if (ship != null) preview = _shipSprite?.Invoke();
            var tank = _installedTank;
            if (tank != null || _capacity > 0)
            {
                var config = tank != null ? _config?.GetItemConfigById(tank.ComponentConfigId) as ShipEquipmentConfig : null;
                _tankCards.Add(TankCard(tank, config, _currentFuel, _capacity));
                selected = 0;
            }
        }
        else
        {
            _storedTankService?.GetStoredFuelTanks(IsWarehouse, _storedTanks);
            for (int i = 0; i < _storedTanks.Count; i++)
            {
                var tank = _storedTanks[i];
                _tankCards.Add(TankCard(tank.Item, tank.Config, tank.Item.StoredFuel, tank.Capacity));
                if (ReferenceEquals(tank.Item, _selectedTank)) selected = i;
            }
            if (selected < 0 && _storedTanks.Count > 0) selected = 0;
            _selectedTank = selected >= 0 ? _storedTanks[selected].Item : null;
            if (selected >= 0)
            {
                var tank = _storedTanks[selected];
                _capacity = tank.Capacity;
                _currentFuel = Mathf.Clamp(tank.Item.StoredFuel, 0, _capacity);
                preview = tank.Config.Icon;
            }
        }
        _view.SetTanks((int)_source, _tankCards, selected, !string.IsNullOrEmpty(player?.CurrentStationId));
        var actions = TankActions(ship);
        _view.SetTankActions(actions, AvailableTankActions(actions));
        return preview;
    }

    private MarketCardData2A TankCard(SystemNpcWeaponRuntimeState tank, ShipEquipmentConfig config, int fuel, int capacity)
    {
        if (tank != null && config != null)
        {
            var color = _config?.GameVisualConfig?.GetEquipmentLevelColor(config.Level) ?? Color.white;
            return MarketCardData2A.ForComponent(tank, config, color, fuel);
        }
        return new MarketCardData2A
        {
            Key = tank?.InstanceId ?? "installed-tank",
            Title = "Топливный бак",
            Equipment = true, Component = true, Quantity = 1,
            CargoSize = tank?.RolledStats.CargoSize ?? 0,
            CurrentDurability = tank?.CurrentDurability ?? 0, MaximumDurability = tank?.MaximumDurability ?? 0,
            Info = $"Топливо: {fuel} / {capacity}"
        };
    }

    private void SelectSource(int index)
    {
        if (!CanUseView || _busy || index == (int)_source) return;
        _source = (TankSource)index;
        _selectedTank = null;
        Refresh(false, true);
    }

    private void SelectTank(int index)
    {
        if (!CanUseView || _busy || _source == TankSource.Ship || index < 0 || index >= _storedTanks.Count) return;
        _selectedTank = _storedTanks[index].Item;
        Refresh(false, true);
    }

    private RefuelTankAction TankActions(ShipRuntimeData ship)
    {
        if (_tankCards.Count == 0 || ship == null || _market?.CurrentMarket == null) return RefuelTankAction.None;
        var installed = ShipLoadoutRules.Component(ship, ShipComponentSlot.FuelTank);
        bool canChangeLoadout = _hangar != null && ship.HasModularLoadout &&
            ShipLoadoutRules.Supports(_hangar.GetActiveShipData(), ShipComponentSlot.FuelTank,
                _market.GetHullConfig(ship.InstalledHull?.ConfigId));
        if (_source == TankSource.Ship)
            return canChangeLoadout && installed != null
                ? RefuelTankAction.Remove | RefuelTankAction.ToWarehouse : RefuelTankAction.None;
        if (_selectedTank == null || string.IsNullOrEmpty(_selectedTank.InstanceId)) return RefuelTankAction.None;

        var actions = RefuelTankAction.None;
        if (canChangeLoadout)
            actions = installed == null ? RefuelTankAction.Install : RefuelTankAction.Replace;
        return actions | (IsWarehouse ? RefuelTankAction.ToCargo : RefuelTankAction.ToWarehouse);
    }

    private RefuelTankAction AvailableTankActions(RefuelTankAction actions)
    {
        if (_source == TankSource.Ship || _selectedTank == null) return actions;
        var transfer = IsWarehouse ? RefuelTankAction.ToCargo : RefuelTankAction.ToWarehouse;
        if ((actions & transfer) != 0 && !_market.CanTransfer(_selectedTank.InstanceId, true, !IsWarehouse, 1))
            actions &= ~transfer;
        return actions;
    }

    private void HandleTankAction(RefuelTankAction action)
    {
        if (!CanUseView || _busy) return;
        var player = gameSessionService.State?.Player;
        var ship = player?.GetActiveShip();
        if (!IsCurrentSelection(player, ship) || (AvailableTankActions(TankActions(ship)) & action) == 0)
        {
            Refresh(true);
            return;
        }

        bool fromShip = _source == TankSource.Ship;
        var item = fromShip ? ShipLoadoutRules.Component(ship, ShipComponentSlot.FuelTank) : _selectedTank;
        bool equip = action == RefuelTankAction.Install || action == RefuelTankAction.Replace;
        bool toWarehouse = action == RefuelTankAction.ToWarehouse;
        string reason;
        bool changed;
        _busy = true;
        try
        {
            if (fromShip || equip)
                changed = _hangar.TryChangeLoadout(FuelTankSlot, equip ? item.InstanceId : null,
                    equip ? IsWarehouse : toWarehouse, out reason);
            else
            {
                var market = _market.CurrentMarket;
                changed = _market.Transfer(item.InstanceId, true, toWarehouse, 1,
                    Guid.NewGuid().ToString("N"), market.Revision, out reason);
                if (!changed) reason = MarketScreenRules2A.Reason(reason);
            }
            if (changed)
            {
                _source = equip ? TankSource.Ship : toWarehouse ? TankSource.Warehouse : TankSource.Cargo;
                _selectedTank = equip ? null : item;
                _view.ResetTankClick();
            }
        }
        finally
        {
            _busy = false;
            Refresh(false, true);
        }
        if (!changed && CanUseView) _view.SetWarning(reason);
    }

    private bool CanRefuelSelection(int amount) => _source == TankSource.Ship
        ? _refuelService.CanRefuel(amount)
        : _selectedTank != null && _storedTankService?.CanRefuelStoredTank(_selectedTank, IsWarehouse, amount) == true;

    private bool IsCurrentSelection(PlayerState player, ShipRuntimeData ship) =>
        ReferenceEquals(_boundState, gameSessionService.State) && ship != null && _shipId == ship.ShipId &&
        _location == Location(player) &&
        ReferenceEquals(_installedTank, ShipLoadoutRules.Component(ship, ShipComponentSlot.FuelTank)) && (_source == TankSource.Ship
            ? ship.CurrentFuel == _currentFuel && ship.FuelCapacity == _capacity
            : _selectedTank != null && _selectedTank.StoredFuel == _currentFuel);
    private void UpdateQuantity(float value)
    {
        if (!CanUseView || _busy || _rendering) return;
        var player = gameSessionService.State?.Player; var ship = player?.GetActiveShip();
        if (!IsCurrentSelection(player, ship))
        { Refresh(); return; }
        int targetFuel = Mathf.Clamp(Mathf.RoundToInt(value), MinimumTargetFuel, _capacity);
        if (IsTutorialRefuel && targetFuel != _targetFuel) _startingPath.ObserveTutorialRefuelTarget(targetFuel);
        _targetFuel = targetFuel;
        Render();
    }
    private void Render(bool creditPaymentRejected = false)
    {
        if (!CanUseView) return;
        var player = gameSessionService.State?.Player; var ship = player?.GetActiveShip();
        _targetFuel = Mathf.Clamp(_targetFuel, MinimumTargetFuel, _capacity);
        int amount = Mathf.Max(0, _targetFuel - _currentFuel);
        long cost = (long)amount * Mathf.Max(0, _unitPrice);
        bool insufficientCredits = ship != null && _capacity > _currentFuel && _unitPrice > 0 &&
            (creditPaymentRejected || Mathf.Max(1, amount) * (long)_unitPrice > player.Credits);
        bool enoughForJump = !IsTutorialRefuel || _targetFuel >= _startingPath.JumpFuelRequired;
        bool canBuy = !_busy && ship != null && _capacity > 0 && amount > 0 && _unitPrice > 0 && !insufficientCredits &&
            enoughForJump && CanRefuelSelection(amount);
        string warning = ship == null ? "Корабль недоступен" : _capacity <= 0 ? "Топливный бак недоступен" :
            _currentFuel >= _capacity || insufficientCredits ? string.Empty : _unitPrice <= 0 ? "Цена топлива недоступна" :
            !CanRefuelSelection(amount > 0 ? amount : 1) ? "Заправка недоступна" :
            !enoughForJump ? $"Для перелёта нужно {_startingPath.JumpFuelRequired} ед. топлива" : string.Empty;
        // Changing Slider.maxValue may emit onValueChanged when switching ships.
        _rendering = true;
        try
        {
            _view.SetPreview(_currentFuel, _targetFuel, _capacity, cost, canBuy, warning,
                IsTutorialRefuel ? MinimumTargetFuel : 0, insufficientCredits);
            bool showTutorialHint = IsTutorialRefuel;
            _view.SetTutorialHint(showTutorialHint, showTutorialHint && canBuy &&
                (_startingPath.TutorialRefuelTarget > 0 || MinimumTargetFuel == _capacity));
        }
        finally { _rendering = false; }
    }
    private void HandleRefuelClicked()
    {
        if (!CanUseView || _busy || !refuelButton.interactable) return;
        var player = gameSessionService.State?.Player; var ship = player?.GetActiveShip();
        if (!IsCurrentSelection(player, ship) || _refuelService.GetFuelUnitPrice() != _unitPrice)
        { Refresh(); _view.SetWarning("Данные изменились. Выберите уровень топлива заново"); return; }
        int amount = _targetFuel - _currentFuel;
        if (amount <= 0 || !CanRefuelSelection(amount) || (long)amount * _unitPrice > player.Credits)
        { Refresh(true); return; }
        _busy = true; refuelButton.interactable = false;
        RefuelResult result;
        try { result = _source == TankSource.Ship ? _refuelService.Refuel(amount) :
                _storedTankService.RefuelStoredTank(_selectedTank, IsWarehouse, amount); }
        finally { _busy = false; Refresh(); }
        if (!CanUseView) return;
        if (result == null) { _view.SetWarning("Не удалось выполнить заправку"); return; }
        if (result.resultType == RefuelResultType.NotEnoughCredits)
            Render(creditPaymentRejected: true);
        else
            _view.SetWarning(result.IsSuccess || result.resultType == RefuelResultType.FuelAlreadyFull
                ? string.Empty : Failure(result.resultType));
        AppLog.Info(DebugLogChannel.UI, typeof(RefuelPanelController),
            "Refuel result | Amount=" + amount + " | Result=" + result.resultType);
    }
    private static string Failure(RefuelResultType result)
    {
        switch (result)
        {
            case RefuelResultType.RefuelUnavailable: return "Заправка недоступна";
            case RefuelResultType.InvalidFuelPrice: return "Цена топлива недоступна";
            default: return "Не удалось выполнить заправку";
        }
    }
}
