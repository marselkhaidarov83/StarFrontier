using UnityEngine;
using UnityEngine.UI;

public class SystemMapHUDController : CustomMonoBehaviour
{
    [Header("Screen Roots")]
    [SerializeField] private GameObject systemMapHUDRoot;
    [SerializeField] private GameObject systemMapRightBottomHUDRoot;
    [SerializeField] private RectTransform tutorialTopHud;

    [Header("Objects")]
    [SerializeField] private Button openGalaxyButton;
    [SerializeField] private Button openSystemObjectsButton;
    [SerializeField] private Sprite missionButtonSprite;
    [SerializeField] private Sprite flightJournalButtonSprite;

    private SimpleEventBus eventBus;
    private IGameStateMachine gameStateMachine;
    private IGameSessionService gameSessionService;
    private StartingPathService _startingPath;
    private TutorialButtonHint2A _galaxyMapHint;
    private TutorialButtonHint2A _tradePlanetListHint;
    private SystemObjectsListHud2A _objectsList;

    private SystemMissionPanel2A _missionPanel;
    private SystemFlightJournal2A _flightJournal;
    private SystemStationPanel2A _stationPanel;

    public RectTransform TutorialTopHud => tutorialTopHud;

    public void Initialize()
    {
        eventBus = Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();
        gameStateMachine = Bootstrapper.Instance.ServiceRegistry.Get<IGameStateMachine>();
        gameSessionService = Bootstrapper.Instance.ServiceRegistry.Get<IGameSessionService>();
        _startingPath = Bootstrapper.Instance.ServiceRegistry.Get<StartingPathService>();
        _objectsList = FindFirstObjectByType<SystemObjectsListHud2A>(FindObjectsInactive.Include);
        if (openSystemObjectsButton != null)
            _tradePlanetListHint = new TutorialButtonHint2A(openSystemObjectsButton, null, "Список планет",
                roundBackdrop: true);
        SubscribeToEvents();
        BindButtons();
        if (openGalaxyButton != null)
        {
            _missionPanel = GetComponent<SystemMissionPanel2A>();
            if (_missionPanel == null)
                _missionPanel = gameObject.AddComponent<SystemMissionPanel2A>();
            _missionPanel.Initialize(openGalaxyButton, missionButtonSprite);
            _flightJournal = GetComponent<SystemFlightJournal2A>() ?? gameObject.AddComponent<SystemFlightJournal2A>();
            _flightJournal.Initialize(openGalaxyButton, flightJournalButtonSprite, systemMapHUDRoot,
                gameSessionService, eventBus, _startingPath,
                Bootstrapper.Instance.ServiceRegistry.Get<IGameTimePauseScopeService>());
        }
        _stationPanel = GetComponent<SystemStationPanel2A>() ?? gameObject.AddComponent<SystemStationPanel2A>();
        _stationPanel.Initialize();
        if (openGalaxyButton != null)
        {
            StartingPathUi.CreateFlightPrompt(systemMapHUDRoot, openGalaxyButton, _startingPath, tutorialTopHud);
            _galaxyMapHint = new TutorialButtonHint2A(openGalaxyButton, null, "Карта галактики", roundBackdrop: true);
            var colors = openGalaxyButton.colors;
            colors.disabledColor = new Color(.70f, .66f, .61f, .85f);
            openGalaxyButton.colors = colors;
        }
        RefreshMapButtons();
        SetSystemHudVisible(false);

        if (IsDebug())
            AppLog.Info(DebugLogChannel.SystemHud,
                typeof(SystemMapHUDController),
                "initialized");
    }

    private void LateUpdate() => RefreshMapButtons();

    private void RefreshMapButtons()
    {
        if (openGalaxyButton != null)
        {
            openGalaxyButton.interactable = _startingPath?.CanOpenGalaxyMap != false;
            _galaxyMapHint?.SetVisible(openGalaxyButton.isActiveAndEnabled && openGalaxyButton.interactable &&
                (_startingPath?.ShouldHighlightGalaxyMap == true ||
                 (_startingPath?.GuideReturnGalaxy == true && !_startingPath.IsReturnFlight)));
        }

        if (openSystemObjectsButton != null)
        {
            openSystemObjectsButton.interactable = _startingPath?.AreSystemObjectsLocked != true;
            _tradePlanetListHint?.SetVisible(openSystemObjectsButton.isActiveAndEnabled &&
                openSystemObjectsButton.interactable && _startingPath?.GuideSystemList == true &&
                _objectsList?.IsOpen != true);
        }
        _missionPanel?.SetButtonInteractable(_startingPath?.CanOpenSystemMissionList != false);
    }

    private void OnDestroy()
    {
        UnsubscribeFromEvents();
        UnbindButtons();
    }

    private void SubscribeToEvents()
    {
        if (eventBus == null)
            return;

        eventBus.Subscribe<GalaxyEnteredEvent>(OnGalaxyEntered);
        eventBus.Subscribe<StarSystemEnteredEvent>(OnSystemEntered);
        eventBus.Subscribe<StationVisitChangedEvent>(OnStationVisitChanged);
        eventBus.Subscribe<PlanetEnteredEvent>(OnPlanetEntered);
        eventBus.Subscribe<ExitMapChangedEvent>(OnExitMapChanged);

        if (IsDebug())
            AppLog.Info(DebugLogChannel.SystemHud,
                typeof(SystemMapHUDController),
                "events subscribed");
    }

    private void UnsubscribeFromEvents()
    {
        if (eventBus == null)
            return;

        eventBus.Unsubscribe<GalaxyEnteredEvent>(OnGalaxyEntered);
        eventBus.Unsubscribe<StarSystemEnteredEvent>(OnSystemEntered);
        eventBus.Unsubscribe<StationVisitChangedEvent>(OnStationVisitChanged);
        eventBus.Unsubscribe<PlanetEnteredEvent>(OnPlanetEntered);
        eventBus.Unsubscribe<ExitMapChangedEvent>(OnExitMapChanged);

        if (IsDebug())
            AppLog.Info(DebugLogChannel.SystemHud,
                typeof(SystemMapHUDController),
                "events unsubscribed");
    }

    private void OnGalaxyEntered(GalaxyEnteredEvent evt)
    {
        _missionPanel?.Close();
        SetSystemHudVisible(false);

        if (IsDebug())
            AppLog.Info(DebugLogChannel.SystemHud,
                typeof(SystemMapHUDController),
                "galaxy entered");
    }

    private void OnSystemEntered(StarSystemEnteredEvent evt)
    {
        SetSystemHudVisible(true);

        if (IsDebug())
            AppLog.Info(DebugLogChannel.SystemHud,
                typeof(SystemMapHUDController),
                "system entered");
    }

    private void OnExitMapChanged(ExitMapChangedEvent evt)
    {
        SetSystemHudVisible(true);
    }


    private void OnStationVisitChanged(StationVisitChangedEvent evt)
    {
        var player = gameSessionService.State?.Player;
        bool visible = !evt.Inside && player != null && player.CurrentSystemId == evt.SystemId &&
            string.IsNullOrEmpty(player.CurrentPlanetId);
        if (evt.Inside) _missionPanel?.Close();
        SetSystemHudVisible(visible);
    }

    private void OnPlanetEntered(PlanetEnteredEvent evt)
    {
        _missionPanel?.Close();
        SetSystemHudVisible(false);

        if (IsDebug())
            AppLog.Info(DebugLogChannel.SystemHud,
                typeof(SystemMapHUDController),
                "planet entered");
    }

    private void SetSystemHudVisible(bool visible)
    {
        if (!visible) _flightJournal?.Close();

        if (systemMapHUDRoot != null)
            systemMapHUDRoot.SetActive(visible);

        if (systemMapRightBottomHUDRoot != null)
            systemMapRightBottomHUDRoot.SetActive(visible);
    }

    private void BindButtons()
    {
        if (openGalaxyButton != null)
            openGalaxyButton.onClick.AddListener(OnOpenGalaxyClicked);

        if (openSystemObjectsButton != null)
        {
            openSystemObjectsButton.onClick.RemoveListener(OnOpenSystemObjectsClicked);
            openSystemObjectsButton.onClick.AddListener(OnOpenSystemObjectsClicked);
        }
    }

    private void UnbindButtons()
    {
        if (openGalaxyButton != null)
            openGalaxyButton.onClick.RemoveListener(OnOpenGalaxyClicked);

        if (openSystemObjectsButton != null)
            openSystemObjectsButton.onClick.RemoveListener(OnOpenSystemObjectsClicked);
    }    

    private void OnOpenSystemObjectsClicked()
    {
        if (_startingPath?.AreSystemObjectsLocked == true) return;
        eventBus?.Publish(new SystemObjectsPanelRequestedEvent2A());
    }

    private void OnOpenGalaxyClicked()
    {
        if (_startingPath?.CanOpenGalaxyMap == false) return;
        gameStateMachine.Enter(new GalaxyState());
        // if (eventBus != null)
            // eventBus?.Publish(new GalaxyEnteredEvent());
    }
}
