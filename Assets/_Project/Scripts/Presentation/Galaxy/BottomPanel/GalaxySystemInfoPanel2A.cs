using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GalaxySystemInfoPanel2A : CustomMonoBehaviour
{
    [Header("Texts")]
    [SerializeField] private TMP_Text planetsText;
    [SerializeField] private TMP_Text baseText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text targetSystemText;
    [SerializeField] private TMP_Text routeSystemCountText;
    [SerializeField] private TMP_Text routePriceText;

    [Header("Button")]
    [SerializeField] private Button flyButton;

    [Header("Route Price Colors")]
    [SerializeField] private Color routePriceNormalColor = Color.white;
    [SerializeField] private Color routePriceNotEnoughFuelColor = new Color(1f, 85f / 255f, 85f / 255f, 1f);

    [Header("Target Colors")]
    [SerializeField] private Color enemyTargetColor = new Color(233f / 255f, 171f / 255f, 99f / 255f, 1f);

    private IConfigService _configService;
    private ITravelService _travelService;
    private IGameSessionService _gameSessionService;
    private SimpleEventBus _eventBus;
    private IGameStateMachine _gameStateMachine;
    private ISystemTravelService _systemTravelService;
    private StartingPathService _startingPath;
    private TutorialTargetArrow2A _tradeFlyHint;

    private string _targetSystemId;
    private string _nextSystemId;
    private List<string> _currentPath = new();

    private bool _isInitialized;

    public void Initialize()
    {
        if (_isInitialized)
            return;

        _configService = Bootstrapper.Instance.ServiceRegistry.Get<IConfigService>();
        _travelService = Bootstrapper.Instance.ServiceRegistry.Get<ITravelService>();
        _gameSessionService = Bootstrapper.Instance.ServiceRegistry.Get<IGameSessionService>();
        _eventBus = Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();
        _gameStateMachine = Bootstrapper.Instance.ServiceRegistry.Get<IGameStateMachine>();
        _systemTravelService = Bootstrapper.Instance.ServiceRegistry.Get<ISystemTravelService>();
        Bootstrapper.Instance.ServiceRegistry.TryGet(out _startingPath);

        SubscribeToEvents();
        SetupFlyButton();

        Hide();

        _isInitialized = true;
    }

    private void OnDestroy()
    {
        UnsubscribeFromEvents();
    }

    private void SubscribeToEvents()
    {
        if (_eventBus == null)
            return;

        _eventBus.Subscribe<GalaxyMapSystemSelectedEvent>(OnGalaxyMapSystemSelected);
        _eventBus.Subscribe<GalaxyMapSelectionClearedEvent>(OnGalaxyMapSelectionCleared);
        _eventBus.Subscribe<StationStateChangedEvent>(OnStationStateChanged);
    }

    private void UnsubscribeFromEvents()
    {
        if (_eventBus == null)
            return;

        _eventBus.Unsubscribe<GalaxyMapSystemSelectedEvent>(OnGalaxyMapSystemSelected);
        _eventBus.Unsubscribe<GalaxyMapSelectionClearedEvent>(OnGalaxyMapSelectionCleared);
        _eventBus.Unsubscribe<StationStateChangedEvent>(OnStationStateChanged);
    }

    private void SetupFlyButton()
    {
        if (flyButton == null)
            return;

        flyButton.onClick.RemoveAllListeners();
        flyButton.onClick.AddListener(OnFlyButtonClicked2);
    }

    private void OnGalaxyMapSystemSelected(GalaxyMapSystemSelectedEvent eventData)
    {
        _startingPath?.ObserveTutorialTradeSystemSelected(eventData.TargetSystemId == _startingPath.TutorialTradeSystemId);
        StarSystemConfig targetSystemConfig =
            FindSystemConfig(eventData.TargetSystemId);

        StarSystemRuntimeState targetSystemState =
            FindSystemRuntimeState(eventData.TargetSystemId);

        ShowSelectedSystem(
            targetSystemConfig,
            targetSystemState,
            eventData.CurrentSystemId,
            eventData.Path,
            eventData.NextSystemId,
            eventData.TravelFailReason
        );
    }

    private void OnGalaxyMapSelectionCleared(GalaxyMapSelectionClearedEvent eventData)
    {
        _startingPath?.ObserveTutorialTradeSystemSelected(false);
        Hide();
    }

    private void LateUpdate()
    {
        if (flyButton == null) return;
        bool show = _startingPath?.ShouldGuideTradeGalaxy == true &&
            _targetSystemId == _startingPath.TutorialTradeSystemId && flyButton.interactable;
        if (show && flyButton.GetComponentInParent<Canvas>()?.rootCanvas.transform is RectTransform layer)
        {
            _tradeFlyHint ??= new TutorialTargetArrow2A(layer, targetSystemText);
            _tradeFlyHint.PointTo(flyButton, layer, null, "Запустите перелет", Vector2.down);
            _tradeFlyHint.RefreshPosition();
        }
        else _tradeFlyHint?.PointTo(null, null, null, null, Vector2.zero);
    }

    private void OnDisable() => _tradeFlyHint?.PointTo(null, null, null, null, Vector2.zero);

    private void ShowSelectedSystem(
        StarSystemConfig targetSystemConfig,
        StarSystemRuntimeState targetSystemState,
        string currentSystemId,
        List<string> path,
        string nextSystemId,
        TravelFailReason travelFailReason)
    {
        if (targetSystemConfig == null)
        {
            Hide();
            return;
        }

        _targetSystemId = targetSystemConfig.Id;
        _nextSystemId = nextSystemId;
        _currentPath = path != null
            ? new List<string>(path)
            : new List<string>();

        SetPlanetsText(targetSystemConfig);
        SetBaseText(targetSystemConfig, targetSystemState);
        SetStatusText(targetSystemConfig, targetSystemState, currentSystemId);
        SetTargetSystemText(targetSystemConfig, targetSystemState, travelFailReason);
        SetRouteSystemCountText(_currentPath);

        SetRoutePriceText(
            currentSystemId,
            _currentPath,
            _nextSystemId,
            travelFailReason
        );

        RefreshFlyButton(
            currentSystemId,
            travelFailReason
        );
    }

    public void Hide()
    {
        _targetSystemId = string.Empty;
        _nextSystemId = string.Empty;
        _currentPath.Clear();

        SetPlanetsText(null);
        SetBaseText(null);
        SetStatusText(null, null, null);
        SetTargetSystemText(null);
        SetRouteSystemCountText(null);
        SetRoutePriceText(null, null, null, TravelFailReason.None);

        if (routePriceText != null)
            routePriceText.color = routePriceNormalColor;

        if (flyButton != null)
            flyButton.interactable = false;
    }

    private void ClearText(TMP_Text text)
    {
        if (text != null)
            text.text = string.Empty;
    }

    private void SetPlanetsText(StarSystemConfig targetSystemConfig)
    {
        string planetCount = "";

        if (targetSystemConfig != null && targetSystemConfig.PlanetRefs != null)
            planetCount = targetSystemConfig.PlanetRefs.Length.ToString();

        if (planetsText != null)
            planetsText.text = "Планеты: " + planetCount;
    }

    private void OnStationStateChanged(StationStateChangedEvent evt)
    {
        if (string.IsNullOrEmpty(_targetSystemId) || evt.SystemId != _targetSystemId) return;
        SetBaseText(FindSystemConfig(_targetSystemId), FindSystemRuntimeState(_targetSystemId));
    }

    private void SetBaseText(StarSystemConfig targetSystemConfig, StarSystemRuntimeState targetSystemState = null)
    {
        if (baseText == null) return;
        baseText.color = Color.white;
        if (targetSystemConfig == null)
        {
            baseText.text = "Станция:";
            return;
        }
        var station = targetSystemConfig.Station;
        if (station == null)
        {
            baseText.text = "Станция: нет";
            baseText.color = Color.gray;
            return;
        }
        int level = targetSystemState?.Station?.Level ?? station.InitialLevel;
        baseText.text = StationInterfaceRules.TypeName(station.StationType);
        baseText.color = level > 0 ? Color.white : Color.gray;
        AppLog.Info(DebugLogChannel.GalaxyMap, typeof(GalaxySystemInfoPanel2A),
            "Station info | System=" + targetSystemConfig.Id + " | Station=" + station.Id + " | Level=" + level);
    }

    private void SetStatusText(
        StarSystemConfig targetSystemConfig,
        StarSystemRuntimeState targetSystemState,
        string currentSystemId)
    {
        string text;

        if (targetSystemConfig == null)
            text = "Статус:";
        else if (targetSystemState == null)
            text = "Статус: нет данных";
        else if (!targetSystemState.IsDiscovered)
            text = "Статус: скрыта";
        else if (targetSystemConfig.Id == currentSystemId)
            text = "Статус: текущая";
        else if (targetSystemState.IsVisited)
            text = "Статус: посещена";
        else
            text = "Статус: открыта";

        if (statusText != null)
            statusText.text = text;
    }

    private void SetTargetSystemText(
        StarSystemConfig targetSystemConfig,
        StarSystemRuntimeState targetSystemState = null,
        TravelFailReason travelFailReason = TravelFailReason.None)
    {
        if (targetSystemText == null)
            return;

        if (targetSystemConfig == null)
        {
            targetSystemText.text = "Цель: не определена";
            return;
        }

        string value = targetSystemConfig.DisplayName;
        if (travelFailReason == TravelFailReason.NotEnoughFuel)
            value = ColorValue(value, routePriceNotEnoughFuelColor);
        else if (targetSystemState != null && targetSystemState.SystemStatus == StarSystemStatus.Captured)
            value = ColorValue(value, enemyTargetColor);

        targetSystemText.text = "Цель: " + value;
    }

    private static string ColorValue(string value, Color color)
    {
        return "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">" + value + "</color>";
    }

    private void SetRouteSystemCountText(List<string> path)
    {
        string jumpCount = "";

        if (path != null && path.Count >= 2)
            jumpCount = (path.Count - 1).ToString();

        if (routeSystemCountText != null)
            routeSystemCountText.text = "Прыжков: " + jumpCount;
    }

    private void SetRoutePriceText(
        string currentSystemId,
        List<string> path,
        string nextSystemId,
        TravelFailReason travelFailReason)
    {
        if (routePriceText == null)
            return;

        routePriceText.color = routePriceNormalColor;
        if (path == null)
        {
            routePriceText.text = "Топливо:";
            return;
        }

        int totalPrice = CalculateTotalRoutePrice(path);
        int firstJumpPrice = CalculateFirstJumpPrice(currentSystemId, nextSystemId);
        string value = totalPrice + " / шаг " + firstJumpPrice;
        if (travelFailReason == TravelFailReason.NotEnoughFuel)
            value = ColorValue(value, routePriceNotEnoughFuelColor);

        routePriceText.text = "Топливо: " + value;
    }

    private int CalculateFirstJumpPrice(
        string currentSystemId,
        string nextSystemId)
    {
        if (string.IsNullOrWhiteSpace(currentSystemId))
            return 0;

        if (string.IsNullOrWhiteSpace(nextSystemId))
            return 0;

        return GetRoutePrice(currentSystemId, nextSystemId);
    }

    private int CalculateTotalRoutePrice(List<string> path)
    {
        if (path == null || path.Count < 2)
            return 0;

        int total = 0;

        for (int i = 0; i < path.Count - 1; i++)
        {
            total += GetRoutePrice(
                path[i],
                path[i + 1]
            );
        }

        return total;
    }

    private int GetRoutePrice(
        string fromSystemId,
        string toSystemId)
    {
        RouteConfig routeConfig = FindRouteConfig(
            fromSystemId,
            toSystemId
        );

        if (routeConfig == null)
            return 0;

        return Bootstrapper.Instance.ServiceRegistry.Get<ITravelService>()
            .GetTravelCost(fromSystemId, toSystemId);
    }

    private StarSystemConfig FindSystemConfig(string systemId)
    {
        if (_configService == null)
            return null;

        IReadOnlyList<StarSystemConfig> systems =
            _configService.GetAllStarSystems();

        if (systems == null)
            return null;

        return systems.FirstOrDefault(
            system => system != null && system.Id == systemId
        );
    }

    private StarSystemRuntimeState FindSystemRuntimeState(string systemId)
    {
        if (_gameSessionService == null)
            return null;

        if (_gameSessionService.State == null)
            return null;

        if (_gameSessionService.State.Galaxy == null)
            return null;

        if (_gameSessionService.State.Galaxy.Systems == null)
            return null;

        return _gameSessionService.State.Galaxy.Systems.FirstOrDefault(
            system => system.SystemId == systemId
        );
    }

    private RouteConfig FindRouteConfig(
        string fromSystemId,
        string toSystemId)
    {
        if (_configService == null)
            return null;

        IReadOnlyList<StarSystemConfig> systems =
            _configService.GetAllStarSystems();

        if (systems == null)
            return null;

        foreach (StarSystemConfig systemConfig in systems)
        {
            if (systemConfig == null || systemConfig.Routes == null)
                continue;

            foreach (RouteConfig routeConfig in systemConfig.Routes)
            {
                if (routeConfig == null)
                    continue;

                if (IsRouteBetweenSystems(
                        routeConfig,
                        fromSystemId,
                        toSystemId))
                {
                    return routeConfig;
                }
            }
        }

        return null;
    }

    private bool IsRouteBetweenSystems(
        RouteConfig routeConfig,
        string firstSystemId,
        string secondSystemId)
    {
        if (routeConfig == null)
            return false;

        if (routeConfig.FromSystem == null)
            return false;

        if (routeConfig.ToSystem == null)
            return false;

        string routeFromSystemId = routeConfig.FromSystem.Id;
        string routeToSystemId = routeConfig.ToSystem.Id;

        bool direct =
            routeFromSystemId == firstSystemId &&
            routeToSystemId == secondSystemId;

        bool reverse =
            routeFromSystemId == secondSystemId &&
            routeToSystemId == firstSystemId;

        return direct || reverse;
    }

    private void RefreshFlyButton(
        string currentSystemId,
        TravelFailReason travelFailReason)
    {
        if (flyButton == null)
            return;

        bool hasNextSystem =
            !string.IsNullOrWhiteSpace(_nextSystemId);

        bool isCurrentSystem =
            _targetSystemId == currentSystemId;

        bool canTravel =
            travelFailReason == TravelFailReason.None;

        flyButton.interactable =
            hasNextSystem &&
            !isCurrentSystem &&
            canTravel;
    }

    private void OnFlyButtonClicked()
    {
        if (string.IsNullOrWhiteSpace(_nextSystemId))
        {
            LogCustom("Нет следующей системы для перелёта.");
            return;
        }

        string currentSystemId = GetCurrentSystemId();
        TravelFailReason result = _travelService.GetTravelFailReason(
            currentSystemId,
            _nextSystemId
        );

        LogCustom("FlyButton travel result = " + result);

        if (result != TravelFailReason.None)
        {
            LogTravelFailReason(result);
            return;
        }

        // TravelResult travelResult = _travelService.TryTravel(_nextSystemId);

        // if (travelResult == null)
        // {
        //     LogCustom("[GalaxySystemInfoPanel2A] TravelResult is null.");
        //     return;
        // }

        // if (!travelResult.Success)
        // {
        //     LogCustom(
        //         "[GalaxySystemInfoPanel2A] Travel failed. Reason = " +
        //         travelResult.FailReason
        //     );

        //     return;
        // }

        // LogCustom("Travel started/completed to system: " + _nextSystemId);

        _gameStateMachine.Enter(new SystemState());
        // _simpleEventBus.Publish(new RouteExitMapChangedEvent(
        //     _routeConfig,
        //     currentSystemId,
        //     _targetSystemId,
        //     _endpointConfig.ExitPoint,
        //     _routeConfig.GetEntryPoint(_targetSystemId)
        // ));
    }

    private void OnFlyButtonClicked2()
    {
        if (string.IsNullOrWhiteSpace(_nextSystemId))
        {
            LogCustom("[GalaxySystemInfoPanel2A] Нет следующей системы для перелёта.");
            return;
        }

        string currentSystemId = GetCurrentSystemId();

        if (string.IsNullOrWhiteSpace(currentSystemId))
        {
            LogCustom("[GalaxySystemInfoPanel2A] Текущая система не найдена.");
            return;
        }

        TravelFailReason result = _travelService.GetTravelFailReason(
            currentSystemId,
            _nextSystemId
        );

        LogCustom("[GalaxySystemInfoPanel2A] FlyButton travel result = " + result);

        if (result != TravelFailReason.None)
        {
            LogTravelFailReason(result);
            return;
        }

        if (_startingPath?.ShouldGuideTradeGalaxy == true &&
            _targetSystemId == _startingPath.TutorialTradeSystemId && _nextSystemId == _targetSystemId)
        {
            LoadingSceneContext.SetSystemTravel(_gameSessionService.State);
            _gameStateMachine.Enter(new SystemState(_nextSystemId));
            return;
        }

        RouteConfig routeConfig = FindRouteConfig(
            currentSystemId,
            _nextSystemId
        );

        if (routeConfig == null)
        {
            LogCustom(
                "[GalaxySystemInfoPanel2A] RouteConfig не найден. currentSystemId = " +
                currentSystemId +
                " | nextSystemId = " +
                _nextSystemId
            );

            return;
        }

        Vector3 exitPoint = routeConfig.GetExitPoint(currentSystemId);
        Vector3 entryPoint = routeConfig.GetEntryPoint(_nextSystemId);
        RouteEndpointConfig departureEndpoint =
            routeConfig.GetDepartureEndpoint(currentSystemId);

        LogCustom(
            "[GalaxySystemInfoPanel2A] Route exit selected. Route = " +
            routeConfig.Id +
            " | from = " +
            currentSystemId +
            " | to = " +
            _nextSystemId +
            " | exitPoint = " +
            exitPoint +
            " | entryPoint = " +
            entryPoint
        );

        _systemTravelService.SetSystemExitDestination(new RouteExitMapChangedEvent(
            routeConfig,
            currentSystemId,
            _nextSystemId,
            exitPoint,
            entryPoint,
            departureEndpoint != null
                ? _configService?.GameVisualConfig?.SystemExitVisualSize ?? GameVisualConfig.DefaultSystemExitVisualSize
                : 0f
        ));
        _gameStateMachine.Enter(new SystemState());
        // _eventBus.Publish(new StarSystemEnteredEvent(currentSystemId));
        // _eventBus.Publish(new RouteExitMapChangedEvent(
        //     routeConfig,
        //     currentSystemId,
        //     _nextSystemId,
        //     exitPoint,
        //     entryPoint
        // ));
    }

    private void LogTravelFailReason(TravelFailReason reason)
    {
        switch (reason)
        {
            case TravelFailReason.StartingBaseRequired:
                FindFirstObjectByType<GalaxyMapSystemBuilder>()?.ShowMessage(StartingPathUi.BaseRequired);
                break;

            case TravelFailReason.EngineNotInstalled:
                FindFirstObjectByType<GalaxyMapSystemBuilder>()?.ShowMessage(ShipLoadoutRules.EngineNotInstalledMessage);
                break;

            case TravelFailReason.FuelTankNotInstalled:
                FindFirstObjectByType<GalaxyMapSystemBuilder>()?.ShowMessage(ShipLoadoutRules.FuelTankNotInstalledMessage);
                break;

            case TravelFailReason.NotEnoughFuel:
                LogCustom("[GalaxySystemInfoPanel2A] Недостаточно топлива для первого прыжка.");
                break;

            case TravelFailReason.SystemsAreNotNeighbors:
                LogCustom("[GalaxySystemInfoPanel2A] Первая система маршрута недоступна.");
                break;

            case TravelFailReason.TargetSystemMissing:
                LogCustom("[GalaxySystemInfoPanel2A] Целевая система не найдена.");
                break;

            case TravelFailReason.CurrentSystemMissing:
                LogCustom("[GalaxySystemInfoPanel2A] Текущая система не найдена.");
                break;

            case TravelFailReason.TargetSystemIsCurrent:
                LogCustom("[GalaxySystemInfoPanel2A] Уже находимся в выбранной системе.");
                break;

            default:
                LogCustom("[GalaxySystemInfoPanel2A] Перелёт невозможен. Причина: " + reason);
                break;
        }
    }

    private string GetCurrentSystemId()
    {
        if (_gameSessionService == null)
            return string.Empty;

        if (_gameSessionService.State == null)
            return string.Empty;

        if (_gameSessionService.State.Player == null)
            return string.Empty;

        return _gameSessionService.State.Player.CurrentSystemId;
    }
}
