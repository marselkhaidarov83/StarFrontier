using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed class SystemMapDestinationController2 : CustomMonoBehaviour
{
    [Header("Click Sources")]
    [SerializeField] private SystemMapClickArea2 mapClickArea;
    [SerializeField] private List<PlanetSelectableView2> planetViews = new();

    public void SetSelectableViews(List<PlanetSelectableView2> views)
    {
        LogCustom("SetSelectableViews");
        planetViews = views;
        LogCustom("planetViews.Count = " + planetViews.Count);
        Unsubscribe();
        LogCustom("Unsubscribe");
        Subscribe();
        LogCustom("Subscribe");
    }

    [Header("Visuals")]
    [SerializeField] private SystemDestinationMarkerController2 markerController;
    [SerializeField] private Canvas systemCanvas;

    private SimpleEventBus _simpleEventBus;
    private ISystemTravelService _systemTravelService;
    private IOrbitalMotionService _orbitalMotionService;
    private IGameTimeService _gameTimeService;
    private ITargetService2A _targetService;
    private IGameSessionService _gameSessionService;
    private IConfigService _configService;
    private IPlayerAttackService _attackService;
    private SystemRadarOverlay2A _radarOverlay;

    private PlanetSelectableView2 _selectedPlanetView;
    private PlanetConfig _selectedPlanetData;

    private void Start()
    {
        LogCustom("Start");

        _simpleEventBus = Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();
        _systemTravelService = Bootstrapper.Instance.ServiceRegistry.Get<ISystemTravelService>();
        _orbitalMotionService = Bootstrapper.Instance.ServiceRegistry.Get<IOrbitalMotionService>();
        _gameTimeService = Bootstrapper.Instance.ServiceRegistry.Get<IGameTimeService>();
        _targetService = Bootstrapper.Instance.ServiceRegistry.Get<ITargetService2A>();
        _gameSessionService = Bootstrapper.Instance.ServiceRegistry.Get<IGameSessionService>();

        if (_simpleEventBus == null)
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemMapDestinationController2),
                "_simpleEventBus not found.");

        if (_systemTravelService == null)
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemMapDestinationController2),
                "ISystemTravelService not found.");

        if (_orbitalMotionService == null)
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemMapDestinationController2),
                "IOrbitalMotionService not found.");

        if (_gameTimeService == null)
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemMapDestinationController2),
                "IGameTimeService not found.");

        var registry = Bootstrapper.Instance.ServiceRegistry;
        _configService = registry.Get<IConfigService>();
        registry.TryGet(out _attackService);
        _radarOverlay = SystemRadarOverlay2A.Attach(systemCanvas, GetComponent<SystemCameraController2A>(),
            _gameSessionService, _configService);
        Subscribe();
    }

    private void Update()
    {
        double startedAt =
            Time.realtimeSinceStartupAsDouble;

        double updateMarkerMs = 0.0;

        try
        {
            double phaseStartedAt =
                Time.realtimeSinceStartupAsDouble;

            UpdateMovingPlanetDestinationMarker();

            updateMarkerMs =
                (Time.realtimeSinceStartupAsDouble - phaseStartedAt) * 1000.0;
        }
        finally
        {
            double elapsedMs =
                (Time.realtimeSinceStartupAsDouble - startedAt) * 1000.0;

            string details =
                "Name=" + name +
                " | HasSelectedPlanet=" + (_selectedPlanetData != null) +
                " | HasSelectedPlanetView=" + (_selectedPlanetView != null) +
                " | HasMarkerController=" + (markerController != null) +
                " | UpdateMarkerMs=" + updateMarkerMs.ToString("F3");

            VisualUpdateAggregateLog.Record(
                "SystemMapDestinationController2.Update",
                elapsedMs,
                details);

            VisualUpdatePerfLog.LogIfSlow(
                "SystemMapDestinationController2.Update",
                startedAt,
                details);
        }
    }

    private void OnDestroy()
    {
        if (_radarOverlay != null) Destroy(_radarOverlay.gameObject);
        Unsubscribe();
    }

    private void Subscribe()
    {
        if (mapClickArea != null)
            mapClickArea.EmptyMapClicked += OnEmptyMapClicked;

        if (_simpleEventBus != null)
        {
            _simpleEventBus.Subscribe<RouteExitMapChangedEvent>(OnRouteExitMapChanged);
            _simpleEventBus.Subscribe<PlanetSelectedEvent>(OnPlanetSelected);
            _simpleEventBus.Subscribe<SystemMapPointClickedEvent>(OnMapPointClicked);
            _simpleEventBus.Subscribe<StationSelectedEvent>(OnStationSelected);
            _simpleEventBus.Subscribe<DestinationSelectedEvent>(OnStationDestinationSelected);
            _simpleEventBus.Subscribe<SystemTravelCancelledEvent>(OnTravelCancelled);
            _simpleEventBus.Subscribe<SystemTravelCompletedEvent>(OnTravelCompleted);
            _simpleEventBus.Subscribe<TargetChangedEvent2A>(OnTargetChanged);
        }
    }

    private void Unsubscribe()
    {
        if (mapClickArea != null)
            mapClickArea.EmptyMapClicked -= OnEmptyMapClicked;

        if (_simpleEventBus != null)
        {
            _simpleEventBus.Unsubscribe<RouteExitMapChangedEvent>(OnRouteExitMapChanged);
            _simpleEventBus.Unsubscribe<PlanetSelectedEvent>(OnPlanetSelected);
            _simpleEventBus.Unsubscribe<SystemMapPointClickedEvent>(OnMapPointClicked);
            _simpleEventBus.Unsubscribe<StationSelectedEvent>(OnStationSelected);
            _simpleEventBus.Unsubscribe<DestinationSelectedEvent>(OnStationDestinationSelected);
            _simpleEventBus.Unsubscribe<SystemTravelCancelledEvent>(OnTravelCancelled);
            _simpleEventBus.Unsubscribe<SystemTravelCompletedEvent>(OnTravelCompleted);
            _simpleEventBus.Unsubscribe<TargetChangedEvent2A>(OnTargetChanged);
        }
    }

    private void OnTargetChanged(TargetChangedEvent2A evt)
    {
        if (evt == null || !evt.HasTarget || evt.TargetType != SystemGameplayTargetType.Loot)
            return;
        // Hide the previous destination without clearing the newly selected loot target.
        _selectedPlanetView = null;
        _selectedPlanetData = null;
        markerController?.HideAll();
        AppLog.Info(DebugLogChannel.Loot,
            "[LOOT_SELECTION_CLEARED_DESTINATION_MARKER] Id=" + evt.TargetId);
    }

    private void OnTravelCancelled(SystemTravelCancelledEvent evt)
    {
        ClearPlanetSelectionAndMarker();
    }

    private void OnTravelCompleted(SystemTravelCompletedEvent evt)
    {
        string systemId = _gameSessionService?.State?.Player?.CurrentSystemId;
        var station = _gameSessionService?.State?.Galaxy?.Systems?.Find(x => x != null && x.SystemId == systemId)?.Station;
        if (evt.DestinationType == TravelDestinationType.Station && station?.Level == 0)
        {
            // An unbuilt station cannot dock: finish only the route preview and keep its selection.
            _selectedPlanetView = null; _selectedPlanetData = null;
            markerController?.HideAll();
            return;
        }
        ClearPlanetSelectionAndMarker();
    }

    private void ClearPlanetSelectionAndMarker()
    {
        _selectedPlanetView =
            null;

        _selectedPlanetData =
            null;

        if (_targetService != null)
        {
            _targetService.ClearTarget();
        }

        if (markerController != null)
        {
            markerController.HideAll();
        }
    }

    private void OnPlanetSelected(PlanetSelectedEvent evt)
    {
        LogCustom("Planet clicked");

        if (_systemTravelService == null)
            return;

        PlanetConfig planetData = evt.Planet;

        if (planetData == null)
            return;

        LogCustom("Planet clicked: " + planetData.Id);

        var view = FindPlanetView(planetData.Id);
        Vector3 position = view != null ? view.transform.position : GetPlanetCurrentPosition(planetData);
        _attackService?.ClearSelectedTargetIfNoAssignedWeapons();

        if (PlayerRadarRules.PlanetClickDestination(CanNavigateToPlanet(position)) == TravelDestinationType.MapPoint)
        {
            OnEmptyMapClicked(evt.MapClickPosition ?? new Vector3(position.x, position.y, -2f));
            return;
        }

        _selectedPlanetData = planetData;
        _selectedPlanetView = view;
        _targetService?.TrySelectTarget(planetData.Id, SystemGameplayTargetType.Planet,
            new Vector2(position.x, position.y), true, true, true, out _);
        _systemTravelService.SetPlanetDestination(planetData);

        if (markerController != null)
            markerController.ShowPlanetDestination(position, planetData);

        LogCustom("Planet selected: " + planetData.Id);
    }

    private void OnStationSelected(StationSelectedEvent evt)
    {
        LogCustom("Station clicked");

        if (_systemTravelService == null)
            return;

        if (evt == null || evt.Station == null)
            return;

        _selectedPlanetView = null;
        _selectedPlanetData = null;

        StationConfig stationData = evt.Station;
        var player = _gameSessionService?.State?.Player;
        if (player?.CurrentStationId == stationData.Id)
            return;

        var path = player?.StartingPath;
        bool awaitingDeparture = path is { Version: StartingPathState.CurrentVersion,
            Step: StartingPathStep.FindRangerBase, RangerDeparturePending: true } && path.StationId == stationData.Id;
        if (!awaitingDeparture || _systemTravelService.State?.Destination?.StationId != stationData.Id)
            _systemTravelService.SetStationDestination(stationData, startImmediately: !awaitingDeparture);

        LogCustom("Station selected: " + stationData.Id);
    }

    private void OnStationDestinationSelected(DestinationSelectedEvent evt)
    {
        if (evt.DestinationType != TravelDestinationType.Station) return;
        var station = _systemTravelService?.State?.Destination?.StationData;
        if (station == null) return;
        _selectedPlanetView = null;
        _selectedPlanetData = null;
        markerController?.ShowStationDestination(station.LocalOffset, station);
    }

    private PlanetSelectableView2 FindPlanetView(string planetId)
    {
        if (string.IsNullOrWhiteSpace(planetId))
            return null;

        if (planetViews == null)
            return null;

        foreach (PlanetSelectableView2 view in planetViews)
        {
            if (view == null)
                continue;

            if (view.Planet == null)
                continue;

            if (view.Planet.Id == planetId)
                return view;
        }

        return null;
    }

    private void OnMapPointClicked(SystemMapPointClickedEvent evt)
    {
        _attackService?.ClearSelectedTargetIfNoAssignedWeapons();
        OnEmptyMapClicked(evt.Position);
    }

    private void OnEmptyMapClicked(Vector3 mapPosition)
    {
        if (_systemTravelService == null)
            return;

        if (_gameSessionService?.State?.Player?.StartingPath is
            { Version: StartingPathState.CurrentVersion, Step: StartingPathStep.WakeUp })
            return;

        _selectedPlanetView = null;
        _selectedPlanetData = null;

        if (_targetService != null)
            _targetService.ClearTarget();

        _systemTravelService.SetMapPointDestination(mapPosition);

        if (_systemTravelService.State == null ||
            _systemTravelService.State.Destination == null ||
            _systemTravelService.State.Destination.Type != TravelDestinationType.MapPoint)
        {
            if (markerController != null)
                markerController.HideAll();

            return;
        }

        if (markerController != null)
            markerController.ShowMapPointDestination(mapPosition);

        LogCustom("Map point selected: " + mapPosition);
    }

    private void OnRouteExitMapChanged(RouteExitMapChangedEvent evt)
    {
        if (evt == null)
        {
            LogCustom("OnRouteExitMapChanged evt is null");
            return;
        }

        if (evt.RouteConfig == null)
        {
            LogCustom("OnRouteExitMapChanged RouteConfig is null");
            return;
        }

        _selectedPlanetView = null;
        _selectedPlanetData = null;

        LogCustom(
            "OnRouteExitMapChanged.Route = " + evt.RouteConfig.Id +
            " | From = " + evt.FromSystemId +
            " | To = " + evt.ToSystemId
        );

        _systemTravelService.SetSystemExitDestination(evt);

        if (markerController != null)
            markerController.ShowSystemExitDestination(evt);
    }

    private void UpdateMovingPlanetDestinationMarker()
    {
        if (_selectedPlanetData == null)
            return;

        if (markerController == null)
            return;

        Vector3 position = GetPlanetMarkerPosition(_selectedPlanetData);
        if (!CanNavigateToPlanet(position))
        {
            _selectedPlanetView = null;
            _selectedPlanetData = null;
            _targetService?.ClearTarget();
            markerController.ShowMapPointDestination(_systemTravelService.State.DestinationPosition);
            return;
        }

        markerController.UpdatePlanetDestinationPosition(
            position,
            _selectedPlanetData
        );
    }

    private bool CanNavigateToPlanet(Vector3 position) =>
        _systemTravelService?.State != null && PlayerRadarRules.CanNavigateToPlanet(
            _systemTravelService.State.GetCurrentPosition(), position,
            PlayerRadarRules.Range(_gameSessionService?.State?.Player, _configService));

    private Vector3 GetPlanetCurrentPosition(PlanetConfig planetData)
    {
        if (_orbitalMotionService == null || _gameTimeService == null || planetData == null)
            return Vector3.zero;

        return _orbitalMotionService.GetPlanetCurrentPosition(planetData.PlanetOrbit);
    }

    private Vector3 GetPlanetMarkerPosition(PlanetConfig planetData)
    {
        if (_selectedPlanetView != null)
            return _selectedPlanetView.transform.position;

        return GetPlanetCurrentPosition(planetData);
    }
}
