using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class StartingPathService
{
    private PlayerState Player => _session.State?.Player;
    private StartingPathState Progress => Player?.StartingPath;
    private NewGameConfig Tutorial => _config.NewGameConfig;
    private StarSystemConfig TradeSystem => Tutorial?.TradeRoute?.GetOtherSystem(Progress?.StationSystemId);
    private bool AtTradeOrigin => Player?.CurrentPlanetId == Tutorial?.TradeOrigin?.Id && !string.IsNullOrEmpty(Player?.CurrentPlanetId);
    private bool AtTradeDestination => Player?.CurrentPlanetId == Tutorial?.TradeDestination?.Id && !string.IsNullOrEmpty(Player?.CurrentPlanetId);
    private IServiceRegistry Registry => Bootstrapper.Instance.ServiceRegistry;

    public string TradeOriginName => Tutorial?.TradeOrigin?.DisplayName ?? string.Empty;
    public string TradeDestinationName => Tutorial?.TradeDestination?.DisplayName ?? string.Empty;
    public string TradeSystemName => TradeSystem?.DisplayName ?? string.Empty;
    public string CommodityName => Tutorial?.TradeCommodity?.DisplayName ?? string.Empty;
    public int TradeRevenue => Progress?.TradeRevenue ?? 0;
    public int TradeProfit => TradeRevenue - (Progress?.TradeCost ?? 0);
    public int JumpFuelSpent => Progress?.FirstJumpFuel ?? 0;
    public int JumpFuelRequired => Tutorial?.TradeRoute != null && Progress != null
        ? Tutorial.TradeRoute.GetFuelCost(_session.State.Galaxy) : 0;
    public bool DroneShieldDown => Progress?.TrainingShieldDown == true;
    public int TrainingAttempts => Progress?.TrainingAttempts ?? 0;

    private void SubscribeLaterEpisodes()
    {
        _events.Subscribe<TravelFinishedEvent>(OnJump);
        _events.Subscribe<SystemNpcDestroyedEvent>(OnTrainingNpcDestroyed);
        _events.Subscribe<StationVisitChangedEvent>(OnReturnToBase);
    }

    private bool Paid(string id) => !string.IsNullOrEmpty(id) &&
        _session.State.MissionBlock?.RewardGrantedMissionIds?.Contains(id) == true;

    private bool ActiveMission(string id)
    {
        var mission = _missions.GetMissionById(id);
        return mission != null && MissionLifecycleRules.IsActive(mission.Status);
    }

    public bool HasActiveSecondDelivery => ActiveMission(Progress?.SecondDeliveryId);
    public bool HasActiveRecon => ActiveMission(Progress?.ReconId);
    public bool ReconScanned => (_missions.GetMissionById(Progress?.ReconId)?.Objective?.CurrentAmount ?? 0) > 0;
    public bool IsLaterStep
    {
        get
        {
            int step = (int)Step;
            return step >= (int)StartingPathStep.BuyTradeCargo && step <= (int)StartingPathStep.FreeFlightBriefing;
        }
    }
    public bool HasLandedAction => Step switch
    {
        StartingPathStep.SecondDelivery => AtTradeOrigin && !HasActiveSecondDelivery,
        StartingPathStep.AcceptRecon or StartingPathStep.AcceptTraining => AtTradeDestination,
        StartingPathStep.Recon => AtTradeDestination && !HasActiveRecon,
        StartingPathStep.GalaxyBriefing or StartingPathStep.ClaimSectorMap or StartingPathStep.FreeFlightBriefing => IsAtStartingBase,
        _ => false
    };

    public bool ConfirmLaterStep() => Step switch
    {
        StartingPathStep.SecondDelivery => AcceptSecondDelivery(),
        StartingPathStep.AcceptRecon or StartingPathStep.Recon => AcceptRecon(),
        StartingPathStep.AcceptTraining => BeginTraining(),
        StartingPathStep.GalaxyBriefing => AdvanceAtBase(StartingPathStep.GalaxyBriefing, StartingPathStep.ClaimSectorMap),
        StartingPathStep.ClaimSectorMap => GrantSectorMap(),
        StartingPathStep.FreeFlightBriefing => AdvanceAtBase(StartingPathStep.FreeFlightBriefing, StartingPathStep.Completed),
        _ => false
    };

    private bool AcceptSecondDelivery()
    {
        if (!AtTradeOrigin || HasActiveSecondDelivery || Paid(Progress.SecondDeliveryId)) return false;
        var target = TradeSystem;
        var template = Tutorial.FirstDeliveryTemplate;
        var item = Tutorial.FirstDeliveryCargo;
        var planet = Tutorial.TradeDestination;
        if (target == null || template == null || item == null || planet?.IsInhabited != true ||
            !Registry.Get<IRouteService>().IsRouteUnlocked(Tutorial.TradeRoute.Id)) return false;
        var mission = _missions.GetMissionById(Progress.SecondDeliveryId);
        if (mission?.Status != MissionStatus.Available)
        {
            Progress.SecondDeliveryId = "starting_path_m02_" + Guid.NewGuid().ToString("N");
            mission = new MissionInstanceData
            {
                MissionRuntimeId = Progress.SecondDeliveryId, TemplateId = template.Id,
                Title = "Попутный груз", Description = "Доставьте запасные части на планету «" + planet.DisplayName + "».",
                SourceSystemId = Progress.StationSystemId, SourcePlanetId = Tutorial.TradeOrigin.Id,
                TargetSystemId = target.Id, TargetPlanetId = planet.Id,
                MissionType = MissionType.Delivery, Status = MissionStatus.Available,
                OutcomeTexts = template.OutcomeTexts,
                Reward = new MissionRewardData
                {
                    Credits = DeliveryMissionTargetSelector.CalculateCredits(JumpFuelRequired, template.FuelRewardDeflator),
                    Xp = template.XpRewardMin
                },
                Objective = new MissionObjectiveData
                {
                    TargetSystemId = target.Id, RequiredAmount = 1, MissionCargoItemId = item.Id,
                    MissionCargoAmount = 1, MissionCargoVolume = item.CargoSize, DeliveryFuelCost = JumpFuelRequired
                }
            };
            AddOffer(mission);
        }
        bool accepted = _missions.AcceptMission(mission.MissionRuntimeId);
        if (accepted) RecordStory(StartingPathStoryCue.SecondCargoLoaded, save: true);
        return accepted;
    }

    private void AddOffer(MissionInstanceData mission)
    {
        var offers = new List<MissionInstanceData>(_missions.GetAvailableMissions()) { mission };
        _missions.SetAvailableMissions(offers);
    }

    private void ReconcileLaterEpisodes()
    {
        switch (Step)
        {
            case StartingPathStep.FirstDeliveryCompleted:
                SetStep(StartingPathStep.BuyTradeCargo);
                break;
            case StartingPathStep.SecondDelivery when Paid(Progress.SecondDeliveryId):
                SetStep(StartingPathStep.SellTradeCargo);
                break;
            case StartingPathStep.Recon when Paid(Progress.ReconId):
                RemoveTrainingObject();
                SetStep(StartingPathStep.AcceptTraining);
                break;
        }
    }

    private void OnJump(TravelFinishedEvent evt)
    {
        if (Step == StartingPathStep.SecondDelivery && evt.Success &&
            evt.FromSystemId == Progress.StationSystemId && evt.ToSystemId == TradeSystem?.Id)
        {
            Progress.FirstJumpFuel = evt.FuelSpent;
            RecordStory(StartingPathStoryCue.FirstJump);
            RequestPathSave();
        }
    }

    private bool IsTutorialCargo(string itemId) => itemId == Tutorial?.TradeCommodity?.Id;

    private bool IsBuyingTutorialCargo(string itemId, bool buy, bool warehouse) =>
        buy && !warehouse && AtTradeOrigin && IsTutorialCargo(itemId) && (Step == StartingPathStep.BuyTradeCargo ||
            ((Step is StartingPathStep.SecondDelivery or StartingPathStep.SellTradeCargo) && CargoQuantity(itemId) == 0));

    private int CargoQuantity(string itemId) => Player?.GetActiveShip()?.Cargo?.GetTradeableQuantity(itemId) ?? 0;

    public EconomyErrorCode ValidateTutorialTrade(string itemId, int quantity, long total, bool buy, bool warehouse)
    {
        if (!buy && !warehouse && IsTutorialCargo(itemId) && AtTradeDestination && Step == StartingPathStep.SellTradeCargo &&
            Progress.TradeQuantity > 0 && quantity > Progress.TradeQuantity) return EconomyErrorCode.InvalidQuantity;
        if (buy && !warehouse && IsShoppingForUpgrade &&
            _config.GetItemConfigById(itemId) is ShipEquipmentConfig && total + ReturnFuelReserve() > Player.Credits)
            return EconomyErrorCode.NotEnoughCredits;
        if (!IsBuyingTutorialCargo(itemId, buy, warehouse)) return EconomyErrorCode.None;
        int reservedCargo = Paid(Progress.SecondDeliveryId) || HasActiveSecondDelivery ? 0 : Tutorial.FirstDeliveryCargo.CargoSize;
        if ((long)quantity * Tutorial.TradeCommodity.CargoSize + reservedCargo > Registry.Get<IInventoryService>().GetFreeCargo())
            return EconomyErrorCode.NotEnoughCargoSpace;
        if (total + ReturnFuelReserve() > Player.Credits) return EconomyErrorCode.NotEnoughCredits;
        return EconomyErrorCode.None;
    }

    private long ReturnFuelReserve() => (long)Math.Max(0, JumpFuelRequired * 2 - (Player.GetActiveShip()?.CurrentFuel ?? 0)) *
        Math.Max(0, Registry.Get<IRefuelService>().GetFuelUnitPrice());

    public long QuoteTutorialSale(string itemId, int quantity, long ordinaryTotal)
    {
        if (!AtTradeDestination || !IsTutorialCargo(itemId) || Step != StartingPathStep.SellTradeCargo ||
            Progress.TradeQuantity <= 0 || ordinaryTotal <= 0) return ordinaryTotal;
        int protectedQuantity = Math.Min(Progress.TradeQuantity, quantity);
        long minimumUnitPrice = ((long)Progress.TradeCost + Progress.TradeQuantity - 1) / Progress.TradeQuantity + 1;
        return Math.Max(ordinaryTotal, minimumUnitPrice * protectedQuantity);
    }

    public void ObserveCommodityTrade(string itemId, int quantity, int total, bool buy, bool warehouse)
    {
        if (warehouse) return;
        if (buy && (Step == StartingPathStep.BuyTradeCargo ||
            ((Step is StartingPathStep.SecondDelivery or StartingPathStep.SellTradeCargo) && CargoQuantity(itemId) == quantity)) &&
            AtTradeOrigin && IsTutorialCargo(itemId))
        {
            Progress.TradeQuantity = quantity;
            Progress.TradeCost = total;
            Progress.TradeRevenue = 0;
            if (Step == StartingPathStep.BuyTradeCargo) SetStep(StartingPathStep.SecondDelivery, save: false);
        }
        else if (!buy && Step == StartingPathStep.SellTradeCargo && AtTradeDestination && IsTutorialCargo(itemId) &&
            Progress.TradeQuantity > 0)
        {
            // A valid sale of a part of the tutorial batch is enough to teach the operation.
            Progress.TradeCost = (int)(((long)Progress.TradeCost * Math.Min(quantity, Progress.TradeQuantity) +
                Progress.TradeQuantity - 1) / Progress.TradeQuantity);
            Progress.TradeRevenue = total;
            SetStep(StartingPathStep.AcceptRecon, save: false);
        }
        else if (!buy && Step == StartingPathStep.SellTrainingLoot && AtTradeDestination &&
            itemId == Tutorial.FirstDeliveryCargo?.Id)
            SetStep(StartingPathStep.BuyUpgrade, save: false);
    }

    public bool IsShoppingForUpgrade => Step == StartingPathStep.BuyUpgrade && AtTradeDestination;

    public bool CanBuyTutorialUpgrade(int price) =>
        !IsShoppingForUpgrade || price + ReturnFuelReserve() <= Player.Credits;

    public void ObserveEquipmentTrade(SystemNpcWeaponRuntimeState equipment, bool buy, bool warehouse)
    {
        if (warehouse || !AtTradeDestination || equipment == null) return;
        if (!buy && Step == StartingPathStep.SellTrainingLoot && equipment.InstanceId == TrophyId(1))
            SetStep(StartingPathStep.BuyUpgrade, save: false);
        if (!buy && Step == StartingPathStep.InstallUpgrade && equipment.InstanceId == Progress.UpgradeInstanceId)
            SetStep(StartingPathStep.BuyUpgrade, save: false);
        if (!buy || Step != StartingPathStep.BuyUpgrade || !IsActualUpgrade(equipment)) return;
        Progress.UpgradeInstanceId = equipment.InstanceId;
        SetStep(StartingPathStep.InstallUpgrade, save: false);
    }

    public bool IsActualUpgrade(SystemNpcWeaponRuntimeState item)
    {
        var ship = Player?.GetActiveShip();
        if (ship == null || item == null) return false;
        var profile = _config.GetAllyConfigById(ship.AllyConfigId);
        var hull = ShipLoadoutRules.SelectedHull(profile, ship);
        if (!item.IsComponent)
        {
            int slots = ShipLoadoutRules.AvailableWeapons(profile, hull);
            if (slots == 0 || _config.GetWeaponConfigById(item.WeaponConfigId) == null) return false;
            for (int i = 0; i < slots; i++)
            {
                var old = ShipLoadoutRules.Weapon(ship, i);
                if (old == null || old.CurrentDurability <= 0) return true;
                var before = old.RolledStats;
                var after = item.RolledStats;
                if (after.Level > before.Level || after.Range > before.Range ||
                    (long)after.Damage * Math.Max(1, after.ShotCount) > (long)before.Damage * Math.Max(1, before.ShotCount))
                    return true;
            }
            return false;
        }

        if (_config.GetItemConfigById(item.ComponentConfigId) is not ShipEquipmentConfig component ||
            !ShipLoadoutRules.Supports(profile, component.Slot, hull)) return false;
        var installed = ShipLoadoutRules.Component(ship, component.Slot);
        if (installed == null || installed.CurrentDurability <= 0)
            return component.Slot != ShipComponentSlot.FuelTank || item.GetComponentStats(component).FuelCapacity >= JumpFuelRequired;
        var installedConfig = _config.GetItemConfigById(installed.ComponentConfigId) as ShipEquipmentConfig;
        var oldStats = installed.GetComponentStats(installedConfig);
        var newStats = item.GetComponentStats(component);
        if (oldStats == null) return true;
        return component.Slot switch
        {
            ShipComponentSlot.Engine => newStats.Speed > oldStats.Speed,
            ShipComponentSlot.FuelTank => newStats.FuelCapacity > oldStats.FuelCapacity && newStats.FuelCapacity >= JumpFuelRequired,
            ShipComponentSlot.Radar => newStats.RadarRange > oldStats.RadarRange,
            ShipComponentSlot.Scanner => newStats.ScannerRange > oldStats.ScannerRange,
            ShipComponentSlot.RepairDroid => newStats.RepairPerCycle > oldStats.RepairPerCycle,
            ShipComponentSlot.Grabber => newStats.Strength > oldStats.Strength || newStats.Range > oldStats.Range,
            ShipComponentSlot.ShieldGenerator => newStats.ShieldCapacity > oldStats.ShieldCapacity,
            _ => false
        };
    }

    private void ObserveInstalledUpgrade()
    {
        var ship = Player.GetActiveShip();
        string id = Progress.UpgradeInstanceId;
        if (string.IsNullOrEmpty(id)) return;
        if (ship?.InstalledComponents?.Exists(item => item?.InstanceId == id) == true ||
            ship?.InstalledWeapons?.Exists(item => item?.InstanceId == id) == true)
            SetStep(StartingPathStep.ReturnToBase);
    }

    private void OnReturnToBase(StationVisitChangedEvent evt)
    {
        if (evt.Inside && IsAtStartingBase && Step == StartingPathStep.ReturnToBase)
            SetStep(StartingPathStep.GalaxyBriefing);
    }

    private bool GrantSectorMap()
    {
        if (!IsAtStartingBase || Step != StartingPathStep.ClaimSectorMap) return false;
        var galaxy = _session.State.Galaxy;
        var configs = _config.GetAllSectors();
        var first = configs.FirstOrDefault(sector => sector?.Order == 1);
        var second = configs.FirstOrDefault(sector => sector?.Order == 2);
        var runtime = galaxy.Sectors.Find(sector => sector?.SectorId == second?.Id);
        var route = Tutorial.SecondSectorGateway;
        var routeState = galaxy.Routes.Find(item => item?.RouteId == route?.Id);
        var system = route?.GetOtherSystem(Progress.StationSystemId);
        if (first?.Systems == null || second?.Systems == null || runtime == null || routeState == null ||
            !second.Systems.Contains(system) || !galaxy.Sectors.Exists(sector => sector?.SectorId == first.Id && sector.IsUnlocked))
            return false;
        var security = Registry.Get<ISystemSecurityService>();
        if (first.Systems.Any(item => item == null || !security.IsSystemSecured(item.Id))) return false;

        bool shouldNotify = !runtime.IsUnlocked;
        runtime.IsUnlocked = true;
        foreach (var item in second.Systems)
        {
            var discovered = galaxy.Systems.Find(state => state?.SystemId == item?.Id);
            if (discovered != null) discovered.IsDiscovered = true;
        }
        Progress.SectorMapGranted = true;
        SetStep(StartingPathStep.FreeFlightBriefing, save: false);
        try
        {
            Registry.Get<IRouteService>().UnlockRoute(route.Id);
        }
        finally
        {
            if (shouldNotify) _events.PublishSafely(new SectorUnlockedEvent(runtime.SectorId), _ => { });
            RequestPathSave();
        }
        return true;
    }

    private void RequestPathSave() =>
        _events.PublishSafely(new SaveNeedEvent("starting_path_" + Step), _ => { });
}
