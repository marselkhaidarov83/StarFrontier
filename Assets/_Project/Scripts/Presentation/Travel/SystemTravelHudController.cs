using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Управляет нижним HUD сцены звёздной системы.
///
/// Отображает:
/// - игровую дату и время;
/// - режим игрового времени;
/// - текущую цель;
/// - статус корабля;
/// - текущую и максимальную скорость корабля.
///
/// Контроллер:
/// - не создаёт игровые сервисы;
/// - не рассчитывает движение корабля;
/// - не изменяет Movement State;
/// - получает сервисы через ServiceRegistry;
/// - очищает кнопочные и событийные подписки
///   при отключении или уничтожении.
/// </summary>
[DisallowMultipleComponent]
public sealed class SystemTravelHudController :
    MonoBehaviour
{
    private const string NoTargetText =
        "не определена";

    private const string IdleStatusText =
        "в покое";

    private const string FlyingStatusText =
        "полет";

    private const string UnknownStatusText =
        "—";

    private const float SpeedEpsilon =
        0.0001f;

    private static readonly DateTime
        GameStartDateTime =
            new DateTime(
                year: 3000,
                month: 1,
                day: 1,
                hour: 0,
                minute: 0,
                second: 0,
                kind: DateTimeKind.Unspecified);

    [Header("Texts")]

    [SerializeField]
    private TMP_Text dayText;

    [SerializeField]
    private TMP_Text modeText;

    [SerializeField]
    private TMP_Text targetText;

    [SerializeField]
    private TMP_Text statusText;

    [Header("Buttons")]

    [SerializeField]
    private Button playPauseButton;

    [SerializeField]
    private Button stepDayButton;
    public RectTransform TutorialStepRect => stepDayButton != null ? (RectTransform)stepDayButton.transform : null;

    [Header("Button Labels")]

    [SerializeField]
    private TMP_Text playPauseButtonText;

    [SerializeField]
    private TMP_Text stepDayButtonText;

    [Header("Ship Speed")]

    [Tooltip(
        "Частота обновления скорости в statusText. " +
        "Значение 0.1 означает примерно десять " +
        "обновлений в секунду.")]
    [SerializeField]
    [Min(0.02f)]
    private float speedRefreshIntervalSeconds =
        0.1f;

    [Header("Diagnostics")]

    [SerializeField]
    private float displayedShipSpeed;

    [SerializeField]
    private bool usesMovementRuntimeState;

    [SerializeField]
    private bool usesLegacyTravelSpeed;

    private IGameTimeService
        _gameTimeService;

    private ISystemTravelService
        _travelService;

    private IConfigService
        _configService;

    private SimpleEventBus
        _eventBus;

    private IShipMovementService
        _shipMovementService;

    private IHangarService
        _hangarService;

    private ITravelService _galaxyTravelService;
    private IRefuelService _refuelService;
    private IGameSessionService _gameSessionService;
    private StartingPathService _startingPath;
    private TutorialButtonHint2A _rangerFlightHint;
    private int _lastExitLabelFuel = -1;
    private bool _lastExitLabelEnemyOwned;

    private string _currentTargetLabel =
        NoTargetText;

    private string _currentStatusLabel =
        string.Empty;

    private string _lastRenderedStatusText =
        string.Empty;

    private float _nextSpeedRefreshTime;

    private bool _isInitialized;
    private bool _buttonsSubscribed;
    private bool _eventsSubscribed;

    internal TMP_Text ModeText => modeText;

    public bool UsesMovementRuntimeState =>
        usesMovementRuntimeState;

    public bool UsesLegacyTravelSpeed =>
        usesLegacyTravelSpeed;

    private void Start()
    {
        ResolveServices();
        if (playPauseButton != null)
            _rangerFlightHint = new TutorialButtonHint2A(playPauseButton, modeText, "Лететь", aboveButton: true);

        _isInitialized =
            true;

        SubscribeButtons();
        SubscribeEvents();

        SetNoTargetIdle();
        RefreshAll();

        RefreshStatusTextWithSpeed(
            force: true);
    }

    private void OnEnable()
    {
        /*
         * OnEnable вызывается раньше Start.
         * Поэтому до первоначальной инициализации
         * подписываться ещё не на что.
         */
        if (!_isInitialized)
            return;

        SubscribeButtons();
        SubscribeEvents();

        RefreshAll();

        RefreshStatusTextWithSpeed(
            force: true);
    }

    private void Update()
    {
        double startedAt =
            Time.realtimeSinceStartupAsDouble;

        double refreshTimeMs = 0.0;
        double refreshTravelStateMs = 0.0;
        double refreshSpeedMs = 0.0;

        bool refreshedSpeed = false;

        try
        {
            if (!_isInitialized)
                return;

            double phaseStartedAt =
                Time.realtimeSinceStartupAsDouble;

            RefreshTime();

            refreshTimeMs =
                (Time.realtimeSinceStartupAsDouble - phaseStartedAt) * 1000.0;

            phaseStartedAt =
                Time.realtimeSinceStartupAsDouble;

            RefreshTravelState();

            refreshTravelStateMs =
                (Time.realtimeSinceStartupAsDouble - phaseStartedAt) * 1000.0;

            if (Time.unscaledTime <
                _nextSpeedRefreshTime)
            {
                return;
            }

            _nextSpeedRefreshTime =
                Time.unscaledTime +
                Mathf.Max(
                    0.02f,
                    speedRefreshIntervalSeconds);

            phaseStartedAt =
                Time.realtimeSinceStartupAsDouble;

            RefreshStatusTextWithSpeed();

            refreshSpeedMs =
                (Time.realtimeSinceStartupAsDouble - phaseStartedAt) * 1000.0;

            refreshedSpeed = true;
        }
        finally
        {
            double elapsedMs =
                (Time.realtimeSinceStartupAsDouble - startedAt) * 1000.0;

            string details =
                "Name=" + name +
                " | Initialized=" + _isInitialized +
                " | RefreshedSpeed=" + refreshedSpeed +
                " | RefreshTimeMs=" + refreshTimeMs.ToString("F3") +
                " | RefreshTravelStateMs=" + refreshTravelStateMs.ToString("F3") +
                " | RefreshSpeedMs=" + refreshSpeedMs.ToString("F3");

            VisualUpdateAggregateLog.Record(
                "SystemTravelHudController.Update",
                elapsedMs,
                details);

            VisualUpdatePerfLog.LogIfSlow(
                "SystemTravelHudController.Update",
                startedAt,
                details);
        }
    }

    private void OnDisable()
    {
        UnsubscribeButtons();
        UnsubscribeEvents();
    }

    private void OnDestroy()
    {
        UnsubscribeButtons();
        UnsubscribeEvents();

        _isInitialized =
            false;
    }

    private void ResolveServices()
    {
        if (Bootstrapper.Instance == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTravelHudController),
                "Bootstrapper.Instance is null.");

            return;
        }

        if (Bootstrapper.Instance
                .ServiceRegistry == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTravelHudController),
                "ServiceRegistry is null.");

            return;
        }

        IServiceRegistry registry =
            Bootstrapper.Instance
                .ServiceRegistry;

        _gameTimeService =
            registry.Get<IGameTimeService>();

        _travelService =
            registry.Get<ISystemTravelService>();

        _configService =
            registry.Get<IConfigService>();

        _galaxyTravelService = registry.Get<ITravelService>();
        _refuelService = registry.Get<IRefuelService>();
        _gameSessionService = registry.Get<IGameSessionService>();
        registry.TryGet(out _startingPath);

        _eventBus =
            registry.Get<SimpleEventBus>();

        registry.TryGet<IShipMovementService>(
            out _shipMovementService);

        registry.TryGet<IHangarService>(
            out _hangarService);

        if (_gameTimeService == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTravelHudController),
                "IGameTimeService not found.");
        }

        if (_travelService == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTravelHudController),
                "ISystemTravelService not found.");
        }

        if (_configService == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTravelHudController),
                "IConfigService not found.");
        }

        if (_eventBus == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTravelHudController),
                "SimpleEventBus not found.");
        }

        if (_shipMovementService == null)
        {
            AppLog.Warning(DebugLogChannel.Travel,
                typeof(SystemTravelHudController),
                "IShipMovementService not found. " +
                "Legacy travel speed will be used.");
        }

        if (_hangarService == null)
        {
            AppLog.Warning(DebugLogChannel.Travel,
                typeof(SystemTravelHudController),
                "IHangarService not found. " +
                "Legacy travel speed is unavailable.");
        }
    }

    private void SubscribeButtons()
    {
        if (_buttonsSubscribed)
            return;

        if (playPauseButton != null)
        {
            playPauseButton
                .onClick
                .AddListener(
                    OnPlayPauseClicked);
        }

        if (stepDayButton != null)
        {
            stepDayButton
                .onClick
                .AddListener(
                    OnStepDayClicked);
        }

        _buttonsSubscribed =
            true;
    }

    private void UnsubscribeButtons()
    {
        if (!_buttonsSubscribed)
            return;

        if (playPauseButton != null)
        {
            playPauseButton
                .onClick
                .RemoveListener(
                    OnPlayPauseClicked);
        }

        if (stepDayButton != null)
        {
            stepDayButton
                .onClick
                .RemoveListener(
                    OnStepDayClicked);
        }

        _buttonsSubscribed =
            false;
    }

    private void SubscribeEvents()
    {
        if (_eventsSubscribed ||
            _eventBus == null)
        {
            return;
        }

        _eventBus.Subscribe<
            DestinationSelectedEvent>(
                OnDestinationSelected);

        _eventBus.Subscribe<
            SystemTravelStartedEvent>(
                OnTravelStarted);

        _eventBus.Subscribe<
            SystemTravelCompletedEvent>(
                OnTravelCompleted);

        _eventBus.Subscribe<
            SystemTravelCancelledEvent>(
                OnTravelCancelled);

        _eventsSubscribed =
            true;
    }

    private void UnsubscribeEvents()
    {
        if (!_eventsSubscribed ||
            _eventBus == null)
        {
            return;
        }

        _eventBus.Unsubscribe<
            DestinationSelectedEvent>(
                OnDestinationSelected);

        _eventBus.Unsubscribe<
            SystemTravelStartedEvent>(
                OnTravelStarted);

        _eventBus.Unsubscribe<
            SystemTravelCompletedEvent>(
                OnTravelCompleted);

        _eventBus.Unsubscribe<
            SystemTravelCancelledEvent>(
                OnTravelCancelled);

        _eventsSubscribed =
            false;
    }

    private void OnPlayPauseClicked()
    {
        if (_gameTimeService == null)
            return;

        if (_startingPath?.AwaitingTrainingStep == true) return;
        if (_startingPath?.TryResumeRangerFlight() != true)
            _gameTimeService.TogglePause();
        else if (_startingPath.IsFlyingToRangerStation)
            FindFirstObjectByType<SystemCameraController2A>()?.ReturnToShip();

        RefreshTime();

        RefreshStatusTextWithSpeed(
            force: true);
    }

    private void OnStepDayClicked()
    {
        if (_gameTimeService == null)
            return;

        if (_startingPath?.AwaitingTrainingStep == true &&
            !_startingPath.AllowTimeStep(FindFirstObjectByType<SystemCameraController2A>()?.IsCombatMode == true)) return;
        _gameTimeService.StepOneDay();

        RefreshTime();

        RefreshStatusTextWithSpeed(
            force: true);
    }

    private IEnumerator Delay(
        float delay)
    {
        yield return new WaitForSeconds(
            delay);

        if (_gameTimeService != null)
        {
            _gameTimeService.TogglePause();

            RefreshTime();

            RefreshStatusTextWithSpeed(
                force: true);
        }
    }

    private void OnDestinationSelected(
        DestinationSelectedEvent evt)
    {
        _currentTargetLabel =
            BuildTargetLabel(evt);

        SetTargetText(
            _currentTargetLabel);

        SetStatusText(
            FlyingStatusText);
    }

    private void OnTravelStarted(
        SystemTravelStartedEvent evt)
    {
        if (_currentTargetLabel ==
            NoTargetText)
        {
            _currentTargetLabel =
                BuildTargetLabelFromState();
        }

        SetTargetText(
            _currentTargetLabel);

        SetStatusText(
            FlyingStatusText);
    }

    private void OnTravelCompleted(
        SystemTravelCompletedEvent evt)
    {
        SetNoTargetIdle();
    }

    private void OnTravelCancelled(
        SystemTravelCancelledEvent evt)
    {
        SetNoTargetIdle();
    }

    private void RefreshAll()
    {
        RefreshTime();
        RefreshTravelState();

        RefreshStatusTextWithSpeed(
            force: true);
    }

    /// <summary>
    /// Выводит игровую дату и время в существующий DayText.
    ///
    /// Формула:
    /// начало игры + количество тиков × минут за тик.
    /// </summary>
    private void RefreshTime()
    {
        if (_gameTimeService == null)
            return;

        _rangerFlightHint?.SetVisible(_gameTimeService.IsPaused && _startingPath?.ShouldHighlightRangerFlight == true);

        SetTextSafe(
            dayText,
            BuildGameDateTimeText());

        if (_gameTimeService.IsPaused)
        {
            SetTextSafe(
                modeText,
                "Пауза");

            SetTextSafe(
                playPauseButtonText,
                _startingPath?.ShouldHighlightRangerFlight == true ? "Лететь" : "Старт");
        }
        else
        {
            SetTextSafe(
                modeText,
                "Игра");

            SetTextSafe(
                playPauseButtonText,
                "Пауза");
        }

        SetTextSafe(
            stepDayButtonText,
            "Шаг");
    }

    private string BuildGameDateTimeText()
    {
        int currentTick =
            Mathf.Max(
                0,
                _gameTimeService
                    .CurrentQuantTick);

        int minutesPerGameTick =
            GetMinutesPerGameTick();

        long elapsedMinutes =
            (long)currentTick *
            minutesPerGameTick;

        long maximumElapsedMinutes =
            (DateTime.MaxValue.Ticks -
             GameStartDateTime.Ticks) /
            TimeSpan.TicksPerMinute;

        if (elapsedMinutes >
            maximumElapsedMinutes)
        {
            elapsedMinutes =
                maximumElapsedMinutes;
        }

        DateTime currentGameDateTime =
            GameStartDateTime.AddMinutes(
                elapsedMinutes);

        return currentGameDateTime.ToString(
            "dd.MM.yyyy HH:mm",
            CultureInfo.InvariantCulture);
    }

    private int GetMinutesPerGameTick() =>
        _configService?.GameTimeConfig?.MinutesPerGameTick ?? GameTimeConfig.DefaultMinutesPerGameTick;

    private void RefreshTravelState()
    {
        if (_travelService == null)
        {
            SetNoTargetIdle();
            return;
        }

        SystemTravelState state =
            _travelService.State;

        if (state == null)
        {
            SetNoTargetIdle();
            return;
        }

        bool isIdle =
            !state.HasDestination &&
            state.Status !=
                SystemTravelStatus.Flying &&
            state.Status !=
                SystemTravelStatus
                    .DestinationSelected;

        if (isIdle)
        {
            SetNoTargetIdle();
            return;
        }

        bool hasActiveTravel =
            state.HasDestination ||
            state.Status ==
                SystemTravelStatus.Flying ||
            state.Status ==
                SystemTravelStatus
                    .DestinationSelected;

        if (!hasActiveTravel)
            return;

        bool exitAppearanceChanged = state.Destination != null &&
            state.Destination.Type == TravelDestinationType.SystemExit &&
            ((_refuelService != null && _refuelService.GetCurrentFuel() != _lastExitLabelFuel) ||
             SystemExitTargetColor2A.IsEnemySystem(_gameSessionService?.State?.Galaxy, state.Destination.TargetSystemId) !=
                _lastExitLabelEnemyOwned);

        if (_currentTargetLabel == NoTargetText || exitAppearanceChanged)
        {
            _currentTargetLabel =
                BuildTargetLabelFromState();
        }

        SetTargetText(
            _currentTargetLabel);

        SetStatusText(
            FlyingStatusText);
    }

    private string BuildTargetLabel(
        DestinationSelectedEvent evt)
    {
        switch (evt.DestinationType)
        {
            case TravelDestinationType.Planet:
                return BuildPlanetTargetLabel(evt.PlanetId);

            case TravelDestinationType.Station:
                return BuildStationTargetLabel(evt.StationId);

            case TravelDestinationType.MapPoint:
                return "космос";

            case TravelDestinationType.Npc:
                return BuildNpcTargetLabel(evt.RuntimeNpcId);

            case TravelDestinationType.SystemExit:
                return BuildSystemExitTargetLabel(evt.TargetSystemId);

            default:
                return NoTargetText;
        }
    }

    private string BuildTargetLabelFromState()
    {
        if (_travelService == null)
            return NoTargetText;

        SystemTravelState state =
            _travelService.State;

        if (state == null ||
            state.Destination == null)
        {
            return NoTargetText;
        }

        switch (state.Destination.Type)
        {
            case TravelDestinationType.Planet:
                return BuildPlanetTargetLabel(state.Destination.PlanetId);

            case TravelDestinationType.Station:
                return BuildStationTargetLabel(state.Destination.StationId);

            case TravelDestinationType.MapPoint:
                return "космос";

            case TravelDestinationType.Npc:
                return BuildNpcTargetLabel(state.Destination.RuntimeNpcId);

            case TravelDestinationType.SystemExit:
                return BuildSystemExitTargetLabel(state.Destination.TargetSystemId);

            default:
                return NoTargetText;
        }
    }

    private string BuildSystemExitTargetLabel(string targetSystemId)
    {
        string label = "система\n" + GetSystemDisplayName(targetSystemId);
        string fromSystemId = _gameSessionService?.State?.Player?.CurrentSystemId;
        if (string.IsNullOrWhiteSpace(fromSystemId))
            fromSystemId = _travelService?.State?.CurrentSystemId;
        if (_galaxyTravelService == null || _refuelService == null ||
            string.IsNullOrWhiteSpace(fromSystemId) || string.IsNullOrWhiteSpace(targetSystemId))
            return label;

        _lastExitLabelFuel = _refuelService.GetCurrentFuel();
        int fuelCost = _galaxyTravelService.GetTravelCost(fromSystemId, targetSystemId);
        _lastExitLabelEnemyOwned = SystemExitTargetColor2A.IsEnemySystem(
            _gameSessionService?.State?.Galaxy, targetSystemId);
        string color = SystemExitTargetColor2A.GetColor(_lastExitLabelFuel >= fuelCost, _lastExitLabelEnemyOwned);
        return color == "#FFFFFF" ? label : "<color=" + color + ">" + label + "</color>";
    }

    private string BuildPlanetTargetLabel(string planetId)
    {
        string label = "планета\n" + GetPlanetDisplayName(planetId);
        PlanetConfig planet = FindPlanetConfig(planetId);
        return planet != null && !planet.IsInhabited
            ? "<color=#E9AB63>" + label + "</color>"
            : label;
    }

    private string BuildStationTargetLabel(string stationId)
    {
        return "станция\n" + GetStationDisplayName(stationId);
    }

    private string GetPlanetDisplayName(
        string planetId)
    {
        if (string.IsNullOrWhiteSpace(
                planetId))
        {
            return "неизвестная";
        }

        PlanetConfig planetConfig =
            FindPlanetConfig(
                planetId);

        if (planetConfig == null)
            return planetId;

        if (!string.IsNullOrWhiteSpace(
                planetConfig.DisplayName))
        {
            return planetConfig.DisplayName;
        }

        return planetConfig.Id;
    }

    private string GetSystemDisplayName(
        string systemId)
    {
        if (string.IsNullOrWhiteSpace(
                systemId))
        {
            return "неизвестная";
        }

        StarSystemConfig systemConfig =
            FindStarSystemConfig(
                systemId);

        if (systemConfig == null)
            return systemId;

        if (!string.IsNullOrWhiteSpace(
                systemConfig.DisplayName))
        {
            return systemConfig.DisplayName;
        }

        return systemConfig.Id;
    }

    private string BuildNpcTargetLabel(string runtimeNpcId)
    {
        if (string.IsNullOrWhiteSpace(runtimeNpcId))
            return NoTargetText;

        if (Bootstrapper.Instance != null &&
            Bootstrapper.Instance.ServiceRegistry != null &&
            Bootstrapper.Instance.ServiceRegistry.TryGet(
                out ISystemNpcRuntimeService npcRuntimeService) &&
            npcRuntimeService.TryGetNpc(
                runtimeNpcId,
                out SystemNpcRuntimeState npc) &&
            npc != null)
        {
            string targetType = npc.IsHostileToPlayer ? "враг" : npc.IsAlly ? "союзник" : "корабль";
            string displayName = string.IsNullOrWhiteSpace(npc.DisplayName)
                ? runtimeNpcId
                : npc.DisplayName.Trim();
            return targetType + "\n" + displayName;
        }

        // Do not label an unresolved NPC as friendly or hostile.
        return "корабль\n" + runtimeNpcId;
    }

    private string GetStationDisplayName(
        string stationId)
    {
        if (string.IsNullOrWhiteSpace(
                stationId))
        {
            return "неизвестная";
        }

        StationConfig stationConfig =
            FindStationConfig(
                stationId);

        if (stationConfig == null)
            return stationId;

        if (!string.IsNullOrWhiteSpace(
                stationConfig.DisplayName))
        {
            return stationConfig.DisplayName;
        }

        return stationConfig.Id;
    }

    private PlanetConfig FindPlanetConfig(
        string planetId)
    {
        if (_configService == null)
            return null;

        IReadOnlyList<StarSystemConfig>
            systems =
                _configService
                    .GetAllStarSystems();

        if (systems == null)
            return null;

        foreach (
            StarSystemConfig systemConfig
            in systems)
        {
            if (systemConfig == null)
                continue;

            if (systemConfig.PlanetRefs ==
                null)
            {
                continue;
            }

            foreach (
                PlanetConfig planetConfig
                in systemConfig.PlanetRefs)
            {
                if (planetConfig == null)
                    continue;

                if (planetConfig.Id ==
                    planetId)
                {
                    return planetConfig;
                }
            }
        }

        return null;
    }

    private StationConfig FindStationConfig(
        string stationId)
    {
        if (_configService == null)
            return null;

        IReadOnlyList<StarSystemConfig>
            systems =
                _configService
                    .GetAllStarSystems();

        if (systems == null)
            return null;

        foreach (
            StarSystemConfig systemConfig
            in systems)
        {
            if (systemConfig == null ||
                systemConfig.Station == null)
            {
                continue;
            }

            if (systemConfig.Station.Id ==
                stationId)
            {
                return systemConfig.Station;
            }
        }

        return null;
    }

    private StarSystemConfig
        FindStarSystemConfig(
            string systemId)
    {
        if (_configService == null)
            return null;

        IReadOnlyList<StarSystemConfig>
            systems =
                _configService
                    .GetAllStarSystems();

        if (systems == null)
            return null;

        foreach (
            StarSystemConfig systemConfig
            in systems)
        {
            if (systemConfig == null)
                continue;

            if (systemConfig.Id ==
                systemId)
            {
                return systemConfig;
            }
        }

        return null;
    }

    /// <summary>
    /// Временная публичная точка для существующей
    /// логики выбора врага.
    ///
    /// Не создаёт Target State и не изменяет
    /// игровые сервисы.
    /// </summary>
    public void SetEnemyTarget(
        string enemyName)
    {
        if (string.IsNullOrWhiteSpace(
                enemyName))
        {
            enemyName =
                "неизвестный";
        }

        _currentTargetLabel =
            "враг\n" +
            enemyName;

        SetTargetText(
            _currentTargetLabel);

        SetStatusText(
            FlyingStatusText);
    }

    private void SetNoTargetIdle()
    {
        _currentTargetLabel =
            NoTargetText;

        SetTargetText(
            NoTargetText);

        SetStatusText(
            IdleStatusText);
    }

    private void SetTargetText(
        string value)
    {
        SetTextSafe(
            targetText,
            "Цель: " +
            value);
    }

    private void SetStatusText(
        string value)
    {
        string normalizedValue =
            string.IsNullOrWhiteSpace(
                value)
                ? UnknownStatusText
                : value;

        if (_currentStatusLabel ==
            normalizedValue)
        {
            return;
        }

        _currentStatusLabel =
            normalizedValue;

        RefreshStatusTextWithSpeed(
            force: true);
    }

    private void RefreshStatusTextWithSpeed(
        bool force = false)
    {
        if (statusText == null)
            return;

        float currentSpeed =
            GetCurrentShipSpeed();

        displayedShipSpeed =
            currentSpeed;

        // Use the same engine-speed calculation as SystemTravelService and
        // ShipMovementService2A, not the current route's reduced speed.
        var activeShip = _hangarService?.GetActiveShipState();
        string maximumSpeedText = activeShip != null && _configService != null
            ? SanitizeSpeed(ShipStatCalculator.GetEngineSpeed(activeShip, _configService)).ToString("0")
            : "—";

        string nextText =
            "Скорость: " +
            currentSpeed.ToString("0") +
            " / " + maximumSpeedText;

        if (!force &&
            nextText ==
            _lastRenderedStatusText)
        {
            return;
        }

        statusText.text =
            nextText;

        _lastRenderedStatusText =
            nextText;
    }

    private float GetCurrentShipSpeed()
    {
        usesMovementRuntimeState =
            false;

        usesLegacyTravelSpeed =
            false;

        float travelSpeed =
            GetLegacyTravelSpeed();

        if (travelSpeed >
            SpeedEpsilon)
        {
            usesLegacyTravelSpeed =
                true;

            return travelSpeed;
        }

        if (_gameTimeService != null &&
            _gameTimeService.IsPaused)
        {
            return 0f;
        }

        if (_shipMovementService != null &&
            _shipMovementService.IsEnabled &&
            _shipMovementService.State != null)
        {
            float movementSpeed =
                SanitizeSpeed(
                    _shipMovementService
                        .State
                        .CurrentSpeed);

            usesMovementRuntimeState =
                true;

            return movementSpeed;
        }

        return 0f;
    }

    private float GetLegacyTravelSpeed()
    {
        if (_travelService == null ||
            _travelService.State == null)
        {
            return 0f;
        }

        if (_travelService.State.Status !=
            SystemTravelStatus.Flying)
        {
            return 0f;
        }

        return SanitizeSpeed(
            _travelService.CurrentEffectiveTravelSpeed);
    }

    private static float SanitizeSpeed(
        float value)
    {
        if (float.IsNaN(value) ||
            float.IsInfinity(value))
        {
            return 0f;
        }

        return Mathf.Max(
            0f,
            value);
    }

    private static void SetTextSafe(
        TMP_Text target,
        string value)
    {
        if (target != null)
        {
            target.text =
                value;
        }
    }
}
