using UnityEngine;

public sealed class PlayerCombatTargetService : CustomService, IPlayerCombatTargetService
{
    private readonly IGameSessionService _gameSessionService;
    private readonly SimpleEventBus _eventBus;
    private readonly IDamageService2A _damageService;
    private readonly ISystemEncounterService _encounterService;
    private readonly IConfigService _configService;

    public PlayerCombatTargetService()
    {
        _debugStop = true;

        _gameSessionService = Bootstrapper.Instance.ServiceRegistry.Get<IGameSessionService>();
        _eventBus = Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();
        _damageService = ResolveDamageService();
        _encounterService = ResolveEncounterService();
        _configService = ResolveConfigService();
    }


    private void LogPlayerDamage(string message)
    {
        if (!IsPlayerDamageLogEnabled())
            return;

        bool previousDebugEnabled = _debugEnabled;
        bool previousDebugStop = _debugStop;

        _debugEnabled = true;
        _debugStop = false;

        LogCustom("[PlayerDamage] " + message);

        _debugEnabled = previousDebugEnabled;
        _debugStop = previousDebugStop;
    }

    private bool IsPlayerDamageLogEnabled()
    {
        if (Bootstrapper.Instance == null ||
            Bootstrapper.Instance.DebugLogConfig == null)
        {
            return false;
        }

        return Bootstrapper.Instance.DebugLogConfig.IsEnabled(DebugLogChannel.Damage);
    }


    public bool IsPlayerAvailableInSystem(string systemId)
    {
        if (_gameSessionService?.State?.Player == null)
            return false;

        PlayerState profile = _gameSessionService.State.Player;

        if (profile.CurrentSystemId != systemId)
            return false;

        if (profile.IsOnPlanet() || !string.IsNullOrEmpty(profile.CurrentStationId))
            return false;

        ShipRuntimeData activeShip = GetActiveShip();

        return activeShip != null && activeShip.CurrentHull > 0;
    }

    public Vector3 GetPlayerPosition()
    {
        if (_gameSessionService?.State?.Player == null)
            return Vector3.zero;

        Vector3 position = _gameSessionService.State.Player.SystemMapShipPosition;
        position.z = 0f;

        return position;
    }

    private const double DebugSensorWearMultiplier = 120d;
    private bool _debugFastSensorWear;

    internal void SetDebugFastSensorWear(bool enabled)
    {
        _debugFastSensorWear = enabled;
        Debug.Log(enabled
            ? "Ускоренный износ радара и сканера включён (×120). Для списания ресурсов нужна активная игра в космосе."
            : "Ускоренный износ радара и сканера выключен.");
    }

    internal void WearActiveSensors(float tickSeconds)
    {
        var player = _gameSessionService.State?.Player;
        if (string.IsNullOrEmpty(player?.CurrentSystemId) || !IsPlayerAvailableInSystem(player.CurrentSystemId) ||
            PlayerRadarRules.Range(player, _configService) <= 0f) return;
        var ship = player.GetActiveShip();
        bool fastScannerWear = _debugFastSensorWear || _configService?.DebugSettings?.FastScannerWearOnAndroid == true;
        var radar = _debugFastSensorWear ? ShipLoadoutRules.Component(ship, ShipComponentSlot.Radar) : null;
        var scanner = fastScannerWear ? ShipLoadoutRules.Component(ship, ShipComponentSlot.Scanner) : null;
        int radarBefore = radar?.CurrentDurability ?? 0;
        int scannerBefore = scanner?.CurrentDurability ?? 0;

        PlayerEquipmentWear.SpendComponent(ship, ShipComponentSlot.Radar, _configService,
            _debugFastSensorWear ? tickSeconds * DebugSensorWearMultiplier : tickSeconds, PlayerEquipmentWear.SensorSeconds);
        PlayerEquipmentWear.SpendComponent(ship, ShipComponentSlot.Scanner, _configService,
            fastScannerWear ? tickSeconds * DebugSensorWearMultiplier : tickSeconds, PlayerEquipmentWear.SensorSeconds);

        if (_debugFastSensorWear && (radarBefore != (radar?.CurrentDurability ?? 0) ||
                                    scannerBefore != (scanner?.CurrentDurability ?? 0)))
        {
            Debug.Log($"Износ датчиков ×120. Радар: {radarBefore} → {radar?.CurrentDurability ?? 0}. " +
                $"Сканер: {scannerBefore} → {scanner?.CurrentDurability ?? 0}.");
        }
        else if (scanner != null && scanner.CurrentDurability != scannerBefore && !_debugFastSensorWear)
        {
            Debug.Log($"Износ сканера ×120. Прочность: {scannerBefore} → {scanner.CurrentDurability}.");
        }
    }

    internal void RepairHullForCompletedTick()
    {
        var player = _gameSessionService.State?.Player;
        var ship = player?.GetActiveShip();
        bool canRepair = ship != null && ship.CurrentHull > 0 && ship.CurrentHull < ship.HullCapacity &&
            !string.IsNullOrEmpty(player.CurrentSystemId) && !player.IsOnPlanet() &&
            string.IsNullOrEmpty(player.CurrentStationId);
        var droid = canRepair ? ShipLoadoutRules.Component(ship, ShipComponentSlot.RepairDroid) : null;
        if (droid is not { CurrentDurability: > 0 }) return;
        var config = _configService?.GetItemConfigById(droid.ComponentConfigId) as ShipEquipmentConfig;
        if (config == null || config.Slot != ShipComponentSlot.RepairDroid) return;
        int repairPerCycle = droid.GetComponentStats(config).RepairPerCycle;
        if (repairPerCycle <= 0) return;

        int referenceHullHp = Mathf.Max(1, ship.InstalledHull?.MaximumDurability ?? ship.HullCapacity);
        int requested = Mathf.Min(ship.HullCapacity - ship.CurrentHull, repairPerCycle);
        bool fastWear = _gameSessionService is GameSessionService { DebugFastDroidWear: true };
        double wearMultiplier = fastWear ? PlayerEquipmentWear.DebugDroidWearMultiplier : 1d;
        int restored = PlayerEquipmentWear.RepairAmount(droid, config.Level, referenceHullHp, requested, wearMultiplier);
        if (restored <= 0) return;

        int durabilityBefore = droid.CurrentDurability;
        PlayerEquipmentWear.Spend(droid, config.Level, restored * wearMultiplier,
            PlayerEquipmentWear.DroidHullEquivalents * referenceHullHp);
        if (fastWear)
            Debug.Log($"Износ дроида ×{wearMultiplier:0}. Восстановлено HP: {restored}. " +
                $"Прочность дроида: {durabilityBefore} → {droid.CurrentDurability}.");
        ship.CurrentHull += restored;
        if (ship.InstalledHull is { MaximumDurability: > 0 } hull)
            hull.CurrentDurability = Mathf.Min(ship.CurrentHull, hull.MaximumDurability);
        _eventBus.PublishSafely(new ShipStatsChangedEvent(ship.ShipId), _ => { });
        _eventBus.PublishSafely(new SaveNeedEvent("repair_droid"), _ => { });
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public readonly struct DamageDiagnosticEvent
    {
        public readonly int Requested, Applied;
        public readonly string Reason;
        public DamageDiagnosticEvent(int requested, int applied, string reason)
        { Requested = requested; Applied = applied; Reason = reason; }
    }

    private void PublishDamageDiagnostic(int requested, int applied, string reason)
        => _eventBus.Publish(new DamageDiagnosticEvent(requested, applied, reason));
#endif

    public CombatDamageResult2A ApplyDamage(int damage) => ApplyDamage(damage, training: false);

    internal CombatDamageResult2A ApplyDamage(int damage, bool training)
    {
        LogPlayerDamage(
            "REQUEST | " +
            "Damage=" + damage);

        // Notify presentation of the impact even when god mode blocks stat changes.
        ShipRuntimeData hitShip = GetActiveShip();
        if (damage > 0 && hitShip != null && hitShip.CurrentHull > 0)
        {
            _eventBus.Publish(new PlayerDamageImpactEvent2A(
                _gameSessionService.State.Player.CurrentSystemId, damage));
        }

        if (IsGodModeEnabled())
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            PublishDamageDiagnostic(damage, 0, "god_mode");
#endif
            LogPlayerDamage(
                "BLOCKED | God mode enabled | " +
                "RequestedDamage=" + damage);

            LogCustom(
                "[PlayerCombatTargetService] Damage blocked by player god mode. " +
                "RequestedDamage: " +
                damage);

            return default;
        }

        ShipRuntimeData activeShip = GetActiveShip();

        if (activeShip == null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            PublishDamageDiagnostic(damage, 0, "no_ship");
#endif
            LogPlayerDamage(
                "BLOCKED | Active ship is null | " +
                "RequestedDamage=" + damage);

            LogCustom("[PlayerCombatTargetService] Damage ignored: active ship is null.");

            return default;
        }

        if (activeShip.CurrentHull <= 0)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            PublishDamageDiagnostic(damage, 0, "destroyed");
#endif
            LogPlayerDamage(
                "BLOCKED | Active ship already destroyed | " +
                "ShipId=" + activeShip.ShipId +
                " | RequestedDamage=" + damage +
                " | CurrentShield=" + activeShip.CurrentShield +
                " | CurrentHull=" + activeShip.CurrentHull);

            LogCustom(
                "[PlayerCombatTargetService] Damage ignored: active ship is already destroyed. " +
                "ShipId: " +
                activeShip.ShipId);

            return default;
        }

        var shield = ShipLoadoutRules.Component(activeShip, ShipComponentSlot.ShieldGenerator);
        int availableShield = activeShip.CurrentShield;
        if (shield == null && activeShip.HasModularLoadout)
            availableShield = 0;
        else if (shield?.ComponentStats?.ShieldCapacity > 0 && shield.MaximumDurability > 0)
            availableShield = Mathf.Min(availableShield, ShipLoadoutRules.RemainingShield(shield));
        CombatDamageResult2A result = _damageService.ApplyDamage(
            availableShield,
            activeShip.CurrentHull,
            Mathf.Max(1, damage));

        if (result.AppliedDamage <= 0)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            PublishDamageDiagnostic(damage, 0, "zero_applied");
#endif
            LogPlayerDamage(
                "BLOCKED | Applied damage is zero | " +
                "ShipId=" + activeShip.ShipId +
                " | RequestedDamage=" + damage +
                " | CurrentShield=" + activeShip.CurrentShield +
                " | CurrentHull=" + activeShip.CurrentHull);

            LogCustom(
                "[PlayerCombatTargetService] Damage ignored: applied damage is zero. " +
                "ShipId: " +
                activeShip.ShipId +
                ", RequestedDamage: " +
                damage);

            return default;
        }

        if (training && Bootstrapper.Instance?.ServiceRegistry != null &&
            Bootstrapper.Instance.ServiceRegistry.TryGet<StartingPathService>(out var path) &&
            path.TryRecoverTrainingDefeat(activeShip, result.CurrentHull)) return default;

        if (result.ShieldDamage > 0 || activeShip.CurrentShield != result.CurrentShield)
            ShipLoadoutRules.SetShieldHealth(activeShip, result.CurrentShield);
        activeShip.CurrentHull = result.CurrentHull;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        PublishDamageDiagnostic(damage, result.AppliedDamage, "applied");
#endif

        LogPlayerDamage(
            "APPLIED | " +
            "ShipId=" + activeShip.ShipId +
            " | RequestedDamage=" + damage +
            " | AppliedDamage=" + result.AppliedDamage +
            " | CurrentShield=" + activeShip.CurrentShield +
            " | CurrentHull=" + activeShip.CurrentHull +
            " | IsDestroyed=" + result.IsDestroyed);

        _eventBus.Publish(new PlayerDamagedByNpcEvent(
            result.AppliedDamage,
            activeShip.CurrentShield,
            activeShip.CurrentHull));

        _eventBus.Publish(new PlayerCombatStatsChangedEvent(
            activeShip.CurrentHull,
            Mathf.Max(0, activeShip.HullCapacity),
            activeShip.CurrentShield,
            GetActiveShipShieldCapacity(activeShip),
            activeShip.CurrentEnergy,
            activeShip.CurrentEnergy));

        _eventBus.Publish(new ShipStatsChangedEvent(
            activeShip.ShipId));

        _eventBus.Publish(new CombatDamageEvent2A(
            "player",
            true,
            result.AppliedDamage,
            activeShip.CurrentShield,
            activeShip.CurrentHull));

        if (result.IsDestroyed)
            RegisterPlayerDestroyed();

        _eventBus.Publish(new SaveNeedEvent());

        LogCustom(
            "[PlayerCombatTargetService] Player damaged. " +
            "ShipId: " +
            activeShip.ShipId +
            ", AppliedDamage: " +
            result.AppliedDamage +
            ", CurrentShield: " +
            activeShip.CurrentShield +
            ", CurrentHull: " +
            activeShip.CurrentHull);

        return result;
    }

    internal bool TryDebugRevive(out string result)
    {
        var ship = GetActiveShip();
        if (ship == null || ship.HullCapacity <= 0)
        {
            result = "Активный корабль игрока недоступен.";
            return false;
        }
        if (ship.CurrentHull > 0)
        {
            result = "Игрок уже жив.";
            return false;
        }

        ship.CurrentHull = ship.HullCapacity;
        if (ship.InstalledHull is { MaximumDurability: > 0 } hull)
            hull.CurrentDurability = Mathf.Min(ship.CurrentHull, hull.MaximumDurability);

        _eventBus.PublishSafely(new ShipRepairedEvent(ship.ShipId), _ => { });
        _eventBus.PublishSafely(new ShipStatsChangedEvent(ship.ShipId), _ => { });
        _eventBus.PublishSafely(new PlayerCombatStatsChangedEvent(ship.CurrentHull, ship.HullCapacity,
            ship.CurrentShield, GetActiveShipShieldCapacity(ship), ship.CurrentEnergy, ship.CurrentEnergy), _ => { });
        _eventBus.PublishSafely(new SaveNeedEvent("debug_revive_player"), _ => { });
        result = $"Игрок оживлён. Прочность корпуса: {ship.CurrentHull}/{ship.HullCapacity}.";
        return true;
    }

    private void RegisterPlayerDestroyed()
    {
        _eventBus.Publish(new PlayerShipDestroyedByNpcEvent());

        if (_gameSessionService?.State?.Player != null)
        {
            _eventBus.Publish(new CombatTargetDestroyedEvent2A(
                string.Empty,
                _gameSessionService.State.Player.CurrentSystemId,
                "player",
                "npc"));
        }

        if (_encounterService != null)
            _encounterService.RegisterPlayerDestroyed();
    }

    private ShipRuntimeData GetActiveShip()
    {
        if (_gameSessionService?.State?.Player == null)
            return null;

        return _gameSessionService.State.Player.GetActiveShip();
    }

    private int GetActiveShipShieldCapacity(
        ShipRuntimeData activeShip)
    {
        if (activeShip == null ||
            _configService == null ||
            string.IsNullOrWhiteSpace(activeShip.AllyConfigId))
        {
            return Mathf.Max(0, activeShip?.CurrentShield ?? 0);
        }

        if (activeShip.HasModularLoadout &&
            Bootstrapper.Instance?.ServiceRegistry != null &&
            Bootstrapper.Instance.ServiceRegistry.TryGet<IHangarService>(out var hangar))
            return hangar.GetActiveShipStats()?.MaxShield ?? 0;

        AllyConfig activeShipConfig =
            _configService.GetAllyConfigById(
                activeShip.AllyConfigId);

        if (activeShipConfig == null)
            return Mathf.Max(0, activeShip.CurrentShield);

        return Mathf.Max(
            activeShip.CurrentShield,
            activeShipConfig.BaseShieldMax);
    }

    private bool IsGodModeEnabled()
    {
        return _configService != null &&
               _configService.DebugSettings != null &&
               _configService.DebugSettings.IsGodModeEnabled;
    }

    private static IDamageService2A ResolveDamageService()
    {
        if (Bootstrapper.Instance != null &&
            Bootstrapper.Instance.ServiceRegistry != null &&
            Bootstrapper.Instance.ServiceRegistry.TryGet(out IDamageService2A damageService))
        {
            return damageService;
        }

        return new DamageService2A();
    }

    private static ISystemEncounterService ResolveEncounterService()
    {
        if (Bootstrapper.Instance != null &&
            Bootstrapper.Instance.ServiceRegistry != null &&
            Bootstrapper.Instance.ServiceRegistry.TryGet(out ISystemEncounterService encounterService))
        {
            return encounterService;
        }

        return null;
    }

    private static IConfigService ResolveConfigService()
    {
        if (Bootstrapper.Instance != null &&
            Bootstrapper.Instance.ServiceRegistry != null &&
            Bootstrapper.Instance.ServiceRegistry.TryGet(out IConfigService configService))
        {
            return configService;
        }

        return null;
    }
}
