using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class SystemObjectsListHud2A :
    CustomMonoBehaviour,
    ISystemHudWidgetBinder2A,
    ISystemHudPointerClickReceiver2A
{
    private const string PlanetPrefix = "planet:";
    private const string StationPrefix = "station:";
    private const string ExitPrefix = "exit:";

    [Header("Panel")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private RectTransform panelRect;
    [SerializeField] private TMP_Text headerText;
    [SerializeField] private SystemHudPointerClickRelay2A headerClickRelay;
    [SerializeField] private TMP_Text rowsText;
    [SerializeField] private SystemHudPointerClickRelay2A rowsClickRelay;

    [Header("Open Sources")]
    [SerializeField] private SystemHudPointerClickRelay2A systemTitleClickRelay;

    [Header("Layout")]
    [SerializeField] private float headerHeight = 48f;
    [SerializeField] private float rowHeight = 40f;
    [SerializeField] private float verticalPadding = 8f;
    [SerializeField] private float minPanelHeight = 86f;
    [SerializeField] private float maxPanelHeight = 680f;

    private readonly StringBuilder _builder = new();
    private readonly List<PlanetConfig> _planets = new();
    private readonly List<StationConfig> _stations = new();
    private readonly List<RouteConfig> _routes = new();
    private readonly List<StarSystemConfig> _exitTargets = new();

    private SimpleEventBus _eventBus;
    private IGameSessionService _gameSessionService;
    private IConfigService _configService;
    private ITargetService2A _targetService;
    private IOrbitalMotionService _orbitalMotionService;
    private IRouteService _routeService;
    private ITravelService _travelService;
    private IRefuelService _refuelService;
    private StartingPathService _startingPath;
    private RectTransform _tradePlanetRow;
    private TutorialTargetArrow2A _tradePlanetHint;
    private bool _isBound;
    private bool _displayedSystemCaptured;
    private string _displayedStationTime = string.Empty;
    private float _nextStationTimeRefresh;

    public bool IsBound => _isBound;
    public bool IsOpen => panelRoot != null && panelRoot.activeInHierarchy;

    private void LateUpdate()
    {
        if (!IsOpen || rowsText == null || _startingPath?.GuideSystemList != true)
        {
            _tradePlanetHint?.PointToRect(null, null, null, null, Vector2.zero);
            return;
        }

        bool station = _startingPath.GuideReturnStation;
        int index = station ? _stations.FindIndex(item => item.Id == _startingPath.RangerStationId)
            : _planets.FindIndex(planet => planet.Id == _startingPath.TutorialTradePlanetId);
        if (index < 0 || rowsText.canvas?.rootCanvas.transform is not RectTransform layer)
        {
            _tradePlanetHint?.PointToRect(null, null, null, null, Vector2.zero);
            return;
        }
        if (rowsText.havePropertiesChanged) rowsText.ForceMeshUpdate();
        string linkId = (station ? StationPrefix : PlanetPrefix) + index;
        var info = rowsText.textInfo;
        for (int i = 0; i < info.linkCount; i++)
        {
            var link = info.linkInfo[i];
            if (link.GetLinkID() != linkId || link.linkTextLength == 0) continue;

            var first = info.characterInfo[link.linkTextfirstCharacterIndex];
            var last = info.characterInfo[link.linkTextfirstCharacterIndex + link.linkTextLength - 1];
            var line = info.lineInfo[first.lineNumber];
            if (_tradePlanetRow == null)
            {
                _tradePlanetRow = ResearchPanelUi2A.Rect(rowsText.transform, "TutorialTradePlanetRow");
                _tradePlanetHint = new TutorialTargetArrow2A(layer, rowsText);
            }
            float left = first.origin;
            float right = last.lineNumber == first.lineNumber ? last.xAdvance : line.lineExtents.max.x;
            _tradePlanetRow.localPosition = new Vector2((left + right) * .5f, (line.ascender + line.descender) * .5f);
            _tradePlanetRow.sizeDelta = new Vector2(right - left, line.ascender - line.descender);
            _tradePlanetHint.PointToRect(_tradePlanetRow, layer, panelRect,
                station ? "Выберите базу «" + _stations[index].DisplayName + "»" :
                "Выберите планету «" + _startingPath.TradeDestinationName + "»",
                station ? Vector2.left : Vector2.down, labelBelow: station ? panelRect : null);
            _tradePlanetHint.RefreshPosition();
            return;
        }
        _tradePlanetHint?.PointToRect(null, null, null, null, Vector2.zero);
    }

    private void Awake()
    {
        ResolveSerializedReferences();
        HidePanel();
    }

    private void OnEnable()
    {
        ResolveSerializedReferences();
    }

    private void OnDisable()
    {
        if (_isBound)
            Unbind();
    }

    private void Update()
    {
        if (!_isBound || panelRoot == null || !panelRoot.activeSelf) return;
        if (_displayedSystemCaptured != IsCurrentSystemCaptured()) { RefreshRows(); return; }
        if (Time.unscaledTime < _nextStationTimeRefresh) return;
        _nextStationTimeRefresh = Time.unscaledTime + .15f;
        if (_displayedStationTime != GetCurrentStationTime()) RefreshRows();
    }
    private string GetCurrentStationTime()
    {
        string systemId = _gameSessionService?.State?.Player?.CurrentSystemId;
        var station = _gameSessionService?.State?.Galaxy?.Systems?.Find(x => x != null && x.SystemId == systemId)?.Station;
        return StationPanelStyle2A.DevelopmentRemainingTime(station);
    }

    private void OnStationStateChanged(StationStateChangedEvent evt)
    {
        if (_isBound && panelRoot != null && panelRoot.activeSelf &&
            evt.SystemId == _gameSessionService?.State?.Player?.CurrentSystemId) RefreshRows();
    }

    private bool IsCurrentSystemCaptured()
    {
        return SystemExitTargetColor2A.IsEnemySystem(
            _gameSessionService?.State?.Galaxy,
            _gameSessionService?.State?.Player?.CurrentSystemId);
    }

    public void Bind(SystemHudBindingContext2A context)
    {
        if (context == null)
            return;

        _eventBus = context.Get<SimpleEventBus>();
        _configService = context.Get<IConfigService>();
        _routeService = context.Get<IRouteService>();
        _travelService = context.Get<ITravelService>();
        _refuelService = context.Get<IRefuelService>();

        context.TryGet(out _gameSessionService);
        context.TryGet(out _targetService);
        context.TryGet(out _orbitalMotionService);
        context.TryGet(out _startingPath);

        if (headerClickRelay != null)
            headerClickRelay.SetReceiver(this);

        if (rowsClickRelay != null)
            rowsClickRelay.SetReceiver(this);

        if (systemTitleClickRelay != null)
            systemTitleClickRelay.SetReceiver(this);

        _eventBus.Subscribe<SystemObjectsPanelRequestedEvent2A>(
            OnPanelRequested);

        _eventBus.Subscribe<SystemObjectsPanelCloseRequestedEvent2A>(
            OnPanelCloseRequested);

        _eventBus.Subscribe<StationStateChangedEvent>(OnStationStateChanged);
        _isBound = true;
        HidePanel();
        if (_startingPath?.ShouldRestoreTradePlanetList == true)
            ShowPanel();
    }

    public void Unbind()
    {
        if (_eventBus != null)
        {
            _eventBus.Unsubscribe<SystemObjectsPanelRequestedEvent2A>(
                OnPanelRequested);

            _eventBus.Unsubscribe<SystemObjectsPanelCloseRequestedEvent2A>(
                OnPanelCloseRequested);
            _eventBus.Unsubscribe<StationStateChangedEvent>(OnStationStateChanged);
        }

        if (headerClickRelay != null)
            headerClickRelay.SetReceiver(null);
        _eventBus = null;
        _gameSessionService = null;
        _configService = null;
        _routeService = null;
        _travelService = null;
        _refuelService = null;
        _targetService = null;
        _orbitalMotionService = null;
        _isBound = false;
    }

    public void OnHudPointerClicked(
        GameObject source,
        PointerEventData eventData)
    {
        if (source == null)
            return;

        if (headerClickRelay != null && source == headerClickRelay.gameObject)
        {
            HidePanel();
            return;
        }

        if (systemTitleClickRelay != null &&
            source == systemTitleClickRelay.gameObject)
        {
            if (_startingPath?.AreSystemObjectsLocked == true) return;
            _eventBus?.Publish(new SystemObjectsPanelRequestedEvent2A());
            return;
        }

        if (rowsClickRelay != null &&
            source == rowsClickRelay.gameObject)
        {
            HandleRowsClicked(eventData);
        }
    }

    private void OnPanelRequested(
        SystemObjectsPanelRequestedEvent2A evt)
    {
        if (_startingPath?.AreSystemObjectsLocked == true) return;
        TogglePanel();
    }

    private void TogglePanel()
    {
        if (panelRoot != null && panelRoot.activeSelf)
        {
            HidePanel();
            return;
        }

        ShowPanel();
    }

    private void OnPanelCloseRequested(
        SystemObjectsPanelCloseRequestedEvent2A evt)
    {
        HidePanel();
    }

    private void ShowPanel()
    {
        _eventBus?.Publish(
            new SystemSelectedTargetInfoPanelCloseRequestedEvent2A());

        if (!IsSystemScene())
        {
            HidePanel();
            return;
        }

        RefreshRows();

        if (panelRoot != null)
        {
            panelRoot.SetActive(true);
            _startingPath?.ObserveTradePlanetListOpened();
        }
        else
        {
            AppLog.Warning(
                DebugLogChannel.SystemHud,
                "[SystemObjectsHUD] panelRoot is null.");
        }
    }

    private void HidePanel()
    {
        _tradePlanetHint?.PointToRect(null, null, null, null, Vector2.zero);
        if (panelRoot != null)
            panelRoot.SetActive(false);
    }

    private void RefreshRows()
    {
        StarSystemConfig system = GetCurrentSystem();
        _displayedSystemCaptured = IsCurrentSystemCaptured();
        _displayedStationTime = GetCurrentStationTime();

        _planets.Clear();
        _stations.Clear();
        _routes.Clear();
        _exitTargets.Clear();
        _builder.Clear();

        if (headerText != null)
        {
            string systemName = system != null ? system.DisplayName.ToUpperInvariant() : "Система";
            headerText.SetText("<color=" + GetObjectNameColor(false) + ">" + systemName + "</color>");
        }

        int visualRows = 0;

        if (system == null)
        {
            AppLog.Warning(
                DebugLogChannel.SystemHud,
                "[SystemObjectsHUD] Current system is null.");
            AppendMutedLine("Система не найдена");
            visualRows++;
            SetRowsText();
            ApplyHeight(visualRows);
            return;
        }

        visualRows += AppendPlanets(system);
        visualRows += AppendStation(system);
        visualRows += AppendExits(system);

        SetRowsText();
        ApplyHeight(visualRows);
    }

    private int AppendPlanets(
        StarSystemConfig system)
    {
        PlanetConfig[] planets = system.PlanetRefs;

        if (planets == null || planets.Length == 0)
            return 0;

        var sortedPlanets = new List<PlanetConfig>();
        foreach (PlanetConfig planet in planets)
        {
            if (planet != null)
                sortedPlanets.Add(planet);
        }
        sortedPlanets.Sort((left, right) =>
        {
            int availabilityOrder = right.IsInhabited.CompareTo(left.IsInhabited);
            return availabilityOrder != 0
                ? availabilityOrder
                : System.StringComparer.CurrentCultureIgnoreCase.Compare(left.DisplayName, right.DisplayName);
        });

        int rows = 0;
        AppendGroup("Планеты");
        rows++;

        for (int i = 0; i < sortedPlanets.Count; i++)
        {
            PlanetConfig planet = sortedPlanets[i];

            if (planet == null)
                continue;

            int index = _planets.Count;
            _planets.Add(planet);
            AppendLink(
                PlanetPrefix + index,
                planet.DisplayName,
                GetObjectNameColor(!planet.IsInhabited));
            rows++;
        }

        return rows;
    }

    private string GetObjectNameColor(bool isUnavailable)
    {
        return isUnavailable || _displayedSystemCaptured ? "#E9AB63" : "#FFFFFF";
    }

    private int AppendStation(
        StarSystemConfig system)
    {
        StationConfig station = system.Station;

        if (station == null)
            return 0;

        int index = _stations.Count;
        _stations.Add(station);

        var runtime = _gameSessionService?.State?.Galaxy?.Systems?.Find(x => x != null && x.SystemId == system.Id)?.Station;
        bool awaiting = runtime != null ? StationPanelStyle2A.IsAwaitingConstruction(runtime) :
            station.InitialLevel == 0;
        string remaining = StationPanelStyle2A.DevelopmentRemainingTime(runtime);
        string suffix = !string.IsNullOrEmpty(remaining) ? " (" + remaining + ")" : string.Empty;
        AppendGroup("Станция");
        AppendLink(
            StationPrefix + index,
            station.DisplayName + suffix,
            awaiting || StationPanelStyle2A.IsConstructionRunning(runtime) ? StationPanelStyle2A.AwaitingConstructionTextColor : "#FFFFFF");

        return 2;
    }

    private int AppendExits(
        StarSystemConfig system)
    {
        if (system == null ||
            string.IsNullOrWhiteSpace(system.Id) ||
            _routeService == null)
        {
            return 0;
        }

        List<RouteConfig> routes =
            GetRoutesForSystem(system.Id);

        if (routes == null || routes.Count == 0)
            return 0;

        routes.Sort((left, right) =>
            System.StringComparer.CurrentCultureIgnoreCase.Compare(
                left != null ? left.GetOtherSystem(system.Id)?.DisplayName : null,
                right != null ? right.GetOtherSystem(system.Id)?.DisplayName : null));

        int currentFuel = _refuelService.GetCurrentFuel();
        int rows = 0;

        for (int i = 0; i < routes.Count; i++)
        {
            RouteConfig route = routes[i];

            if (route == null)
                continue;

            if (route.FromSystem == null ||
                route.ToSystem == null)
            {
                continue;
            }

            bool isUnlocked =
                _routeService.HasUnlockedRoute(
                    route.FromSystem.Id,
                    route.ToSystem.Id);

            if (!isUnlocked)
                continue;

            StarSystemConfig targetSystem =
                route.GetOtherSystem(system.Id);

            if (targetSystem == null)
                continue;

            if (rows == 0)
            {
                AppendGroup("Точки выхода");
                rows++;
            }

            int fuelCost = _travelService.GetTravelCost(system.Id, targetSystem.Id);
            string label = targetSystem.DisplayName + " - " + fuelCost + " топлива";
            if (_startingPath?.IsInterSystemTravelLocked == true)
            {
                AppendMutedLine(label);
                _builder.AppendLine();
                rows++;
                continue;
            }

            int index = _routes.Count;

            _routes.Add(route);
            _exitTargets.Add(targetSystem);

            AppendLink(
                ExitPrefix + index,
                label,
                SystemExitTargetColor2A.GetColor(
                    currentFuel >= fuelCost,
                    SystemExitTargetColor2A.IsEnemySystem(_gameSessionService?.State?.Galaxy, targetSystem.Id)));

            rows++;
        }

        return rows;
    }

    private void AppendGroup(string text)
    {
        if (_builder.Length > 0)
            _builder.AppendLine();

        _builder
            .Append("<color=#58BBF6><b>")
            .Append(text)
            .Append("</b></color>")
            .AppendLine();
    }

    private void AppendLink(
        string linkId,
        string text,
        string color = "#FFFFFF")
    {
        _builder
            .Append("<link=\"")
            .Append(linkId)
            .Append("\"><color=")
            .Append(color)
            .Append(">")
            .Append(string.IsNullOrWhiteSpace(text)
                ? "-"
                : text)
            .Append("</color></link>")
            .AppendLine();
    }

    private void AppendMutedLine(string text)
    {
        _builder
            .Append("<color=#AAB7C4>")
            .Append(text)
            .Append("</color>");
    }

    private void SetRowsText()
    {
        if (rowsText != null)
            rowsText.SetText(_builder.ToString());
    }

    private void HandleRowsClicked(
        PointerEventData eventData)
    {
        if (rowsText == null || eventData == null)
            return;

        int linkIndex =
            TMP_TextUtilities.FindIntersectingLink(
                rowsText,
                eventData.position,
                eventData.pressEventCamera);

        if (linkIndex < 0 ||
            linkIndex >= rowsText.textInfo.linkCount)
            return;

        TMP_LinkInfo linkInfo =
            rowsText.textInfo.linkInfo[linkIndex];

        string linkId =
            linkInfo.GetLinkID();

        SelectLinkedObject(linkId);
    }

    private void SelectLinkedObject(string linkId)
    {
        if (string.IsNullOrWhiteSpace(linkId))
            return;

        if (TrySelectPlanet(linkId))
            return;

        if (TrySelectStation(linkId))
            return;

        TrySelectExit(linkId);
    }

    private bool TrySelectPlanet(string linkId)
    {
        if (!TryGetIndex(linkId, PlanetPrefix, out int index))
            return false;

        if (_startingPath?.AreSystemObjectsLocked == true || index < 0 || index >= _planets.Count)
            return true;

        PlanetConfig planet = _planets[index];

        if (planet == null)
            return true;

        bool tutorialPlanet = _startingPath != null && planet.Id == _startingPath.TutorialTradePlanetId &&
            (_startingPath.Step == StartingPathStep.SellTradeCargo || _startingPath.IsReconReturnInSpace);
        PublishCloseRequest();
        SelectTargetMarkerForPlanet(planet);

        if (_eventBus != null)
            _eventBus.Publish(new PlanetSelectedEvent(planet));

        if (tutorialPlanet)
            Bootstrapper.Instance.ServiceRegistry.Get<IGameTimeService>().SetPaused(false);

        return true;
    }

    private bool TrySelectStation(string linkId)
    {
        if (!TryGetIndex(linkId, StationPrefix, out int index))
            return false;

        if (index < 0 || index >= _stations.Count)
            return true;

        StationConfig station = _stations[index];

        if (station == null)
            return true;

        bool returning = _startingPath?.GuideReturnStation == true && station.Id == _startingPath.RangerStationId;
        PublishCloseRequest();
        SelectTargetMarkerForStation(station);

        if (_eventBus != null)
            _eventBus.Publish(new StationSelectedEvent(station));

        if (returning && _startingPath.IsReturnFlight)
            Bootstrapper.Instance.ServiceRegistry.Get<IGameTimeService>().SetPaused(false);

        return true;
    }

    private bool TrySelectExit(string linkId)
    {
        if (!TryGetIndex(linkId, ExitPrefix, out int index))
            return false;

        if (_startingPath?.IsInterSystemTravelLocked == true)
            return true;

        if (index < 0 || index >= _exitTargets.Count)
            return true;

        RouteConfig route = _routes[index];
        StarSystemConfig targetSystem = _exitTargets[index];
        StarSystemConfig currentSystem = GetCurrentSystem();

        if (route == null ||
            targetSystem == null ||
            currentSystem == null)
        {
            return true;
        }

        RouteEndpointConfig endpoint =
            route.GetDepartureEndpoint(
                currentSystem.Id);

        if (endpoint == null)
        {
            AppLog.Warning(
                DebugLogChannel.SystemHud,
                "[SystemObjectsHUD] Cannot select exit. Endpoint is null. " +
                "Route=" + route.Id +
                " CurrentSystem=" + currentSystem.Id);
            return true;
        }

        SystemTransitionController2 transitionController =
            Object.FindFirstObjectByType<SystemTransitionController2>();
        if (transitionController == null)
        {
            AppLog.Error(DebugLogChannel.SystemHud,
                "[SystemObjectsHUD] SystemTransitionController2 was not found on SystemScene.");
            return true;
        }

        if (!transitionController.ValidateSystemExitSelection(currentSystem.Id, targetSystem.Id))
            return true;

        PublishCloseRequest();
        SelectTargetMarkerForSystemExit(
            targetSystem,
            endpoint.ExitPoint);

        if (_eventBus != null)
        {
            _eventBus.Publish(
                new RouteExitMapChangedEvent(
                    route,
                    currentSystem.Id,
                    targetSystem.Id,
                    endpoint.ExitPoint,
                    route.GetEntryPoint(targetSystem.Id),
                    _configService?.GameVisualConfig?.SystemExitVisualSize ?? GameVisualConfig.DefaultSystemExitVisualSize));
        }

        return true;
    }

    private void SelectTargetMarkerForPlanet(
        PlanetConfig planet)
    {
        if (_targetService == null ||
            planet == null)
            return;

        Vector3 position =
            GetPlanetCurrentPosition(planet);

        _targetService.TrySelectTarget(
                planet.Id,
                SystemGameplayTargetType.Planet,
                new Vector2(position.x, position.y),
                true,
                true,
                true,
                out TargetSelectionFailReason2A failReason);
    }

    private void SelectTargetMarkerForStation(
        StationConfig station)
    {
        if (_targetService == null ||
            station == null)
            return;

        Vector3 position =
            new Vector3(
                station.LocalOffset.x,
                station.LocalOffset.y,
                0f);

        _targetService.TrySelectTarget(
                station.Id,
                SystemGameplayTargetType.Station,
                new Vector2(position.x, position.y),
                true,
                true,
                true,
                out TargetSelectionFailReason2A failReason);
    }

    private void SelectTargetMarkerForSystemExit(
        StarSystemConfig targetSystem,
        Vector3 exitPoint)
    {
        if (_targetService == null ||
            targetSystem == null)
            return;

        _targetService.TrySelectTarget(
                targetSystem.Id,
                SystemGameplayTargetType.TravelPoint,
                new Vector2(exitPoint.x, exitPoint.y),
                true,
                true,
                true,
                out TargetSelectionFailReason2A failReason);
    }

    private Vector3 GetPlanetCurrentPosition(
        PlanetConfig planet)
    {
        if (_orbitalMotionService == null ||
            planet == null ||
            planet.PlanetOrbit == null)
        {
            return Vector3.zero;
        }

        return _orbitalMotionService
            .GetPlanetCurrentPosition(
                planet.PlanetOrbit);
    }

    private void PublishCloseRequest()
    {
        HidePanel();

        if (_eventBus != null)
            _eventBus.Publish(
                new SystemObjectsPanelCloseRequestedEvent2A());
    }

    private StarSystemConfig GetCurrentSystem()
    {
        if (_gameSessionService == null ||
            _gameSessionService.State == null ||
            _gameSessionService.State.Player == null ||
            _configService == null)
        {
            AppLog.Warning(
                DebugLogChannel.SystemHud,
                "[SystemObjectsHUD] Cannot resolve current system. " +
                "Session=" + (_gameSessionService != null) +
                " Config=" + (_configService != null));
            return null;
        }

        string systemId =
            _gameSessionService
                .State
                .Player
                .CurrentSystemId;

        if (string.IsNullOrWhiteSpace(systemId))
        {
            AppLog.Warning(
                DebugLogChannel.SystemHud,
                "[SystemObjectsHUD] CurrentSystemId is empty.");
            return null;
        }

        bool found =
            _configService.TryGetStarSystem(
            systemId,
            out StarSystemConfig system);

        return system;
    }

    private List<RouteConfig> GetRoutesForSystem(
    string systemId)
    {
        List<RouteConfig> result = new();
        HashSet<string> addedRouteIds = new();

        if (string.IsNullOrWhiteSpace(systemId) ||
            _configService == null)
        {
            AppLog.Warning(
                DebugLogChannel.SystemHud,
                "[SystemObjectsHUD] Cannot collect routes. " +
                "SystemId=" + systemId +
                " Config=" + (_configService != null));
            return result;
        }

        IReadOnlyList<StarSystemConfig> systems =
            _configService.GetAllStarSystems();

        if (systems == null)
        {
            AppLog.Warning(
                DebugLogChannel.SystemHud,
                "[SystemObjectsHUD] GetAllStarSystems returned null.");
            return result;
        }

        for (int systemIndex = 0;
             systemIndex < systems.Count;
             systemIndex++)
        {
            StarSystemConfig system = systems[systemIndex];

            if (system == null ||
                system.Routes == null)
            {
                continue;
            }

            for (int routeIndex = 0;
                 routeIndex < system.Routes.Count;
                 routeIndex++)
            {
                RouteConfig route = system.Routes[routeIndex];

                if (route == null ||
                    string.IsNullOrWhiteSpace(route.Id) ||
                    !route.ContainsSystem(systemId) ||
                    addedRouteIds.Contains(route.Id))
                {
                    continue;
                }

                addedRouteIds.Add(route.Id);
                result.Add(route);
            }
        }

        return result;
    }

    private static bool IsSystemScene()
    {
        return SceneManager
            .GetActiveScene()
            .name == "SystemScene";
    }

    private void ApplyHeight(int visualRows)
    {
        if (panelRect == null)
            return;

        float height =
            headerHeight +
            verticalPadding +
            visualRows * rowHeight;

        if (rowsText != null)
            height = Mathf.Max(height, 82f + rowsText.GetPreferredValues(rowsText.text,
                Mathf.Max(1f, panelRect.rect.width - 24f), Mathf.Infinity).y);

        height =
            Mathf.Clamp(
                height,
                minPanelHeight,
                maxPanelHeight);

        panelRect.SetSizeWithCurrentAnchors(
            RectTransform.Axis.Vertical,
            height);
    }

    private static bool TryGetIndex(
        string linkId,
        string prefix,
        out int index)
    {
        index = -1;

        if (!linkId.StartsWith(
                prefix,
                System.StringComparison.Ordinal))
        {
            return false;
        }

        string rawIndex =
            linkId.Substring(prefix.Length);

        return int.TryParse(rawIndex, out index);
    }

    private void ResolveSerializedReferences()
    {
        if (panelRoot == null)
        {
            Transform panel =
                transform.Find("SystemObjectsListPanel");

            if (panel != null)
                panelRoot = panel.gameObject;
        }

        if (panelRect == null && panelRoot != null)
            panelRect = panelRoot.GetComponent<RectTransform>();

        if (headerText == null && panelRoot != null)
        {
            Transform header =
                panelRoot.transform.Find("HeaderText");

            if (header != null)
                headerText = header.GetComponent<TMP_Text>();
        }

        if (headerClickRelay == null && headerText != null)
            headerClickRelay = headerText.GetComponent<SystemHudPointerClickRelay2A>();

        if (rowsText == null && panelRoot != null)
        {
            Transform rows =
                panelRoot.transform.Find("RowsText");

            if (rows != null)
                rowsText = rows.GetComponent<TMP_Text>();
        }

        if (rowsClickRelay == null && rowsText != null)
            rowsClickRelay = rowsText.GetComponent<SystemHudPointerClickRelay2A>();

        if (systemTitleClickRelay == null)
        {
            Transform systemTitle =
                transform.Find("GroupLeft/System/SystemText");

            if (systemTitle != null)
                systemTitleClickRelay =
                    systemTitle.GetComponent<SystemHudPointerClickRelay2A>();
        }
    }
}
