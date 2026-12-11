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
    private bool AtTradeOrigin => !string.IsNullOrEmpty(Player?.CurrentPlanetId) &&
        Player.CurrentSystemId == Progress?.StationSystemId && Player.CurrentPlanetId == Tutorial?.TradeOrigin?.Id;
    private bool AtTradeDestination => TradeSystem != null &&
        Player?.CurrentSystemId == TradeSystem.Id && Player.CurrentPlanetId == Tutorial?.TradeDestination?.Id;
    private IServiceRegistry Registry => Bootstrapper.Instance.ServiceRegistry;

    public string TradeOriginName => Tutorial?.TradeOrigin?.DisplayName ?? string.Empty;
    public string TradeDestinationName => Tutorial?.TradeDestination?.DisplayName ?? string.Empty;
    public string TradeSystemName => TradeSystem?.DisplayName ?? string.Empty;
    public string TutorialTradeSystemId => TradeSystem?.Id;
    public string TutorialTradePlanetId => Tutorial?.TradeDestination?.Id;
    public bool IsTutorialTradeGalaxy => Step == StartingPathStep.TradeJump && Player.CurrentSystemId == Progress.StationSystemId;
    public bool TutorialTradeSystemSelected => IsTutorialTradeGalaxy && Progress.TutorialTradeSystemSelected;
    public bool ShouldGuideTradeGalaxy => IsTutorialTradeGalaxy && CurrentStory.Cue == default;
    public bool ShouldResumeTradeJumpFlight => ShouldGuideTradeGalaxy &&
        Registry.Get<ISystemTravelService>().State is { Status: SystemTravelStatus.Flying } travel &&
        travel.Destination is { Type: TravelDestinationType.SystemExit } exit &&
        exit.ToSystemId == TutorialTradeSystemId;
    private bool IsTradePlanetSelection => Step == StartingPathStep.SellTradeCargo && Player.CurrentSystemId == TutorialTradeSystemId &&
        string.IsNullOrEmpty(Player.CurrentPlanetId) && string.IsNullOrEmpty(Player.CurrentStationId) && CurrentStory.Cue == default;
    public bool ShouldResumeTradePlanetFlight => IsTradePlanetSelection &&
        Registry.Get<ISystemTravelService>().State is { Status: SystemTravelStatus.Flying } travel &&
        travel.Destination?.PlanetId == TutorialTradePlanetId;
    public bool ShouldGuideTradePlanets => IsTradePlanetSelection && !ShouldResumeTradePlanetFlight;
    public bool IsReconReturnInSpace => Step == StartingPathStep.Recon && HasActiveRecon &&
        ReconScanned && IsInTrainingSpace();
    public bool IsFlyingToReconReward => IsReconReturnInSpace &&
        Registry.Get<ISystemTravelService>().State is { Status: SystemTravelStatus.Flying } travel &&
        travel.Destination?.PlanetId == TutorialTradePlanetId;
    public bool ShouldGuideReconReturn => IsReconReturnInSpace && CurrentStory.Cue == default &&
        !IsFlyingToReconReward;
    public bool ShouldHighlightReconReward => Step == StartingPathStep.Recon && AtTradeDestination && ReconScanned;
    public bool ShouldRestoreTradePlanetList => ShouldGuideTradePlanets && Progress.TutorialTradePlanetListOpened;
    public bool ShouldGuideTradeSale => Step == StartingPathStep.SellTradeCargo && AtTradeDestination && CurrentStory.Cue == default;
    public bool ShouldRestoreTradeMarket => ShouldGuideTradeSale && Progress.TutorialTradeMarketOpened;
    public int TutorialTradeSaleQuantity => ShouldGuideTradeSale ? Progress.TutorialTradeSaleQuantity : 0;
    public int TutorialTradeLotSize => Progress?.TradeQuantity ?? 0;

    public void ObserveTutorialTradeSaleQuantity(int quantity)
    {
        if (!ShouldGuideTradeSale || Progress.TutorialTradeSaleQuantity == quantity) return;
        Progress.TutorialTradeSaleQuantity = quantity;
        RequestPathSave();
    }

    public void ObserveTutorialTradeSystemSelected(bool selected)
    {
        if (!IsTutorialTradeGalaxy || Progress.TutorialTradeSystemSelected == selected) return;
        Progress.TutorialTradeSystemSelected = selected;
        RequestPathSave();
    }

    public void ObserveTradePlanetListOpened()
    {
        if (!ShouldGuideTradePlanets || Progress.TutorialTradePlanetListOpened) return;
        Progress.TutorialTradePlanetListOpened = true;
        RequestPathSave();
    }

    internal void ResetTradePlanetChoiceOnLoad()
    {
        if (!IsTradePlanetSelection) return;

        Progress.TutorialTradePlanetListOpened = false;
        var travel = Registry.Get<ISystemTravelService>();
        if (travel.State?.Destination is { Type: TravelDestinationType.Planet } destination &&
            destination.PlanetId == TutorialTradePlanetId)
            travel.CancelTravel();
    }

    public string TutorialCommodityId => !string.IsNullOrEmpty(Progress?.TradeCommodityId)
        ? Progress.TradeCommodityId
        : Progress?.TradeQuantity > 0 ? "item_ore_01" : Tutorial?.TradeCommodity?.Id;
    public string CommodityName => _config.GetItemConfigById(TutorialCommodityId)?.DisplayName ?? string.Empty;
    public bool CanShopForTutorialFood => Step == StartingPathStep.BuyTradeCargo && AtTradeOrigin &&
        Progress.SeenStory?.Contains(StartingPathStoryCue.MarketAdvice) == true;
    public bool ShouldHighlightTutorialMarket => CanShopForTutorialFood && CurrentStory.Cue == default;
    public bool ShouldRestoreTutorialMarket => ShouldHighlightTutorialMarket && Progress.TutorialMarketOpened;
    public bool ShouldRestoreTutorialGoodsFilter => ShouldRestoreTutorialMarket && Progress.TutorialMarketGoodsSelected;
    public bool ShouldRestoreTutorialFoodSelection => ShouldRestoreTutorialGoodsFilter && Progress.TutorialMarketFoodSelected;
    public int TutorialMarketPurchaseQuantity => ShouldRestoreTutorialFoodSelection ? Progress.TutorialMarketPurchaseQuantity : 0;

    public void ObserveTutorialMarketOpened()
    {
        if (ShouldGuideTradeSale && !Progress.TutorialTradeMarketOpened)
        {
            Progress.TutorialTradeMarketOpened = true;
            RequestPathSave();
        }
        if (!ShouldHighlightTutorialMarket || Progress.TutorialMarketOpened) return;
        Progress.TutorialMarketOpened = true;
        RequestPathSave();
    }

    public void ObserveTutorialGoodsFilter(bool selected)
    {
        if (!ShouldRestoreTutorialMarket || Progress.TutorialMarketGoodsSelected == selected) return;
        Progress.TutorialMarketGoodsSelected = selected;
        if (!selected)
        {
            Progress.TutorialMarketFoodSelected = false;
            Progress.TutorialMarketPurchaseQuantity = 0;
        }
        RequestPathSave();
    }

    public void ObserveTutorialFoodSelection(bool selected, int quantity)
    {
        if (!ShouldRestoreTutorialGoodsFilter ||
            (Progress.TutorialMarketFoodSelected == selected && Progress.TutorialMarketPurchaseQuantity == quantity)) return;
        Progress.TutorialMarketFoodSelected = selected;
        Progress.TutorialMarketPurchaseQuantity = quantity;
        RequestPathSave();
    }

    public bool ShouldHighlightTutorialRefuel => Step == StartingPathStep.RefuelForFirstJump && AtTradeOrigin &&
        CurrentStory.Cue == default && Progress.SeenStory?.Contains(StartingPathStoryCue.TradeFuelAdvice) == true;
    public bool IsTutorialPlanetTakeoffLocked =>
        (Step == StartingPathStep.RefuelForFirstJump && AtTradeOrigin) || IsAwaitingReconAcceptance || IsAwaitingTrainingAcceptance;
    public bool ShouldHighlightTutorialPlanetTakeoff => Step == StartingPathStep.OpenTradeGalaxyMap && AtTradeOrigin;
    public bool ShouldRestoreTutorialRefuel => (ShouldHighlightTutorialRefuel || ShouldHighlightTutorialPlanetTakeoff) &&
        Progress.TutorialRefuelOpened;
    public int TutorialRefuelTarget => ShouldHighlightTutorialRefuel ? Progress.TutorialRefuelTarget : 0;

    public void ObserveTutorialRefuelTarget(int target)
    {
        if (!ShouldHighlightTutorialRefuel || target == Progress.TutorialRefuelTarget) return;
        Progress.TutorialRefuelTarget = target;
        RequestPathSave();
    }

    public bool IsPlanetMarketLocked => Step != StartingPathStep.None &&
        (AreSystemMapActionsLocked || Step is StartingPathStep.FirstDelivery or StartingPathStep.FirstDeliveryCompleted ||
            (Step == StartingPathStep.BuyTradeCargo && !CanShopForTutorialFood));
    public bool IsPlanetRefuelLocked => Step != StartingPathStep.None &&
        (AreSystemMapActionsLocked || Step is StartingPathStep.FirstDelivery or StartingPathStep.FirstDeliveryCompleted or
            StartingPathStep.BuyTradeCargo ||
            (Step == StartingPathStep.RefuelForFirstJump && !ShouldHighlightTutorialRefuel));
    public int JumpFuelRequired => Tutorial?.TradeRoute != null && Progress != null
        ? Tutorial.TradeRoute.GetFuelCost(_session.State.Galaxy) : 0;
    public bool DroneShieldDown => Progress?.TrainingShieldDown == true;
    public int TrainingAttempts => Progress?.TrainingAttempts ?? 0;

    private void SubscribeLaterEpisodes()
    {
        _events.Subscribe<TravelFinishedEvent>(OnJump);
        _events.Subscribe<SystemTravelCancelledEvent>(_ => ObserveTradeJumpInterrupted());
        _events.Subscribe<DestinationSelectedEvent>(evt =>
        {
            if (evt.DestinationType != TravelDestinationType.SystemExit || evt.TargetSystemId != TutorialTradeSystemId)
                ObserveTradeJumpInterrupted();
        });
        _events.Subscribe<SystemNpcDamagedEvent>(OnTrainingDroneDamaged);
        _events.Subscribe<SystemNpcDestroyedEvent>(OnTrainingNpcDestroyed);
        _events.Subscribe<StationVisitChangedEvent>(OnReturnToBase);
        _events.Subscribe<FuelChangedEvent>(_ => ReconcileFirstJumpRefuel());
        _events.Subscribe<RefuelEnteredEvent>(_ =>
        {
            if (!ShouldHighlightTutorialRefuel || Progress.TutorialRefuelOpened) return;
            Progress.TutorialRefuelOpened = true;
            ReconcileFirstJumpRefuel();
            RequestPathSave();
        });
    }

    private void ObserveTradeJumpInterrupted()
    {
        if (!IsTutorialTradeGalaxy || Progress.TutorialGalaxyMapOpen) return;

        ResetTradeSystemChoice();
        if (Step == StartingPathStep.OpenTradeGalaxyMap)
            RequestPathSave();
    }

    private void ReconcileFirstJumpRefuel()
    {
        if (!ShouldHighlightTutorialRefuel || !Progress.TutorialRefuelOpened ||
            (Player.GetActiveShip()?.CurrentFuel ?? 0) < Mathf.Max(1, JumpFuelRequired)) return;
        SetStep(StartingPathStep.OpenTradeGalaxyMap);
    }

    private bool Paid(string id) => !string.IsNullOrEmpty(id) &&
        _session.State.MissionBlock?.RewardGrantedMissionIds?.Contains(id) == true;

    private bool ActiveMission(string id)
    {
        var mission = _missions.GetMissionById(id);
        return mission != null && MissionLifecycleRules.IsActive(mission.Status);
    }

    public bool IsInterSystemTravelLocked =>
        StartingPathState.IsBeforeShipGrant(Player) ||
        Step is StartingPathStep.InstallWeapon or StartingPathStep.ReturnToReception or StartingPathStep.FirstDelivery or
            StartingPathStep.FirstDeliveryCompleted or StartingPathStep.BuyTradeCargo or StartingPathStep.RefuelForFirstJump or
            StartingPathStep.OpenTradeGalaxyMap;
    public bool CanOpenGalaxyMap => !IsInterSystemTravelLocked || ShouldHighlightGalaxyMap;
    public bool HasActiveRecon => ActiveMission(Progress?.ReconId);
    public bool ReconScanned => _missions.GetMissionById(Progress?.ReconId)?.Status == MissionStatus.ReadyToComplete;
    public bool IsLaterStep
    {
        get
        {
            int step = (int)Step;
            return Step == StartingPathStep.RefuelForFirstJump ||
                (step >= (int)StartingPathStep.BuyTradeCargo && step <= (int)StartingPathStep.FreeFlightBriefing);
        }
    }
    public bool HasLandedAction => Step switch
    {
        StartingPathStep.GalaxyBriefing or StartingPathStep.ClaimSectorMap or StartingPathStep.FreeFlightBriefing => IsAtStartingBase,
        _ => false
    };

    public bool ConfirmLaterStep() => Step switch
    {
        StartingPathStep.GalaxyBriefing => AdvanceAtBase(StartingPathStep.GalaxyBriefing, StartingPathStep.ClaimSectorMap),
        StartingPathStep.ClaimSectorMap => GrantSectorMap(),
        StartingPathStep.FreeFlightBriefing => AdvanceAtBase(StartingPathStep.FreeFlightBriefing, StartingPathStep.Completed),
        _ => false
    };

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
            case StartingPathStep.AcceptRecon when HasActiveRecon:
                SetStep(StartingPathStep.Recon);
                break;
            case StartingPathStep.Recon when Paid(Progress.ReconId):
                RemoveTrainingObject();
                SetStep(StartingPathStep.AcceptTraining);
                break;
        }
    }

    internal void RestoreTradeTutorialOnLoad()
    {
        if (Progress?.Version != StartingPathState.CurrentVersion) return;
        if (Step == StartingPathStep.SecondDelivery)
        {
            bool mapOpened = Progress.FirstJumpFuel > 0 ||
                Progress.SeenStory?.Contains(StartingPathStoryCue.GalaxyMap) == true ||
                Progress.PendingStory?.Contains(StartingPathStoryCue.GalaxyMap) == true;
            bool reachedDestination = TradeSystem is { } destination && Player.CurrentSystemId == destination.Id;
            SetStep(reachedDestination ? StartingPathStep.SellTradeCargo :
                mapOpened ? StartingPathStep.TradeJump : StartingPathStep.OpenTradeGalaxyMap, save: false);
        }

        string retiredMissionId = Progress.SecondDeliveryId;
        if (string.IsNullOrEmpty(retiredMissionId)) return;
        if (ActiveMission(retiredMissionId) && !_missions.CancelMission(retiredMissionId)) return;
        var missions = _session.State.MissionBlock;
        missions?.AvailableMissions?.RemoveAll(mission => mission?.MissionRuntimeId == retiredMissionId);
        missions?.OffersByPlanet_List?.RemoveAll(offer => offer?.OfferedMission?.MissionRuntimeId == retiredMissionId);
        if (missions?.OffersByPlanet != null)
            foreach (var planetId in missions.OffersByPlanet.Where(pair =>
                pair.Value?.OfferedMission?.MissionRuntimeId == retiredMissionId).Select(pair => pair.Key).ToArray())
                missions.OffersByPlanet.Remove(planetId);
        Progress.SecondDeliveryId = null;
    }

    private void OnJump(TravelFinishedEvent evt)
    {
        if (Step == StartingPathStep.TradeJump && evt.Success && evt.ToSystemId == TradeSystem?.Id)
        {
            Progress.TutorialGalaxyMapOpen = false;
            SetStep(StartingPathStep.SellTradeCargo, save: false);
            RecordStory(StartingPathStoryCue.FirstJump);
            RecordStory(StartingPathStoryCue.TradePlanets);
        }
    }

    private bool IsTutorialCargo(string itemId) => !string.IsNullOrEmpty(itemId) && itemId == TutorialCommodityId;

    public long QuoteTutorialPurchase(string itemId, int quantity, long ordinaryTotal)
    {
        bool discountActive = CanShopForTutorialFood || (AtTradeOrigin &&
            Step is StartingPathStep.RefuelForFirstJump or StartingPathStep.OpenTradeGalaxyMap or
                StartingPathStep.TradeJump or StartingPathStep.SellTradeCargo);
        return discountActive && itemId == Tutorial?.TradeCommodity?.Id ? 5L * quantity : ordinaryTotal;
    }

    private bool IsBuyingTutorialCargo(string itemId, bool buy, bool warehouse) =>
        buy && !warehouse && AtTradeOrigin && IsTutorialCargo(itemId) && (Step == StartingPathStep.BuyTradeCargo ||
            ((Step is StartingPathStep.OpenTradeGalaxyMap or StartingPathStep.TradeJump or StartingPathStep.SellTradeCargo) && CargoQuantity(itemId) == 0));

    private int CargoQuantity(string itemId) => Player?.GetActiveShip()?.Cargo?.GetTradeableQuantity(itemId) ?? 0;

    public EconomyErrorCode ValidateTutorialTrade(string itemId, int quantity, long total, bool buy, bool warehouse)
    {
        if (buy && warehouse && CanShopForTutorialFood && IsTutorialCargo(itemId))
            return EconomyErrorCode.NotEnoughCargoSpace;
        if (!buy && !warehouse && IsTutorialCargo(itemId) && AtTradeDestination && Step == StartingPathStep.SellTradeCargo &&
            Progress.TradeQuantity > 0 && quantity > Progress.TradeQuantity) return EconomyErrorCode.InvalidQuantity;
        if (buy && !warehouse && IsShoppingForUpgrade &&
            _config.GetItemConfigById(itemId) is ShipEquipmentConfig && total + ReturnFuelReserve() > Player.Credits)
            return EconomyErrorCode.NotEnoughCredits;
        if (!IsBuyingTutorialCargo(itemId, buy, warehouse)) return EconomyErrorCode.None;
        if ((long)quantity * _config.GetItemConfigById(itemId).CargoSize > Registry.Get<IInventoryService>().GetFreeCargo())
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
            ((Step is StartingPathStep.OpenTradeGalaxyMap or StartingPathStep.TradeJump or StartingPathStep.SellTradeCargo) && CargoQuantity(itemId) == quantity)) &&
            AtTradeOrigin && IsTutorialCargo(itemId))
        {
            Progress.TradeCommodityId = itemId;
            Progress.TradeQuantity = quantity;
            Progress.TradeCost = total;
            Progress.TradeRevenue = 0;
            if (Step == StartingPathStep.BuyTradeCargo) SetStep(StartingPathStep.RefuelForFirstJump, save: false);
        }
        else if (!buy && Step == StartingPathStep.SellTradeCargo && AtTradeDestination && IsTutorialCargo(itemId) &&
            Progress.TradeQuantity > 0)
        {
            // A valid sale of a part of the tutorial batch is enough to teach the operation.
            Progress.TradeCost = (int)(((long)Progress.TradeCost * Math.Min(quantity, Progress.TradeQuantity) +
                Progress.TradeQuantity - 1) / Progress.TradeQuantity);
            Progress.TradeRevenue = total;
            SetStep(StartingPathStep.TradeEpisodeComplete, save: false);
        }
        else if (!buy && Step == StartingPathStep.SellTrainingLoot && AtServicePlanet &&
            itemId == Tutorial.FirstDeliveryCargo?.Id)
            SetStep(StartingPathStep.BuyUpgrade, save: false);
    }

    private bool AtServicePlanet => !string.IsNullOrEmpty(Player?.CurrentPlanetId) &&
        Player.CurrentSystemId == TradeSystem?.Id && _config.GetPlanetConfigById(Player.CurrentPlanetId)?.IsInhabited == true;

    public bool IsShoppingForUpgrade => Step == StartingPathStep.BuyUpgrade && AtServicePlanet;

    public bool CanBuyTutorialUpgrade(int price) =>
        !IsShoppingForUpgrade || price + ReturnFuelReserve() <= Player.Credits;

    public void ObserveEquipmentTrade(SystemNpcWeaponRuntimeState equipment, bool buy, bool warehouse)
    {
        if (warehouse || !AtServicePlanet || equipment == null) return;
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
