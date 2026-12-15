using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HangarScreenController : MonoBehaviour
{
    [SerializeField] private GameObject root;
    [SerializeField] private TMP_Text shipNameText;
    [SerializeField] private Button repairButton;
    [SerializeField] private Button backButton;
    [SerializeField] private bool useLegacyLayout;

    private sealed class InventoryChoice
    {
        public string Id, Title, Info;
        public Sprite Icon;
        public bool CanInstall;
        public int Level;
        public (int Current, int Maximum) Durability;
    }

    private readonly List<InventoryChoice> _choices = new List<InventoryChoice>();
    private IHangarService _hangar;
    private IPlanetMarketService _market;
    private IInventoryService _inventory;
    private IConfigService _config;
    private IGameSessionService _session;
    private StartingPathService _startingPath;
    private SimpleEventBus _events;
    private PlanetGovernmentMissionPresenter _government;
    private HangarPanelView2A _view;
    private int _slot;
    private bool _warehouse, _equipmentWarehouse, _busy;
    private string _choice, _message, _context;
    private long _installedRepairPrice, _fullRepairPrice, _inventoryRepairPrice;

    private void Awake()
    {
        var registry = Bootstrapper.Instance.ServiceRegistry;
        _hangar = registry.Get<IHangarService>();
        _market = registry.Get<IPlanetMarketService>();
        _inventory = registry.Get<IInventoryService>();
        _config = registry.Get<IConfigService>();
        _session = registry.Get<IGameSessionService>();
        _startingPath = registry.Get<StartingPathService>();
        _events = registry.Get<SimpleEventBus>();
        backButton?.onClick.AddListener(Close);

        var legacy = GetComponent<HangarPanelView2A>() ?? gameObject.AddComponent<HangarPanelView2A>();
        BuildView(legacy, repairButton, false);
        if (useLegacyLayout)
        {
            _government = FindFirstObjectByType<PlanetGovernmentMissionPresenter>(FindObjectsInactive.Include);
            _view = legacy;
            return;
        }

        legacy.HideLayout();
        var stacked = ResearchPanelUi2A.Rect(transform, "StackedHangar");
        _view = stacked.gameObject.AddComponent<HangarPanelView2A>();
        BuildView(_view, null, true);
    }

    private void BuildView(HangarPanelView2A view, Button repair, bool stacked)
    {
        view.BuildLoadout(shipNameText, repair, SelectSlot, SelectStorage, SelectChoice,
            () => ChangeEquipment(_choice), () => ChangeEquipment(null),
            () => Repair(HangarRepairScope.Installed, _installedRepairPrice),
            () => Repair(HangarRepairScope.FullShip, _fullRepairPrice),
            () => Repair(HangarRepairScope.Inventory, _inventoryRepairPrice), RemoveAllEquipment, stacked);
    }

    private void OnEnable()
    {
        _events?.Subscribe<ShipEquipmentChangedEvent>(OnShipEquipmentChanged);
        _view?.ResetCardSelections();
        if (_startingPath.ShouldHighlightHangar)
            RestoreHangarSelection();
        else if (_slot == ShipLoadoutRules.HullSlot)
            _warehouse = true;
        _message = string.Empty;
        Refresh();
        SaveTutorialSelection();
        AppLog.Info(DebugLogChannel.Hangar, typeof(HangarScreenController), "Shared repair/hangar panel opened");
    }

    private void OnDisable()
    {
        _events?.Unsubscribe<ShipEquipmentChangedEvent>(OnShipEquipmentChanged);
        _view?.SetWeaponTutorialTarget(HangarPanelView2A.WeaponTutorialTarget.None);
    }

    private void OnShipEquipmentChanged(ShipEquipmentChangedEvent evt)
    {
        if (isActiveAndEnabled && !_busy && _hangar.GetActiveShipState()?.ShipId == evt.ShipId) Refresh();
    }

    public void Open()
    {
        root.SetActive(true);
        Refresh();
    }

    public void Close()
    {
        _view?.CloseEquipmentModal();
        root.SetActive(false);
    }

    private void SelectSlot(int slot)
    {
        _slot = slot;
        _warehouse = slot == ShipLoadoutRules.HullSlot || _equipmentWarehouse;
        _choice = null;
        _message = string.Empty;
        Refresh(resetInventoryScroll: true);
        SaveTutorialSelection();
    }

    private void SelectStorage(bool warehouse)
    {
        _warehouse = warehouse;
        if (_slot != ShipLoadoutRules.HullSlot)
            _equipmentWarehouse = warehouse;
        _choice = null;
        _message = string.Empty;
        Refresh(resetInventoryScroll: true);
        SaveTutorialSelection();
    }

    private void SelectChoice(int index)
    {
        if (index < 0 || index >= _choices.Count) return;
        _choice = _choices[index].Id;
        _message = string.Empty;
        Refresh();
        SaveTutorialSelection();
    }

    private void SaveTutorialSelection() =>
        _startingPath.SaveTutorialHangarSelection(_slot, _warehouse, _choice);

    private void RestoreHangarSelection()
    {
        (_slot, _warehouse, _choice) = _startingPath.TutorialHangarSelection;
        if (_slot == ShipLoadoutRules.HullSlot)
            _warehouse = true;
        else
            _equipmentWarehouse = _warehouse;
    }

    private void ChangeEquipment(string id)
    {
        if (_busy || !isActiveAndEnabled) return;
        _busy = true;
        try
        {
            if (_hangar.TryChangeLoadout(_slot, id, _warehouse, out _message))
            {
                _choice = null;
            }
            else if (!string.IsNullOrWhiteSpace(_message) &&
                     FindFirstObjectByType<SystemTransitionController2>(FindObjectsInactive.Include) is { } transition)
            {
                transition.ShowMessage(_message, aboveDialogs: true);
                _message = string.Empty;
            }
        }
        finally
        {
            _busy = false;
            Refresh();
        }
    }

    private void RemoveAllEquipment()
    {
        if (_busy || !isActiveAndEnabled) return;
        _busy = true;
        try
        {
            if (_hangar.TryRemoveAllEquipment(_warehouse, out _message)) _choice = null;
        }
        finally
        {
            _busy = false;
            Refresh();
        }
    }

    [ContextMenu("STAR FRONTIER/Ангар/Нанести 10 ед. урона выбранному оборудованию")]
    private void DebugDamageSelectedEquipment()
    {
        if (!DeveloperModeGate.CanRunExplicitCommand(Application.isPlaying, Application.isEditor, DeveloperModeGate.IsEnabled) ||
            !isActiveAndEnabled || _busy || _hangar == null)
        {
            AppLog.Warning(DebugLogChannel.Hangar, "Открой ангар в Play Mode и выбери оборудование.");
            return;
        }

        _busy = true;
        try
        {
            _hangar.TryDebugDamageSelection(_slot, _choice, _warehouse, out _message);
        }
        finally
        {
            _busy = false;
            Refresh();
        }
    }

    private void Repair(HangarRepairScope scope, long price)
    {
        if (_busy || !isActiveAndEnabled || price <= 0) return;
        _busy = true;
        try
        {
            bool repaired = _hangar.TryRepair(scope, _slot, _choice, _warehouse, price, out string reason);
            _message = repaired ? string.Empty : reason;
        }
        finally
        {
            _busy = false;
            Refresh();
        }
    }

    private void Refresh(bool resetInventoryScroll = false)
    {
        if (_view == null || !_view.IsReady) return;
        var player = _session.State?.Player;
        var station = StationLocationRules.GetDockedStation(
            player, _config.GetStarSystemConfigById(player?.CurrentSystemId));
        if (useLegacyLayout)
        {
            var planet = station == null ? _config.GetPlanetConfigById(player?.CurrentPlanetId) : null;
            var fallback = _government != null ? _government.CurrentLocationIllustration : null;
            _view.SetHeader(station?.StationTypeConfig?.RepairIllustration ??
                planet?.PlanetTypeConfig?.RepairIllustration ?? fallback);
        }

        var ship = _hangar.GetActiveShipState();
        var hull = _hangar.GetActiveShipData();
        var stats = _hangar.GetActiveShipStats();
        var market = _market.CurrentMarket;
        string context = player?.CurrentSystemId + "|" + player?.CurrentPlanetId + "|" + player?.CurrentStationId + "|" + ship?.ShipId;
        if (_context != context)
        {
            _context = context;
            _equipmentWarehouse = false;
            RestoreHangarSelection();
        }
        bool ready = ship?.HasModularLoadout == true && hull != null && market != null && stats != null;
        if (!SlotAvailable(hull, _slot))
        {
            _slot = ShipLoadoutRules.HullSlot;
            _warehouse = true;
            _choice = null;
        }

        int usedCargo = ready ? _inventory.GetUsedCargo() : 0;
        RenderSlots(ship, hull, ready, usedCargo);
        BuildChoices(ship, market, ready);
        var selectedChoice = _choices.Find(item => item.Id == _choice);
        if (selectedChoice == null) _choice = null;
        _view.SetInventory(_warehouse, station != null ? "Станция" : "Планета", _choices.Count, ready);
        for (int i = 0; i < _choices.Count; i++)
        {
            var item = _choices[i];
            _view.SetChoice(i, item.Title, item.Icon, item.Id == _choice, item.Info, item.Id, item.Durability, item.Level, LevelColor(item.Level));
        }

        bool occupied = IsOccupied(ship, _slot);
        string summary = stats == null ? "Корабль недоступен" :
            $"Корпус {ship.CurrentHull}/{stats.MaxHull}    Поле {ship.CurrentShield}/{stats.MaxShield}    Скорость {stats.Speed:0.##}\n" +
            $"Топливо {ship.CurrentFuel}/{ship.FuelCapacity}";
        bool canRemoveAll = ready && (ship.InstalledComponents.Exists(item => item != null) ||
            ship.InstalledWeapons.Exists(item => item != null));
        _installedRepairPrice = ready ? _hangar.GetRepairPrice(HangarRepairScope.Installed, _slot) : 0;
        _fullRepairPrice = ready ? _hangar.GetRepairPrice(HangarRepairScope.FullShip, _slot) : 0;
        _inventoryRepairPrice = ready && selectedChoice != null
            ? _hangar.GetRepairPrice(HangarRepairScope.Inventory, _slot, _choice, _warehouse) : 0;
        _view.SetLoadoutActions(occupied, ready && selectedChoice?.CanInstall == true,
            ready && occupied && _slot != ShipLoadoutRules.HullSlot, summary, _message ?? string.Empty,
            _installedRepairPrice, _fullRepairPrice, _inventoryRepairPrice, player?.Credits ?? 0, canRemoveAll);
        if (resetInventoryScroll) _view.ResetLoadoutInventoryScroll();
        RefreshWeaponTutorial(ship, hull, market, ready);
    }

    private void RefreshWeaponTutorial(ShipRuntimeData ship, AllyConfig hull, MarketRuntimeData market, bool ready)
    {
        bool upgrade = _startingPath.GuideUpgradeHangar;
        _view.SetUpgradeTutorial(upgrade);
        if (!ready || (!upgrade && !_startingPath.ShouldHighlightHangar))
        {
            _view.SetWeaponTutorialTarget(HangarPanelView2A.WeaponTutorialTarget.None);
            return;
        }

        if (upgrade && _fullRepairPrice > 0 && _fullRepairPrice <= _session.State.Player.Credits)
        {
            const int hullSlot = ShipLoadoutRules.HullSlot;
            _view.SetWeaponTutorialTarget(_slot == hullSlot && _view.HullSelectedByClick
                ? HangarPanelView2A.WeaponTutorialTarget.FullRepair
                : HangarPanelView2A.WeaponTutorialTarget.Slot, hullSlot);
            return;
        }

        int first = ShipLoadoutRules.FirstWeaponSlot;
        int freeSlot = -1;
        int upgradeSlot = upgrade ? _startingPath.UpgradeSlot(ship, market) : -1;
        for (int slot = first; slot < ShipLoadoutRules.TotalSlots && SlotAvailable(hull, slot); slot++)
        {
            if (IsOccupied(ship, slot)) continue;
            freeSlot = slot;
            break;
        }
        bool validSlot = upgrade ? _slot == upgradeSlot : _slot >= first && (freeSlot < 0 || !IsOccupied(ship, _slot));
        if (!validSlot)
        {
            _view.SetWeaponTutorialTarget(HangarPanelView2A.WeaponTutorialTarget.Slot, upgrade ? upgradeSlot : freeSlot >= 0 ? freeSlot : first);
            return;
        }

        var path = _session.State.Player.StartingPath;
        string weaponId = upgrade ? path.UpgradeInstanceId : path.WeaponInstanceId;
        int weapon = _choices.FindIndex(item => item.Id == weaponId && item.CanInstall);
        if (weapon < 0)
        {
            var otherStorage = _warehouse ? ship.CargoEquipment : market.PersonalEquipment;
            if (otherStorage.Exists(item => item?.InstanceId == weaponId))
            {
                _view.SetWeaponTutorialTarget(_warehouse ? HangarPanelView2A.WeaponTutorialTarget.Cargo :
                    HangarPanelView2A.WeaponTutorialTarget.Warehouse);
                return;
            }
            if (!upgrade) weapon = _choices.FindIndex(item => item.CanInstall);
        }

        if (weapon < 0)
            _view.SetWeaponTutorialTarget(HangarPanelView2A.WeaponTutorialTarget.None);
        else if (_choice == _choices[weapon].Id)
            _view.SetWeaponTutorialTarget(HangarPanelView2A.WeaponTutorialTarget.Install);
        else
            _view.SetWeaponTutorialTarget(HangarPanelView2A.WeaponTutorialTarget.Weapon, weapon);
    }

    private void RenderSlots(ShipRuntimeData ship, AllyConfig hull, bool ready, int usedCargo)
    {
        var hullConfig = _market.GetHullConfig(ship?.InstalledHull?.ConfigId ?? ShipLoadoutRules.HullEquipmentId(hull?.Id));
        int hullLevel = hull == null ? 0 : hullConfig?.Level ?? Mathf.Max(1, hull.Level);
        _view.SetSlot(ShipLoadoutRules.HullSlot, hull == null ? "Корпус" : string.Empty,
            hullConfig?.Icon ?? (hull != null ? hull.CombatSprite ?? hull.Icon : null), ready, _slot == ShipLoadoutRules.HullSlot,
            ship != null && hull != null
                ? WithDescription(hullConfig?.Description ?? hull.Description, $"Вместимость трюма {usedCargo} / {ship.CargoCapacity}")
                : null,
            ship?.InstalledHull?.InstanceId, equipmentName: hullConfig?.DisplayName ?? hull?.DisplayName, durability: (ship?.CurrentHull ?? 0, ship?.HullCapacity ?? 0),
            level: hullLevel, levelColor: LevelColor(hullLevel));

        for (int i = ShipLoadoutRules.FirstComponentSlot; i < ShipLoadoutRules.FirstWeaponSlot; i++)
        {
            bool allowed = SlotAvailable(hull, i);
            var instance = ShipLoadoutRules.Component(ship, (ShipComponentSlot)(i - ShipLoadoutRules.FirstComponentSlot));
            var component = _config.GetItemConfigById(instance?.ComponentConfigId) as ShipEquipmentConfig;
            _view.SetSlot(i, instance == null ? SlotName(i) : string.Empty, component?.Icon, ready && allowed, _slot == i,
                instance != null ? ComponentInfo(instance, component, ship.CurrentFuel) : null,
                instance?.InstanceId, empty: instance == null, equipmentName: component?.DisplayName ?? SlotName(i),
                durability: Durability(instance), level: component?.Level ?? 0, levelColor: LevelColor(component?.Level ?? 1));
        }

        for (int i = ShipLoadoutRules.FirstWeaponSlot; i < ShipLoadoutRules.TotalSlots; i++)
        {
            bool allowed = SlotAvailable(hull, i);
            var weapon = ShipLoadoutRules.Weapon(ship, i - ShipLoadoutRules.FirstWeaponSlot);
            var config = _config.GetWeaponConfigById(weapon?.WeaponConfigId);
            _view.SetSlot(i, weapon == null ? SlotName(i) : string.Empty, config?.Icon, ready && allowed, _slot == i,
                weapon != null ? WeaponInfo(weapon, config) : null, weapon?.InstanceId, empty: weapon == null, equipmentName: config?.DisplayName ?? SlotName(i),
                durability: Durability(weapon), level: config?.Level ?? 0, levelColor: LevelColor(config?.Level ?? 1));
        }
    }

    private void BuildChoices(ShipRuntimeData ship, MarketRuntimeData market, bool ready)
    {
        _choices.Clear();
        if (!ready) return;
        if (_slot == ShipLoadoutRules.HullSlot)
        {
            if (!_warehouse) return;
            foreach (var hull in market.PersonalHulls)
            {
                var config = _market.GetHullConfig(hull?.ConfigId);
                if (hull == null || config?.Hull == null) continue;
                AddChoice(hull.InstanceId, config.DisplayName, config.Icon,
                    WithDescription(config.Description, $"Вместимость трюма {hull.CargoCapacity}"),
                    (hull.CurrentDurability, hull.MaximumDurability), hull.CurrentDurability > 0, config.Level);
            }
        }
        else if (_slot >= ShipLoadoutRules.FirstWeaponSlot)
        {
            foreach (var weapon in _warehouse ? market.PersonalEquipment : ship.CargoEquipment)
            {
                if (weapon == null || weapon.IsComponent) continue;
                var config = _config.GetWeaponConfigById(weapon.WeaponConfigId);
                if (config != null)
                    AddChoice(weapon.InstanceId, config.DisplayName, config.Icon, WeaponInfo(weapon, config), Durability(weapon), level: config.Level);
            }
        }
        else
        {
            var slot = (ShipComponentSlot)(_slot - ShipLoadoutRules.FirstComponentSlot);
            foreach (var item in _warehouse ? market.PersonalEquipment : ship.CargoEquipment)
            {
                if (item == null || !item.IsComponent ||
                    _config.GetItemConfigById(item.ComponentConfigId) is not ShipEquipmentConfig component || component.Slot != slot)
                    continue;
                AddChoice(item.InstanceId, component.DisplayName, component.Icon, ComponentInfo(item, component), Durability(item), level: component.Level);
            }
        }
    }

    private void AddChoice(string id, string title, Sprite icon, string info, (int Current, int Maximum) durability, bool canInstall = true, int level = 0)
    {
        _choices.Add(new InventoryChoice { Id = id, Title = title, Icon = icon, Info = info, Durability = durability, CanInstall = canInstall, Level = level });
    }

    private Color LevelColor(int level) => _config.GameVisualConfig?.GetEquipmentLevelColor(level) ?? Color.white;

    private static (int Current, int Maximum) Durability(SystemNpcWeaponRuntimeState item) =>
        (item?.CurrentDurability ?? 0, item?.MaximumDurability ?? 0);

    internal static string WithDescription(string description, string details) =>
        string.IsNullOrWhiteSpace(description) ? details : description.Trim() + "\n\n" + details;

    internal static string CargoSpaceLine(int size) => $"Занимает места в трюме: {Mathf.Max(1, size)}";

    internal static string ComponentInfo(SystemNpcWeaponRuntimeState item, ShipEquipmentConfig component, int? installedFuel = null)
    {
        var stats = item.GetComponentStats(component);
        string details = component?.Slot switch
        {
            ShipComponentSlot.Engine => $"Скорость: {stats.Speed:0.##}\nДальность: {stats.EngineRange:0.##}",
            ShipComponentSlot.FuelTank => $"Топливо: {installedFuel ?? item.StoredFuel} / {stats.FuelCapacity}",
            ShipComponentSlot.Radar => $"Дальность обнаружения: {stats.RadarRange:0.##}",
            ShipComponentSlot.Scanner => $"Дальность сканирования: {stats.ScannerRange:0.##}",
            ShipComponentSlot.RepairDroid => $"Восстановление за цикл: {stats.RepairPerCycle}",
            ShipComponentSlot.Grabber => $"Грузоподъёмность: {stats.Strength}\nДальность захвата: {stats.Range:0.##}",
            ShipComponentSlot.ShieldGenerator => $"Щит: {stats.ShieldCapacity}",
            _ => string.Empty
        };
        int cargoSize = item.RolledStats.CargoSize > 0 ? item.RolledStats.CargoSize : stats?.CargoSize ?? 1;
        return WithDescription(component?.Description, details + "\n" + CargoSpaceLine(cargoSize));
    }

    internal static string WeaponInfo(SystemNpcWeaponRuntimeState weapon, WeaponConfig config)
    {
        var stats = weapon.RolledStats;
        int cargo = stats.CargoSize > 0 ? stats.CargoSize : config?.CargoSize ?? 1;
        var lines = MarketScreenRules2A.WeaponDetails(stats.Range, stats.Damage, stats.ShotCount, cargo);
        return WithDescription(config?.Description, lines.Range + "\n" + lines.Damage + "\n" + lines.Shots + "\n" + CargoSpaceLine(cargo));
    }

    private bool SlotAvailable(AllyConfig hull, int index)
    {
        if (index == ShipLoadoutRules.HullSlot) return hull != null;
        if (index >= ShipLoadoutRules.FirstWeaponSlot)
            return index - ShipLoadoutRules.FirstWeaponSlot < ShipLoadoutRules.AvailableWeapons(hull, _market.GetHullConfig(_hangar.GetActiveShipState()?.InstalledHull?.ConfigId));
        return ShipLoadoutRules.Supports(hull, (ShipComponentSlot)(index - ShipLoadoutRules.FirstComponentSlot),
            _market.GetHullConfig(_hangar.GetActiveShipState()?.InstalledHull?.ConfigId));
    }

    private static bool IsOccupied(ShipRuntimeData ship, int index)
    {
        if (index == ShipLoadoutRules.HullSlot) return ship != null;
        if (index >= ShipLoadoutRules.FirstWeaponSlot)
            return ShipLoadoutRules.Weapon(ship, index - ShipLoadoutRules.FirstWeaponSlot) != null;
        return !string.IsNullOrEmpty(ShipLoadoutRules.ComponentId(ship, (ShipComponentSlot)(index - ShipLoadoutRules.FirstComponentSlot)));
    }

    internal static string SlotName(int index)
    {
        if (index == ShipLoadoutRules.HullSlot) return "Корпус";
        if (index >= ShipLoadoutRules.FirstWeaponSlot)
            return "Оружие";
        return ((ShipComponentSlot)(index - ShipLoadoutRules.FirstComponentSlot)) switch
        {
            ShipComponentSlot.Engine => "Двигатель",
            ShipComponentSlot.FuelTank => "Топливный бак",
            ShipComponentSlot.Radar => "Радар",
            ShipComponentSlot.Scanner => "Сканер",
            ShipComponentSlot.RepairDroid => "Ремонтный дроид",
            ShipComponentSlot.Grabber => "Захват",
            ShipComponentSlot.ShieldGenerator => "Генератор поля",
            _ => string.Empty
        };
    }
}
