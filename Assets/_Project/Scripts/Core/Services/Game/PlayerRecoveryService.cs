using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class PlayerRecoveryService
{
    private const int RecoveryWindow = 100;
    private readonly IServiceRegistry _registry;
    private readonly IGameSessionService _session;
    private readonly IConfigService _config;
    private readonly SimpleEventBus _events;
    private readonly NewGameFactory _shipFactory;

    public PlayerRecoveryService()
    {
        _registry = Bootstrapper.Instance.ServiceRegistry;
        _session = _registry.Get<IGameSessionService>();
        _config = _registry.Get<IConfigService>();
        _events = _registry.Get<SimpleEventBus>();
        _shipFactory = new NewGameFactory(_config);
        _events.Subscribe<PlayerShipDestroyedByNpcEvent>(_ =>
        {
            if (!IsPending) return;
            _session.State.Player.ShipRecoveryDeathTick = CurrentTick;
            PauseForRecovery();
        });
        _events.Subscribe<GameDayChangedEvent>(_ => ExpireOffer());
    }

    public bool IsPending => _session.State?.Player?.GetActiveShip() is { CurrentHull: <= 0 } &&
        _registry.Get<StartingPathService>().Step is (StartingPathStep.None or StartingPathStep.Completed);

    public int DiamondCost => Mathf.Max(1, _config.NewGameConfig?.ShipRecoveryDiamondCost ?? 5);
    public int Diamonds => _session.State?.Player?.Diamonds ?? 0;

    private PlayerState Player => _session.State?.Player;
    private StarSystemConfig Home => _config.NewGameConfig?.OpeningSystem ?? _config.NewGameConfig?.StartSystem;
    private int CurrentTick => _registry.Get<IGameTimeService>().CurrentQuantTick;
    private bool HasReservedShip => !string.IsNullOrEmpty(Player?.ShipAwaitingRecovery?.ShipId);
    public string PlayerName => string.IsNullOrWhiteSpace(Player?.PlayerName) ? "Рейнджер" : Player.PlayerName;
    public long TicksRemaining => HasReservedShip
        ? Math.Max(0L, (long)Player.ShipRecoveryDeathTick + RecoveryWindow - CurrentTick) : 0L;
    public bool CanOffer => !IsPending && TicksRemaining > 0 && Home != null &&
        StationLocationRules.IsInside(_session.State, Home);
    public bool ShouldExplain => CanOffer && !Player.ShipRecoveryOfferExplained;
    public bool ShouldPointToButton => CanOffer && Player.ShipRecoveryHintPending;

    public Sprite ReservedShipPortrait
    {
        get
        {
            var ship = Player?.ShipAwaitingRecovery;
            if (string.IsNullOrEmpty(ship?.AllyConfigId)) return null;
            var profile = _config.GetAllyConfigById(ship.AllyConfigId);
            return ShipLoadoutRules.SelectedHull(profile, ship)?.Icon ?? profile?.MapSprite;
        }
    }

    public void PauseForRecovery()
    {
        if (!IsPending) return;
        _registry.Get<IGameTimeService>().SetPaused(true);
        _registry.Get<ISystemTravelService>().CancelTravel();
        _registry.Get<IShipMovementService>().StopImmediately();
        _registry.Get<IPlayerAttackService>().ClearAllCombatUiTargets();
    }

    public bool TryRescue(out string message)
    {
        message = "Корабль уже восстановлен.";
        if (!IsPending) return false;

        var state = _session.State;
        var player = state.Player;
        var previousShip = player.GetActiveShip();
        var config = _config.NewGameConfig;
        var home = Home;
        if (home?.Station == null || state.Galaxy?.Systems == null)
        {
            message = "Пост Первопроходцев сейчас недоступен.";
            return false;
        }

        var profile = config.RangerShipReward ?? config.StarterShipConfig;
        if (profile?.HullGroup == null || config.RangerWeaponReward == null)
        {
            message = "Стартовый корабль недоступен.";
            return false;
        }
        var starter = _shipFactory.CreateShip(profile, Guid.NewGuid().ToString("N"),
            config.StartFuel, 1f, armShip: true, starterWeapon: config.RangerWeaponReward).GetActiveShip();

        var visit = _registry.Get<IStationVisitService>();
        var travel = _registry.Get<ISystemTravelService>();
        var movement = _registry.Get<IShipMovementService>();
        bool docked = visit.TryEnterForRecovery(home.Id, station =>
        {
            travel.CancelTravel();
            movement.StopImmediately();
            player.CurrentSystemId = state.Galaxy.CurrentSystemId = home.Id;
            player.CurrentPlanetId = string.Empty;
            player.SystemMapShipPosition = station.LocalOffset;
            travel.SetCurrentSystem(home.Id);
            travel.SetCurrentPlanet(string.Empty, station.LocalOffset);
            movement.SetPosition(station.LocalOffset);
            _registry.Get<IGalaxyDiscoveryService>().VisitSystem(home.Id);

            if (player.ShipRecoveryDeathTick <= 0) player.ShipRecoveryDeathTick = CurrentTick;
            player.ShipAwaitingRecovery = previousShip;
            player.ShipRecoveryHintPending = false;
            var fleet = player.PlayerShipState;
            fleet.OwnedShips.Remove(previousShip);
            fleet.AddOwnedShip(starter);
            fleet.ActiveShipId = starter.ShipId;
            Publish(new StarSystemEnteredEvent(home.Id));
        });
        if (!docked)
        {
            message = "Пост Первопроходцев сейчас недоступен.";
            return false;
        }
        _registry.Get<IGameTimeService>().SetPaused(true);
        _registry.Get<IMissionService>().ReevaluateActiveMissions("ShipRecoveryRescue");
        Publish(new CurrentSystemEnteredEvent(home.Id));
        PublishShipChanged(starter);
        Publish(new SaveNeedEvent("player_rescued"));
        message = string.Empty;
        return true;
    }

    public void AcknowledgeOffer()
    {
        if (!ShouldExplain) return;
        Player.ShipRecoveryOfferExplained = true;
        Player.ShipRecoveryHintPending = true;
        Publish(new SaveNeedEvent("ship_recovery_offer_explained"));
    }

    public void AcknowledgeHint()
    {
        if (!ShouldPointToButton) return;
        Player.ShipRecoveryHintPending = false;
        Publish(new SaveNeedEvent("ship_recovery_hint_acknowledged"));
    }

    public bool TryReturnShip(out string message)
    {
        message = "Возврат корабля недоступен.";
        if (!CanOffer) return false;
        var player = Player;
        int cost = DiamondCost;
        if (player.Diamonds < cost)
        {
            message = "Недостаточно алмазов.";
            return false;
        }

        var ship = player.ShipAwaitingRecovery;
        RepairShip(ship);
        player.Diamonds -= cost;
        player.PlayerShipState.AddOwnedShip(ship);
        player.PlayerShipState.ActiveShipId = ship.ShipId;
        player.ShipAwaitingRecovery = null;
        player.ShipRecoveryHintPending = false;
        PublishShipChanged(ship);
        Publish(new DiamondsChangedEvent(player.Diamonds));
        Publish(new SaveNeedEvent("ship_recovered"));
        message = string.Empty;
        return true;
    }

    private void ExpireOffer()
    {
        if (IsPending || !HasReservedShip || TicksRemaining > 0) return;
        Player.ShipAwaitingRecovery = null;
        Player.ShipRecoveryHintPending = false;
        _registry.Get<IMissionService>().ReevaluateActiveMissions("ShipRecoveryExpired");
        Publish(new SaveNeedEvent("ship_recovery_expired"));
    }

    private void PublishShipChanged(ShipRuntimeData ship)
    {
        Publish(new ShipRepairedEvent(ship.ShipId));
        Publish(new ShipEquipmentChangedEvent(ship.ShipId));
        Publish(new ShipStatsChangedEvent(ship.ShipId));
    }

    private static void RepairShip(ShipRuntimeData ship)
    {
        ship.CurrentHull = ship.HullCapacity;
        if (ship.InstalledHull != null) ship.InstalledHull.CurrentDurability = ship.InstalledHull.MaximumDurability;
        RepairEquipment(ship.InstalledComponents);
        RepairEquipment(ship.InstalledWeapons);
        RepairEquipment(ship.CargoEquipment);
        var generator = ShipLoadoutRules.Component(ship, ShipComponentSlot.ShieldGenerator);
        ShipLoadoutRules.SetShieldHealth(ship, generator?.ComponentStats?.ShieldCapacity ?? 0);
    }

    private static void RepairEquipment(List<SystemNpcWeaponRuntimeState> equipment)
    {
        if (equipment == null) return;
        foreach (var item in equipment)
            if (item != null) ShipLoadoutRules.RestoreEquipmentCondition(item);
    }

    private void Publish<T>(T evt) => _events.PublishSafely(evt, error =>
        Debug.LogException(error));
}
