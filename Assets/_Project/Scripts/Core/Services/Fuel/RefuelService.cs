using System;
using System.Collections.Generic;

public class RefuelService : IRefuelService, IStoredTankRefuelService
{
    private bool _refueling;

    private readonly IGameSessionService _gameSessionService;
    private readonly SimpleEventBus _eventBus;
    private readonly IRefuelCostProvider _refuelCostProvider;
    private readonly IRefuelAvailabilityProvider
        _refuelAvailabilityProvider;
    private readonly IConfigService _configService;
    private readonly IPlanetMarketService _marketService;

    /// <summary>
    /// Production-конструктор.
    /// Получает зависимости из ServiceRegistry.
    /// </summary>
    public RefuelService()
        : this(
            Bootstrapper.Instance
                .ServiceRegistry
                .Get<IGameSessionService>(),

            Bootstrapper.Instance
                .ServiceRegistry
                .Get<SimpleEventBus>(),

            new RefuelCostProvider(
                () => LocationServicePrices.Price(Bootstrapper.Instance.ServiceRegistry.Get<IConfigService>(), LocationServicePrices.FuelItemId)),

            new PlanetRefuelAvailabilityProvider(),
            Bootstrapper.Instance.ServiceRegistry.Get<IConfigService>(),
            Bootstrapper.Instance.ServiceRegistry.Get<IPlanetMarketService>())
    {
    }

    /// <summary>
    /// Конструктор с явными зависимостями.
    /// Используется для заправки установленного бака без доступа к складу.
    /// </summary>
    public RefuelService(
        IGameSessionService gameSessionService,
        SimpleEventBus eventBus,
        IRefuelCostProvider refuelCostProvider,
        IRefuelAvailabilityProvider refuelAvailabilityProvider)
        : this(gameSessionService, eventBus, refuelCostProvider, refuelAvailabilityProvider, null, null)
    {
    }

    public RefuelService(
        IGameSessionService gameSessionService,
        SimpleEventBus eventBus,
        IRefuelCostProvider refuelCostProvider,
        IRefuelAvailabilityProvider
            refuelAvailabilityProvider,
        IConfigService configService = null,
        IPlanetMarketService marketService = null)
    {
        _gameSessionService =
            gameSessionService ??
            throw new ArgumentNullException(
                nameof(gameSessionService));

        _eventBus =
            eventBus ??
            throw new ArgumentNullException(
                nameof(eventBus));

        _refuelCostProvider =
            refuelCostProvider ??
            throw new ArgumentNullException(
                nameof(refuelCostProvider));

        _refuelAvailabilityProvider =
            refuelAvailabilityProvider ??
            throw new ArgumentNullException(
                nameof(refuelAvailabilityProvider));
        _configService = configService;
        _marketService = marketService;
    }

    public int GetCurrentFuel()
    {
        if (!TryGetPlayer(
                out PlayerState player))
        {
            return 0;
        }

        if (player.PlayerShipState == null)
            return 0;

        var activeShip =
            player.PlayerShipState
                .GetActiveShip();

        if (activeShip == null)
            return 0;

        return activeShip.CurrentFuel;
    }

    public int GetFuelCapacity()
    {
        if (!TryGetPlayer(
                out PlayerState player))
        {
            return 0;
        }

        if (player.PlayerShipState == null)
            return 0;

        var activeShip =
            player.PlayerShipState
                .GetActiveShip();

        if (activeShip == null)
            return 0;

        return activeShip.FuelCapacity;
    }

    public int GetFuelUnitPrice()
    {
        return _refuelCostProvider
            .GetCostPerFuelUnit();
    }

    public bool CanRefuel(int fuelCount)
    {
        RefuelValidation validation =
            ValidateRefuel(fuelCount);

        return validation.ResultType ==
               RefuelResultType.Success;
    }

    public RefuelResult RefuelToFull()
    {
        if (!TryGetPlayer(
                out PlayerState player))
        {
            return RecordFullRefuelFailure(RefuelResult.Create(
                RefuelResultType
                    .MissingPlayerProfile,
                0,
                0,
                0,
                0));
        }

        if (player.PlayerShipState == null)
        {
            return RecordFullRefuelFailure(RefuelResult.Create(
                RefuelResultType
                    .MissingPlayerProfile,
                0,
                0,
                0,
                0));
        }

        var activeShip =
            player.PlayerShipState
                .GetActiveShip();

        if (activeShip == null)
        {
            return RecordFullRefuelFailure(RefuelResult.Create(
                RefuelResultType
                    .MissingActiveShip,
                0,
                0,
                0,
                0));
        }

        if (activeShip.FuelCapacity <= 0)
        {
            return RecordFullRefuelFailure(RefuelResult.Create(
                RefuelResultType
                    .InvalidFuelCapacity,
                0,
                0,
                activeShip.CurrentFuel,
                activeShip.FuelCapacity));
        }

        int missingFuel =
            activeShip.FuelCapacity -
            activeShip.CurrentFuel;

        if (missingFuel <= 0)
        {
            return RecordFullRefuelFailure(RefuelResult.Create(
                RefuelResultType
                    .FuelAlreadyFull,
                0,
                0,
                activeShip.CurrentFuel,
                activeShip.FuelCapacity));
        }

        return Refuel(missingFuel);
    }

    private List<SystemNpcWeaponRuntimeState> StoredEquipment(bool warehouse) => warehouse
        ? _marketService?.CurrentMarket?.PersonalEquipment
        : _gameSessionService.State?.Player?.GetActiveShip()?.CargoEquipment;

    private ShipEquipmentConfig TankConfig(SystemNpcWeaponRuntimeState item) =>
        item?.IsComponent == true && _configService?.GetItemConfigById(item.ComponentConfigId) is ShipEquipmentConfig config &&
        config.Slot == ShipComponentSlot.FuelTank ? config : null;

    public void GetStoredFuelTanks(bool warehouse, List<StoredFuelTank> tanks)
    {
        tanks.Clear();
        var equipment = StoredEquipment(warehouse);
        if (equipment == null) return;
        foreach (var item in equipment)
        {
            var config = TankConfig(item);
            if (config != null)
                tanks.Add(new StoredFuelTank(item, config, Math.Max(0, item.GetComponentStats(config).FuelCapacity)));
        }
    }

    public bool CanRefuelStoredTank(SystemNpcWeaponRuntimeState tank, bool warehouse, int fuelCount) =>
        tank != null && ValidateRefuel(fuelCount, tank, warehouse).ResultType == RefuelResultType.Success;

    public RefuelResult RefuelStoredTank(SystemNpcWeaponRuntimeState tank, bool warehouse, int fuelCount) => tank != null
        ? Refuel(fuelCount, tank, warehouse)
        : RefuelResult.Create(RefuelResultType.RefuelUnavailable, 0, 0, 0, 0);

    public RefuelResult Refuel(int fuelCount) => Refuel(fuelCount, null, false);

    private RefuelResult Refuel(int fuelCount, SystemNpcWeaponRuntimeState tank, bool warehouse)
    {
        if (_refueling) return RefuelResult.Create(RefuelResultType.InvalidFuelCount, 0, 0, GetCurrentFuel(), GetFuelCapacity());
        _refueling = true;
        try
        {
            using (var observation = PlayerAnalyticsSafe.Observe(PlayerAnalyticsAction.Refuel, null, fuelCount))
            {
                RefuelValidation validation =
                    ValidateRefuel(fuelCount, tank, warehouse);

                if (validation.ResultType !=
                    RefuelResultType.Success)
                {
                    return CompleteRefuelObservation(observation, RefuelResult.Create(
                        validation.ResultType,
                        0,
                        validation.TotalPrice,
                        validation.CurrentFuel,
                        validation.FuelCapacity));
                }

                if (!TryGetPlayer(
                        out PlayerState player))
                {
                    return CompleteRefuelObservation(observation, RefuelResult.Create(
                        RefuelResultType
                            .MissingPlayerProfile,
                        0,
                        0,
                        0,
                        0));
                }

                var activeShip =
                    player.PlayerShipState
                        .GetActiveShip();

                if (activeShip == null)
                {
                    return CompleteRefuelObservation(observation, RefuelResult.Create(
                        RefuelResultType
                            .MissingActiveShip,
                        0,
                        0,
                        0,
                        0));
                }

                /*
                 * Все проверки завершены.
                 * Теперь выполняется единое изменение State.
                 */

                player.Credits -=
                    validation.TotalPrice;

                int newFuel = validation.CurrentFuel + fuelCount;
                if (tank == null)
                {
                    activeShip.CurrentFuel = newFuel;
                    _eventBus.PublishSafely(new FuelChangedEvent(newFuel), _ => { });
                }
                else tank.StoredFuel = newFuel;

                _eventBus.PublishSafely(new CreditsChangedEvent(player.Credits), _ => { });

                /*
                 * Refuel является самостоятельной
                 * завершённой транзакцией.
                 */
                _eventBus.PublishSafely(new SaveNeedEvent("refueled"), _ => { });
                AppLog.Info(DebugLogChannel.Economy, "[Refuel] Units=" + fuelCount + " | Total=" + validation.TotalPrice);

                return CompleteRefuelObservation(observation, RefuelResult.Create(
                    RefuelResultType.Success,
                    fuelCount,
                    validation.TotalPrice,
                    newFuel,
                    validation.FuelCapacity));

            }
        }
        finally { _refueling = false; }
    }

    private static RefuelResult CompleteRefuelObservation(PlayerAnalyticsOperation observation, RefuelResult result)
    {
        observation.Complete(result.IsSuccess, result.resultType.ToString(), result.totalPrice);
        return result;
    }

    private static RefuelResult RecordFullRefuelFailure(RefuelResult result)
    {
        using (var observation = PlayerAnalyticsSafe.Observe(PlayerAnalyticsAction.Refuel))
        {
            return CompleteRefuelObservation(observation, result);
        }
    }

    public bool CanConsume(
        int fuelCount,
        out FuelConsumeFailReason reason)
    {
        if (!TryGetPlayer(
                out PlayerState player))
        {
            reason =
                FuelConsumeFailReason
                    .MissingPlayerProfile;

            return false;
        }

        if (player.PlayerShipState == null)
        {
            reason =
                FuelConsumeFailReason
                    .MissingPlayerShipState;

            return false;
        }

        var activeShip =
            player.PlayerShipState
                .GetActiveShip();

        if (activeShip == null)
        {
            reason =
                FuelConsumeFailReason
                    .MissingActiveShip;

            return false;
        }

        if (fuelCount <= 0)
        {
            reason =
                FuelConsumeFailReason
                    .InvalidFuelCount;

            return false;
        }

        if (ShipLoadoutRules.Component(activeShip, ShipComponentSlot.FuelTank) is { CurrentDurability: <= 0 })
        {
            reason = FuelConsumeFailReason.BrokenFuelTank;
            return false;
        }

        if (activeShip.CurrentFuel <
            fuelCount)
        {
            reason =
                FuelConsumeFailReason
                    .NotEnoughFuel;

            return false;
        }

        reason =
            FuelConsumeFailReason.None;

        return true;
    }

    public bool Consume(
        int fuelCount,
        out FuelConsumeFailReason reason)
    {
        if (!CanConsume(
                fuelCount,
                out reason))
        {
            return false;
        }

        if (!TryGetPlayer(
                out PlayerState player))
        {
            reason =
                FuelConsumeFailReason
                    .MissingPlayerProfile;

            return false;
        }

        var activeShip =
            player.PlayerShipState
                .GetActiveShip();

        if (activeShip == null)
        {
            reason =
                FuelConsumeFailReason
                    .MissingActiveShip;

            return false;
        }

        activeShip.CurrentFuel -=
            fuelCount;
        if (activeShip.FuelCapacity > 0)
        {
            double usage = (double)fuelCount / activeShip.FuelCapacity;
            bool fastWear = _gameSessionService is GameSessionService { DebugFastFuelTankWear: true };
            var tank = fastWear ? ShipLoadoutRules.Component(activeShip, ShipComponentSlot.FuelTank) : null;
            int before = tank?.CurrentDurability ?? 0;
            PlayerEquipmentWear.SpendComponent(activeShip, ShipComponentSlot.FuelTank, _configService,
                fastWear ? usage * PlayerEquipmentWear.DebugFuelTankWearMultiplier : usage,
                PlayerEquipmentWear.TankLoads);
            if (tank != null)
                UnityEngine.Debug.Log($"Износ бака ×{PlayerEquipmentWear.DebugFuelTankWearMultiplier:0}. " +
                    $"Топливо: −{fuelCount}. Прочность: {before} → {tank.CurrentDurability}.");
        }

        /*
         * При корректной работе CanConsume
         * отрицательного значения быть не должно.
         */
        if (activeShip.CurrentFuel < 0)
            activeShip.CurrentFuel = 0;

        _eventBus.Publish(
            new FuelChangedEvent(
                activeShip.CurrentFuel));

        /*
         * ВАЖНО:
         *
         * Здесь SaveNeedEvent не публикуется.
         *
         * При межсистемном перелёте владельцем
         * полной транзакции является TravelService2A.
         * Он запросит сохранение после изменения:
         *
         * - Fuel;
         * - CurrentSystemId;
         * - Galaxy.CurrentSystemId;
         * - discovery state;
         * - позиции входа.
         */

        reason =
            FuelConsumeFailReason.None;

        return true;
    }

    private RefuelValidation ValidateRefuel(
        int fuelCount, SystemNpcWeaponRuntimeState tank = null, bool warehouse = false)
    {
        if (!TryGetPlayer(
                out PlayerState player))
        {
            return new RefuelValidation(
                RefuelResultType
                    .MissingPlayerProfile,
                0,
                0,
                0);
        }

        if (player.PlayerShipState == null)
        {
            return new RefuelValidation(
                RefuelResultType
                    .MissingPlayerProfile,
                0,
                0,
                0);
        }

        var activeShip =
            player.PlayerShipState
                .GetActiveShip();

        if (activeShip == null)
        {
            return new RefuelValidation(
                RefuelResultType
                    .MissingActiveShip,
                0,
                0,
                0);
        }

        int currentFuel =
            activeShip.CurrentFuel;

        int fuelCapacity =
            activeShip.FuelCapacity;

        if (tank != null)
        {
            var config = TankConfig(tank);
            if (config == null || StoredEquipment(warehouse)?.Contains(tank) != true)
                return new RefuelValidation(RefuelResultType.RefuelUnavailable, 0, 0, 0);

            fuelCapacity = tank.GetComponentStats(config).FuelCapacity;
            currentFuel = Math.Max(0, tank.StoredFuel);
        }

        if (fuelCount <= 0)
        {
            return new RefuelValidation(
                RefuelResultType
                    .InvalidFuelCount,
                0,
                currentFuel,
                fuelCapacity);
        }

        if (!_refuelAvailabilityProvider
                .IsRefuelAvailable())
        {
            return new RefuelValidation(
                RefuelResultType
                    .RefuelUnavailable,
                0,
                currentFuel,
                fuelCapacity);
        }

        if (fuelCapacity <= 0)
        {
            return new RefuelValidation(
                RefuelResultType
                    .InvalidFuelCapacity,
                0,
                currentFuel,
                fuelCapacity);
        }

        if (currentFuel >= fuelCapacity)
        {
            return new RefuelValidation(
                RefuelResultType
                    .FuelAlreadyFull,
                0,
                currentFuel,
                fuelCapacity);
        }

        int missingFuel =
            fuelCapacity -
            currentFuel;

        if (fuelCount > missingFuel)
        {
            return new RefuelValidation(
                RefuelResultType
                    .FuelCapacityExceeded,
                0,
                currentFuel,
                fuelCapacity);
        }

        int unitPrice =
            _refuelCostProvider
                .GetCostPerFuelUnit();

        if (unitPrice <= 0)
        {
            return new RefuelValidation(
                RefuelResultType
                    .InvalidFuelPrice,
                0,
                currentFuel,
                fuelCapacity);
        }

        long calculatedPrice =
            (long)fuelCount *
            unitPrice;

        if (calculatedPrice >
            int.MaxValue)
        {
            return new RefuelValidation(
                RefuelResultType
                    .InvalidFuelPrice,
                0,
                currentFuel,
                fuelCapacity);
        }

        int totalPrice =
            (int)calculatedPrice;

        if (player.Credits <
            totalPrice)
        {
            return new RefuelValidation(
                RefuelResultType
                    .NotEnoughCredits,
                totalPrice,
                currentFuel,
                fuelCapacity);
        }

        return new RefuelValidation(
            RefuelResultType.Success,
            totalPrice,
            currentFuel,
            fuelCapacity);
    }

    private bool TryGetPlayer(
        out PlayerState player)
    {
        player = null;

        if (_gameSessionService == null)
            return false;

        if (_gameSessionService.State == null)
            return false;

        player =
            _gameSessionService
                .State
                .Player;

        return player != null;
    }

    private readonly struct RefuelValidation
    {
        public RefuelResultType ResultType
        {
            get;
        }

        public int TotalPrice
        {
            get;
        }

        public int CurrentFuel
        {
            get;
        }

        public int FuelCapacity
        {
            get;
        }

        public RefuelValidation(
            RefuelResultType resultType,
            int totalPrice,
            int currentFuel,
            int fuelCapacity)
        {
            ResultType = resultType;
            TotalPrice = totalPrice;
            CurrentFuel = currentFuel;
            FuelCapacity = fuelCapacity;
        }
    }
}
