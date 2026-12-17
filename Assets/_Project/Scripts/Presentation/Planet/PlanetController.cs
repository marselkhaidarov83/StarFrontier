using UnityEngine;
using UnityEngine.UI;

public class PlanetController : CustomMonoBehaviour
{
    [Header("Screen Roots")]
    [SerializeField] private GameObject planetRoot;
    [SerializeField] private GameObject governmentBlock;
    [SerializeField] private GameObject marketBlock;
    [SerializeField] private GameObject hangarBlock;
    [SerializeField] private GameObject fuelBlock;

    [Header("Background")]
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Sprite hubBackground;
    [SerializeField] private Sprite frontierBackground;
    [SerializeField] private Sprite miningBackground;
    [SerializeField] private Sprite industrialBackground;
    [SerializeField] private Sprite scienceBackground;
    [SerializeField] private Sprite deadBackground;
    [SerializeField] private Sprite fallbackBackground;
    // [Header("Texts")]

    // [SerializeField]
    // private TMP_Text systemNameText;

    // [SerializeField]
    // private TMP_Text economyText;

    // [SerializeField]
    // private TMP_Text dangerText;

    // [Header("Buttons")]

    [SerializeField] private Button openSystemButton;

    [SerializeField] private Button openHangarButton;

    [SerializeField] private Button openMarketButton;

    [SerializeField] private Button openGovernmentButton;
    [SerializeField] private Button refuelButton;

    // [Header("Optional Root References")]

    // [SerializeField]
    // private GameObject systemScreenRoot;

    // [SerializeField]
    // private GameObject galaxyMapScreenRoot;

    // [Header("Controllers")]
    // [SerializeField] private MarketScreenController marketScreenController;

    private SimpleEventBus eventBus;
    private IGameSessionService gameSessionService;
    // private IRefuelService refuelService;
    private IConfigService configService;
    private ISystemTravelService _systemTravelService;
    private IOrbitalMotionService _orbitalMotionService;
    private IGameTimeService _gameTimeService;
    private IConfigService _configService;
    private IStationVisitService _stationVisits;
    private StartingPathService _startingPath;
    private TutorialButtonHint2A _hangarHint;
    private TutorialButtonHint2A _receptionHint;
    private TutorialButtonHint2A _marketHint;
    private TutorialButtonHint2A _refuelHint;
    private TutorialButtonHint2A _takeoffHint;
    private const float StationTutorialBackdropScale = 1.18f;
    private static readonly Color LockedStationActionColor = new(.55f, .55f, .55f, .75f);
    private bool IsDockedAtStation => !string.IsNullOrEmpty(gameSessionService?.State?.Player?.CurrentStationId);
    private bool StationActionsLocked => IsDockedAtStation && _startingPath?.AreSystemMapActionsLocked == true;
    private bool StationServicesLocked => IsDockedAtStation && TutorialInProgress;
    private bool CanOpenMarket => _startingPath?.IsPlanetMarketLocked != true;
    private bool CanOpenRefuel => _startingPath?.IsPlanetRefuelLocked != true;
    private bool CanOpenHangar => !StationActionsLocked || _startingPath.ShouldHighlightHangar ||
        _startingPath.Step == StartingPathStep.ReturnToReception;
    private bool CanOpenMissions => !StationActionsLocked || _startingPath.ShouldHighlightReception;
    private bool TutorialInProgress =>
        _startingPath?.Step is not (null or StartingPathStep.None or StartingPathStep.Completed);
    private Color _planetBackgroundColor = Color.white;
    // private ITravelService _travelService;
    // private GalaxyGraphModel _galaxyGraph;

    // private bool _isInitialized;
    // private bool _isSubscribed;

    private GameObject _researchBlock;
    private StationResearchPanelController _researchPanel;
    private Button _researchButton;
    private Button _sectorMaps;
    private Button _returnShip;
    private TutorialButtonHint2A _mapsHint;
    private TutorialButtonHint2A _returnShipHint;
    private PlayerRecoveryService _recovery;
    private PlayerRecoveryView _recoveryView;
    private StationConstructionPaymentPanel2A _mapPayment;

    public void BindRecoveryView(PlayerRecoveryView view) => _recoveryView = view;

    private void OpenSectorMaps()
    {
        if (!_sectorMaps.interactable || _mapPayment != null && _mapPayment.IsOpen) return;
        var objects = FindFirstObjectByType<SystemObjectsListHud2A>(FindObjectsInactive.Include);
        var template = objects != null ? objects.transform.Find("SystemObjectsListPanel") : null;
        if (template == null) return;
        var source = new SectorMapPaymentService(gameSessionService, configService,
            Bootstrapper.Instance.ServiceRegistry.Get<IStationCardService>(), _startingPath, eventBus);
        if (_mapPayment == null) _mapPayment = planetRoot.AddComponent<StationConstructionPaymentPanel2A>();
        _mapPayment.Initialize(template, source, gameSessionService, _gameTimeService,
            id => configService.GetItemConfigById(id)?.DisplayName, _ => RefreshStationButtons(),
            resource => resource == StationPaymentResource.Credits ? configService.GetItemConfigById("item_credits_01")?.Icon :
                resource == StationPaymentResource.Diamonds ? configService.GetItemConfigById("item_diamonds_01")?.Icon :
                Resources.Load<Sprite>("icon_astralite_generic_01"));
        _mapPayment.OpenSectorMap(gameSessionService.State.Player.CurrentSystemId);
    }

    private void RefreshSectorMaps()
    {
        if (_sectorMaps == null || !planetRoot.activeInHierarchy) return;
        var state = gameSessionService.State;
        bool visible = _researchButton.gameObject.activeSelf && IsDockedAtStation &&
            configService.GetStarSystemConfigById(state.Player.CurrentSystemId)?.Station?.StationType == StationType.RangerBase &&
            state.Galaxy.Sectors.Exists(s => s != null && !s.IsUnlocked);
        if (visible != _sectorMaps.gameObject.activeSelf) _sectorMaps.gameObject.SetActive(visible);
        _sectorMaps.interactable = visible && _startingPath.SectorMapsAvailable;
        _mapsHint.SetVisible(visible && _startingPath.GuideSectorMap && _mapPayment?.IsOpen != true);
    }

    private void CreateResearchPanel()
    {
        if (_researchPanel != null || planetRoot == null) return;
        var services = Bootstrapper.Instance.ServiceRegistry;
        _researchBlock = new GameObject("StationResearchBlock", typeof(RectTransform));
        _researchBlock.layer = planetRoot.layer; _researchBlock.SetActive(false);
        StationResearchPanelView2A.AttachToLocation(_researchBlock.GetComponent<RectTransform>(), planetRoot.transform,
            governmentBlock != null ? governmentBlock.transform : null, backgroundImage != null ? backgroundImage.transform : null);
        _researchPanel = _researchBlock.AddComponent<StationResearchPanelController>();
        var canvas = planetRoot.GetComponentInParent<Canvas>(true);
        var template = governmentBlock != null ? governmentBlock.GetComponentInChildren<TMPro.TMP_Text>(true) : null;
        if (template == null && canvas != null) template = canvas.GetComponentInChildren<TMPro.TMP_Text>(true);
        _researchPanel.Initialize(template, services.Get<IResearchService>(), gameSessionService,
            services.Get<IStationCardService>(), services.Get<IStationInfrastructureService>(), configService,
            _gameTimeService, eventBus);
        _researchButton = CreateStationButton("OpenResearchButton", ResearchButtonIcon2A.Symbol.Atom, 210);
        _researchButton.onClick.AddListener(() => OpenStationResearch());
        _sectorMaps = CreateStationButton("Карты секторов", ResearchButtonIcon2A.Symbol.Constellation, 319);
        _sectorMaps.onClick.AddListener(OpenSectorMaps);
        _mapsHint = new TutorialButtonHint2A(_sectorMaps, template, "Карты секторов", labelOnRight: true);
        _recovery = services.Get<PlayerRecoveryService>();
        _returnShip = CreateStationButton("Вернуть корабль", ResearchButtonIcon2A.Symbol.ReturnShip, 428);
        _returnShip.onClick.AddListener(() => _recoveryView?.OpenConfirmation());
        _returnShipHint = new TutorialButtonHint2A(_returnShip, template, "Вернуть корабль", labelOnRight: true);
    }

    private Button CreateStationButton(string name, ResearchButtonIcon2A.Symbol symbol, float top)
    {
        var rect = ResearchPanelUi2A.Rect(planetRoot.transform, name);
        rect.gameObject.AddComponent<Image>().color = Color.clear;
        var icon = ResearchPanelUi2A.Rect(rect, symbol.ToString())
            .gameObject.AddComponent<ResearchButtonIcon2A>();
        ResearchPanelUi2A.Stretch(icon.rectTransform);
        icon.color = MissionPanelStyle2A.ActionAccent;
        icon.raycastTarget = false;
        icon.FilledBackground = true;
        icon.Icon = symbol;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = icon;
        ConfigureLockedButtonColor(button);
        ResearchPanelUi2A.Place(rect, 16, top, 104, 104);
        rect.gameObject.SetActive(false);
        return button;
    }

    public bool OpenStationResearch()
    {
        if (TutorialInProgress) return false;

        if (_researchBlock != null)
            StationResearchPanelView2A.AttachToLocation(_researchBlock.GetComponent<RectTransform>(), planetRoot.transform,
                governmentBlock != null ? governmentBlock.transform : null, backgroundImage != null ? backgroundImage.transform : null);
        if (_researchPanel == null || !_researchPanel.TryOpen()) return false;
        if (governmentBlock != null) governmentBlock.SetActive(false);
        if (marketBlock != null) marketBlock.SetActive(false);
        if (hangarBlock != null) hangarBlock.SetActive(false);
        if (fuelBlock != null) fuelBlock.SetActive(false);
        return true;
    }
    private void HideResearch() { if (_researchBlock != null) _researchBlock.SetActive(false); }
    private void RefreshResearchAvailability()
    {
        if (_researchButton == null) return;
        _researchButton.interactable = !TutorialInProgress;
        var player = gameSessionService.State?.Player;
        var system = player != null ? configService.GetStarSystemConfigById(player.CurrentSystemId) : null;
        _researchButton.gameObject.SetActive(system?.Station != null &&
            StationLocationRules.IsInside(gameSessionService.State, system));
        _researchButton.transform.SetAsLastSibling();
        _sectorMaps.transform.SetAsLastSibling();
        _returnShip.transform.SetAsLastSibling();
        RefreshSectorMaps();
        RefreshShipRecovery();
    }

    private void RefreshShipRecovery()
    {
        if (_returnShip == null) return;
        bool visible = planetRoot.activeInHierarchy && _recoveryView != null && _recovery.CanOffer;
        if (visible != _returnShip.gameObject.activeSelf) _returnShip.gameObject.SetActive(visible);
        _returnShip.interactable = visible;
        _returnShipHint.SetVisible(visible && _recovery.ShouldPointToButton);
    }
    private GameObject _menuAreaHost;
    private RectTransform _menuArea;
    private readonly Vector3[] _menuAreaCorners = new Vector3[4];

    // A single owner for the landed service menu. The panel views expose their
    // actual illustration (or the stacked hangar's side-menu band).
    private void LateUpdate()
    {
        RefreshStationButtons();
        if (openSystemButton == null || planetRoot == null || !planetRoot.activeInHierarchy) return;
        var root = planetRoot.transform as RectTransform;
        var source = openSystemButton.transform as RectTransform;
        var group = source != null ? source.parent as RectTransform : null;
        if (root == null || group == null) return;

        GameObject host = null;
        if (_researchBlock != null && _researchBlock.activeInHierarchy) host = _researchBlock;
        else if (governmentBlock != null && governmentBlock.activeInHierarchy) host = governmentBlock;
        else if (marketBlock != null && marketBlock.activeInHierarchy) host = marketBlock;
        else if (hangarBlock != null && hangarBlock.activeInHierarchy) host = hangarBlock;
        else if (fuelBlock != null && fuelBlock.activeInHierarchy) host = fuelBlock;

        if (host != _menuAreaHost || _menuArea == null || !_menuArea.gameObject.activeInHierarchy)
        {
            _menuAreaHost = host;
            _menuArea = null;
            if (host == governmentBlock && host != null)
                _menuArea = host.GetComponentInChildren<PlanetGovernmentMissionPresenter>(true)?.ActionMenuArea;
            else if (host == marketBlock && host != null)
                _menuArea = host.GetComponentInChildren<MarketPanelView2A>(true)?.Header?.rectTransform;
            else if (host == hangarBlock && host != null)
            {
                foreach (var view in host.GetComponentsInChildren<HangarPanelView2A>(true))
                    if (view.isActiveAndEnabled && view.ActionMenuArea != null &&
                        view.ActionMenuArea.gameObject.activeInHierarchy)
                    { _menuArea = view.ActionMenuArea; break; }
            }
            else if (host == fuelBlock && host != null)
                _menuArea = host.GetComponentInChildren<RefuelPanelView2A>(true)?.Header?.rectTransform;
            else if (host == _researchBlock && host != null)
                _menuArea = host.GetComponentInChildren<StationResearchPanelView2A>(true)?.ActionMenuArea;
        }

        // The root and the HUD share the same Safe Area. Preserve the original
        // 10-unit gap below the 220-unit HUD, then fit before the panel content.
        const float top = 230f, margin = 35f, gap = 8f;
        float bottom = Mathf.Min(root.rect.height - 212f, top + 470f + gap);
        if (_menuArea != null && _menuArea.gameObject.activeInHierarchy)
        {
            _menuArea.GetWorldCorners(_menuAreaCorners);
            bottom = Mathf.Min(bottom,
                root.rect.yMax - root.InverseTransformPoint(_menuAreaCorners[0]).y);
        }
        else if (host != null)
            bottom = Mathf.Min(bottom, 214f + 300f);

        int count = 0;
        foreach (Transform child in group)
            if (child.gameObject.activeSelf) count++;
        float preferredHeight = Mathf.Max(90f, count * 90f + Mathf.Max(0, count - 1) * 5f);
        float maxWidth = Mathf.Max(0f, Mathf.Min(90f, root.rect.width * .2f - margin));
        float scale = Mathf.Clamp01(Mathf.Min(maxWidth / 90f,
            (bottom - top - gap) / preferredHeight));
        Vector3 targetScale = new Vector3(scale, scale, 1f);
        if (group.localScale != targetScale) group.localScale = targetScale;
        var position = new Vector2(-margin, -top);
        if (group.anchoredPosition != position) group.anchoredPosition = position;

        if (_researchButton != null && _researchButton.gameObject.activeInHierarchy)
        {
            float size = 90f * scale;
            float rowStep = size + 5f * scale;
            PlaceStationButton(_researchButton, margin, top, size);
            PlaceStationButton(_sectorMaps, margin, top + rowStep, size);
            PlaceStationButton(_returnShip, margin, top + 2f * rowStep, size);
        }
    }

    private static void PlaceStationButton(Button button, float left, float top, float size)
    {
        var rect = (RectTransform)button.transform;
        if (rect.anchoredPosition != new Vector2(left, -top) || rect.sizeDelta != new Vector2(size, size))
            ResearchPanelUi2A.Place(rect, left, top, size, size);
    }

    public void Initialize()
    {
        eventBus = Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();
        _configService = Bootstrapper.Instance.ServiceRegistry.Get<IConfigService>();
        gameSessionService = Bootstrapper.Instance.ServiceRegistry.Get<IGameSessionService>();
        configService = Bootstrapper.Instance.ServiceRegistry.Get<IConfigService>();
        _systemTravelService = Bootstrapper.Instance.ServiceRegistry.Get<ISystemTravelService>();
        _orbitalMotionService = Bootstrapper.Instance.ServiceRegistry.Get<IOrbitalMotionService>();
        _gameTimeService = Bootstrapper.Instance.ServiceRegistry.Get<IGameTimeService>();

        _stationVisits = Bootstrapper.Instance.ServiceRegistry.Get<IStationVisitService>();
        _startingPath = Bootstrapper.Instance.ServiceRegistry.Get<StartingPathService>();
        if (openHangarButton != null)
            _hangarHint = new TutorialButtonHint2A(openHangarButton,
                openHangarButton.GetComponentInChildren<TMPro.TMP_Text>(true), "Ангар",
                roundBackdrop: true, backdropScale: StationTutorialBackdropScale);
        if (openGovernmentButton != null)
            _receptionHint = new TutorialButtonHint2A(openGovernmentButton,
                openGovernmentButton.GetComponentInChildren<TMPro.TMP_Text>(true), "Миссии",
                roundBackdrop: true, backdropScale: StationTutorialBackdropScale);
        ConfigureLockedButtonColor(openSystemButton);
        if (openSystemButton != null)
            _takeoffHint = new TutorialButtonHint2A(openSystemButton, null, "Взлетайте с планеты", roundBackdrop: true,
                backdropScale: StationTutorialBackdropScale, sideLabelWidth: 420f);
        ConfigureLockedButtonColor(refuelButton);
        ConfigureLockedButtonColor(openMarketButton);
        if (openMarketButton != null)
            _marketHint = new TutorialButtonHint2A(openMarketButton, null, "Рынок", roundBackdrop: true,
                backdropScale: StationTutorialBackdropScale);
        if (refuelButton != null)
            _refuelHint = new TutorialButtonHint2A(refuelButton, null, "Заправка", roundBackdrop: true,
                backdropScale: StationTutorialBackdropScale);
        ConfigureLockedButtonColor(openHangarButton);
        ConfigureLockedButtonColor(openGovernmentButton);
        RefreshStationButtons();
        if (backgroundImage != null) _planetBackgroundColor = backgroundImage.color;
        CreateResearchPanel();
        StartingPathUi.CreateStationPanel(planetRoot, openHangarButton, _startingPath);
        BindButtons();
        SubscribeToEvents();
    }

    private void OnDestroy()
    {
        UnsubscribeFromEvents();
        UnbindButtons();
    }

    private void BindButtons()
    {
        if (openSystemButton != null)
            openSystemButton.onClick.AddListener(OnOpenSystemClicked);

        if (openHangarButton != null)
            openHangarButton.onClick.AddListener(OnOpenHangarClicked);

        if (openMarketButton != null)
            openMarketButton.onClick.AddListener(OnOpenMarketClicked);

        if (openGovernmentButton != null)
            openGovernmentButton.onClick.AddListener(OnOpenGovernmentClicked);

        if (refuelButton != null)
            refuelButton.onClick.AddListener(OnRefuelClicked);
    }

    private void UnbindButtons()
    {
        if (openSystemButton != null)
            openSystemButton.onClick.RemoveAllListeners();

        if (openHangarButton != null)
            openHangarButton.onClick.RemoveAllListeners();

        if (openMarketButton != null)
            openMarketButton.onClick.RemoveAllListeners();

        if (openGovernmentButton != null)
            openGovernmentButton.onClick.RemoveAllListeners();

        if (refuelButton != null)
            refuelButton.onClick.RemoveAllListeners();
    }

    private void OnOpenSystemClicked()
    {
        if (IsDockedAtStation)
        {
            if (!StationServicesLocked || (_startingPath.CanLaunchFirstDelivery && _startingPath.CurrentStory.Cue == default))
                TakeOffFromStation();
            return;
        }
        if (string.IsNullOrWhiteSpace(gameSessionService.State.Player.CurrentPlanetId))
        {
            PlayerAnalyticsSafe.Track(PlayerAnalyticsAction.FirstLaunch, false, "CurrentPlanetMissing");
            return;
        }
        if (_startingPath?.IsTutorialPlanetTakeoffLocked == true) return;

        if (ShipLoadoutRules.IsComponentMissing(gameSessionService.State.Player.GetActiveShip(), ShipComponentSlot.Engine))
        {
            PlayerAnalyticsSafe.Track(PlayerAnalyticsAction.FirstLaunch, false, StationVisitService.EngineNotInstalled);
            ShowMissingEngine();
            return;
        }

        Vector2 planetPosition = _orbitalMotionService.GetPlanetCurrentPosition(
                _configService.GetCurrentPlanetConfig().PlanetOrbit);
        _systemTravelService.CancelTravel();
        _systemTravelService.SetCurrentPosition(planetPosition);
        gameSessionService.State.Player.SystemMapShipPosition =
            _systemTravelService.State.GetCurrentPosition();
        gameSessionService.State.Player.CurrentPlanetId = "";

        eventBus.Publish(new StarSystemEnteredEvent(gameSessionService.State.Player.CurrentSystemId));

        if (_systemTravelService.StartPlanetTakeoff())
        {
            PlayerAnalyticsSafe.Track(PlayerAnalyticsAction.FirstLaunch, true);
            // In Play mode time already advances. In Pause mode run exactly one step.
            if (_gameTimeService.IsPaused)
                _gameTimeService.StepOneDay();
        }
        else
        {
            PlayerAnalyticsSafe.Track(PlayerAnalyticsAction.FirstLaunch, false, "TakeoffRouteUnavailable");
            AppLog.Warning(DebugLogChannel.Travel, typeof(PlanetController),
                "Could not build the planet takeoff route. Check ShipMovementConfig and the destination.");
        }
    }

    public void TakeOffFromPlanet() => OnOpenSystemClicked();

    public void TakeOffFromMission(string missionId)
    {
        if (StationServicesLocked && !_startingPath.IsFirstDelivery(missionId)) return;
        TakeOffFromPlanet();
    }

    private void TakeOffFromStation()
    {
        bool success = _stationVisits.TryTakeOff(out string reason);
        if (!success && reason == StationVisitService.EngineNotInstalled)
            ShowMissingEngine();
        AppLog.Info(DebugLogChannel.StationInterface, typeof(PlanetController),
            "Station takeoff | Success=" + success + " | Reason=" + reason);
    }

    private void ShowMissingEngine() =>
        FindFirstObjectByType<SystemTransitionController2>(FindObjectsInactive.Include)
            ?.ShowMessage(ShipLoadoutRules.EngineNotInstalledMessage, this);

    private void OnOpenHangarClicked()
    {
        if (!CanOpenHangar) return;

        HideResearch();
        if (planetRoot != null)
            planetRoot.SetActive(true);
        if (governmentBlock != null)
            governmentBlock.SetActive(false);
        if (marketBlock != null)
            marketBlock.SetActive(false);
        if (hangarBlock != null)
            hangarBlock.SetActive(true);
        if (fuelBlock != null)
            fuelBlock.SetActive(false);

        eventBus.Publish(new HangarEnteredEvent());

        if (IsDebug())
            AppLog.Info(DebugLogChannel.PlanetUi,
                typeof(PlanetController),
                "Open Hangar clicked");
    }

    public void RestoreTutorialHangar()
    {
        if (hangarBlock != null && _startingPath.ShouldRestoreTutorialHangar)
            OnOpenHangarClicked();
    }

    public void RestoreTutorialRefuel()
    {
        if (fuelBlock != null && _startingPath.ShouldRestoreTutorialRefuel)
            OnRefuelClicked();
    }

    public bool OpenMarket()
    {
        var player = gameSessionService?.State?.Player;
        if (player == null || marketBlock == null || !CanOpenMarket ||
            (string.IsNullOrEmpty(player.CurrentPlanetId) && string.IsNullOrEmpty(player.CurrentStationId))) return false;
        OnOpenMarketClicked();
        return true;
    }

    private void OnOpenMarketClicked()
    {
        if (!CanOpenMarket) return;

        HideResearch();
        if (planetRoot != null)
            planetRoot.SetActive(true);
        if (governmentBlock != null)
            governmentBlock.SetActive(false);
        if (marketBlock != null)
            marketBlock.SetActive(true);
        if (hangarBlock != null)
            hangarBlock.SetActive(false);
        if (fuelBlock != null)
            fuelBlock.SetActive(false);

        eventBus.Publish(new MarketEnteredEvent());
        if (marketBlock != null && marketBlock.activeInHierarchy)
            _startingPath?.ObserveTutorialMarketOpened();

        if (IsDebug())
            AppLog.Info(DebugLogChannel.PlanetUi,
                typeof(PlanetController),
                "Open Market clicked");
    }

    private void RefreshStationButtons()
    {
        if (_startingPath == null) return;

        bool servicesAvailable = !StationServicesLocked;
        bool launchFirstDelivery = _startingPath.CanLaunchFirstDelivery;
        if (openSystemButton != null)
            openSystemButton.interactable = (servicesAvailable || launchFirstDelivery) && !_startingPath.IsTutorialPlanetTakeoffLocked;
        if (refuelButton != null) refuelButton.interactable = CanOpenRefuel;
        if (openMarketButton != null) openMarketButton.interactable = CanOpenMarket;
        if (openHangarButton != null) openHangarButton.interactable = CanOpenHangar;
        if (openGovernmentButton != null) openGovernmentButton.interactable = CanOpenMissions;
        if (_researchButton != null) _researchButton.interactable = !TutorialInProgress;
        RefreshSectorMaps();
        RefreshShipRecovery();

        _hangarHint?.SetVisible(openHangarButton.gameObject.activeInHierarchy &&
            (hangarBlock == null || !hangarBlock.activeInHierarchy) && (_startingPath.ShouldHighlightHangar || _startingPath.GuideUpgradeHangar));
        bool returnToTutorialOffer = (_startingPath.IsAwaitingReconAcceptance || _startingPath.IsAwaitingTrainingAcceptance) &&
            _startingPath.CurrentStory.Cue == default && governmentBlock?.activeInHierarchy != true;
        _receptionHint?.SetVisible(openGovernmentButton.gameObject.activeInHierarchy &&
            (_startingPath.ShouldHighlightReception || returnToTutorialOffer));
        _marketHint?.SetVisible(openMarketButton.gameObject.activeInHierarchy &&
            marketBlock?.activeInHierarchy != true && (_startingPath.ShouldHighlightTutorialMarket || _startingPath.ShouldGuideTradeSale || _startingPath.GuideUpgradeMarket));
        _refuelHint?.SetVisible(refuelButton.gameObject.activeInHierarchy &&
            fuelBlock?.activeInHierarchy != true && _startingPath.ShouldHighlightTutorialRefuel);
        bool launchTutorialPlanet = _startingPath.ShouldHighlightTutorialPlanetTakeoff ||
            _startingPath.ShouldHighlightReconTakeoff || _startingPath.ShouldHighlightTrainingTakeoff;
        bool showTakeoffHint = (_startingPath.GuideReturnTakeoff || launchTutorialPlanet || (launchFirstDelivery && _startingPath.CurrentStory.Cue == default)) &&
            openSystemButton != null && openSystemButton.isActiveAndEnabled && openSystemButton.interactable;
        _takeoffHint?.SetVisible(showTakeoffHint,
            _startingPath.GuideReturnTakeoff ? "Взлетайте" : launchTutorialPlanet ? "Взлетайте с планеты" : "Взлетайте со станции");
    }

    private static void ConfigureLockedButtonColor(Button button)
    {
        if (button == null) return;
        var colors = button.colors;
        colors.disabledColor = LockedStationActionColor;
        button.colors = colors;
    }

    private void OnOpenGovernmentClicked()
    {
        if (!CanOpenMissions) return;

        _startingPath.ObserveStartingReceptionOpened();
        PlanetGovernmentEntered();

        if (IsDebug())
            AppLog.Info(DebugLogChannel.PlanetUi,
                typeof(PlanetController),
                "Open Government clicked");
    }

    private void OnRefuelClicked()
    {
        if (!CanOpenRefuel) return;

        HideResearch();
        if (planetRoot != null)
            planetRoot.SetActive(true);
        if (governmentBlock != null)
            governmentBlock.SetActive(false);
        if (marketBlock != null)
            marketBlock.SetActive(false);
        if (hangarBlock != null)
            hangarBlock.SetActive(false);
        if (fuelBlock != null)
            fuelBlock.SetActive(true);

        eventBus.Publish(new RefuelEnteredEvent());

        if (IsDebug())
            AppLog.Info(DebugLogChannel.PlanetUi,
                typeof(PlanetController),
                "Refuel clicked");
    }

    private void OnPlanetEntered(PlanetEnteredEvent evt)
    {
        LogPlanetPanelOpening(evt.PlanetId);
        if (IsDebug())
            AppLog.Info(DebugLogChannel.PlanetUi,
                typeof(PlanetController),
                "planet entered started");

        RefreshBackground();
        RefreshActionAvailability();
        RefreshResearchAvailability();
        PlanetGovernmentEntered();

        if (IsDebug())
            AppLog.Info(DebugLogChannel.PlanetUi,
                typeof(PlanetController),
                "planet entered");
    }

    private void LogPlanetPanelOpening(string planetId)
    {
        if (!Bootstrapper.Instance.IsDebugLogEnabled(DebugLogChannel.PlayerMovement))
            return;

        PlanetConfig planet = _configService.GetPlanetConfigById(planetId);
        bool hasPlanetModel = planet != null && planet.PlanetOrbit != null;
        Vector3 planetModel = hasPlanetModel
            ? _orbitalMotionService.GetPlanetCurrentPosition(planet.PlanetOrbit) : Vector3.zero;
        PlayerSystemMapShipView shipView = FindFirstObjectByType<PlayerSystemMapShipView>(FindObjectsInactive.Include);
        PlanetOrbitMotion2 planetView = null;
        foreach (PlanetOrbitMotion2 candidate in FindObjectsByType<PlanetOrbitMotion2>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (candidate.PlanetId == planetId)
            {
                planetView = candidate;
                break;
            }
        }

        Vector3 shipModel = _systemTravelService.State.GetCurrentPosition();
        Vector3 shipVisual = shipView != null ? shipView.transform.position : Vector3.zero;
        Vector3 planetVisual = planetView != null ? planetView.transform.position : Vector3.zero;
        AppLog.Info(DebugLogChannel.PlayerMovement,
            "[PLANET_ARRIVAL] Phase=PlanetPanel.BeforeOpen | Planet=" + planetId +
            " | Frame=" + Time.frameCount + " | Tick=" + _gameTimeService.CurrentQuantTick +
            " | TravelStatus=" + _systemTravelService.State.Status +
            " | ShipModel=" + shipModel.ToString("F3") +
            " | PlayerSavedPosition=" + gameSessionService.State.Player.SystemMapShipPosition.ToString("F3") +
            " | HasPlanetModel=" + hasPlanetModel + " | PlanetModel=" + planetModel.ToString("F3") +
            " | HasShipVisual=" + (shipView != null) + " | ShipVisual=" + shipVisual.ToString("F3") +
            " | HasPlanetVisual=" + (planetView != null) + " | PlanetVisual=" + planetVisual.ToString("F3") +
            " | ModelDistance=" + (hasPlanetModel ? Vector2.Distance(shipModel, planetModel) : -1f).ToString("0.###") +
            " | VisualDistance=" + (shipView != null && planetView != null
                ? Vector2.Distance(shipVisual, planetVisual) : -1f).ToString("0.###") +
            " | PlanetVisualModelOffset=" + (hasPlanetModel && planetView != null
                ? Vector2.Distance(planetModel, planetVisual) : -1f).ToString("0.###"));
    }

    private void RefreshBackground()
    {
        string currentPlanetId = gameSessionService.State.Player.CurrentPlanetId;
        PlanetConfig planetConfig = configService.GetPlanetConfigById(currentPlanetId);

        if (backgroundImage == null || planetConfig == null)
            return;

        Sprite targetBackground = fallbackBackground;
        switch (planetConfig.PlanetType)
        {
            case PlanetType.Hub:
                targetBackground = hubBackground != null ? hubBackground : fallbackBackground;
                break;

            case PlanetType.Frontier:
                targetBackground = frontierBackground != null ? frontierBackground : fallbackBackground;
                break;

            case PlanetType.Industrial:
                targetBackground = industrialBackground != null ? industrialBackground : fallbackBackground;
                break;

            case PlanetType.Mining:
                targetBackground = miningBackground != null ? miningBackground : fallbackBackground;
                break;

            case PlanetType.Science:
                targetBackground = scienceBackground != null ? scienceBackground : fallbackBackground;
                break;

            default:
                targetBackground = deadBackground;
                break;
        }

        backgroundImage.color = _planetBackgroundColor;
        backgroundImage.sprite = targetBackground;
        backgroundImage.preserveAspect = false;
    }

    public void OpenTutorialReconBoard()
    {
        if (_startingPath?.IsAwaitingReconAcceptance == true || _startingPath?.IsAwaitingTrainingAcceptance == true)
            PlanetGovernmentEntered();
    }

    private void PlanetGovernmentEntered()
    {
        HideResearch();
        if (IsDebug())
            AppLog.Info(DebugLogChannel.PlanetUi,
                typeof(PlanetController),
                "PlanetGovernmentEntered() started");

        if (planetRoot != null)
        {
            if (IsDebug())
                AppLog.Info(DebugLogChannel.PlanetUi,
                    typeof(PlanetController),
                    "planetRoot = " + planetRoot);
            planetRoot.SetActive(true);
        }
        if (governmentBlock != null)
        {
            if (IsDebug())
                AppLog.Info(DebugLogChannel.PlanetUi,
                    typeof(PlanetController),
                    "governmentBlock = " + governmentBlock);
            governmentBlock.SetActive(true);
        }
        if (marketBlock != null)
        {
            if (IsDebug())
                AppLog.Info(DebugLogChannel.PlanetUi,
                    typeof(PlanetController),
                    "marketBlock = " + marketBlock);
            marketBlock.SetActive(false);
        }
        if (hangarBlock != null)
        {
            if (IsDebug())
                AppLog.Info(DebugLogChannel.PlanetUi,
                    typeof(PlanetController),
                    "hangarBlock = " + hangarBlock);
            hangarBlock.SetActive(false);
        }
        if (fuelBlock != null)
        {
            if (IsDebug())
                AppLog.Info(DebugLogChannel.PlanetUi,
                    typeof(PlanetController),
                    "fuelBlock = " + fuelBlock);
            fuelBlock.SetActive(false);
        }

        // eventBus.Publish(new MissionEnteredEvent());
        eventBus.Publish(new GovernmentEnteredEvent());

        if (IsDebug())
            LogCustom("PlanetGovernmentEntered() ended");
    }

    private void OnStationVisitChanged(StationVisitChangedEvent evt)
    {
        if (!evt.Inside)
        {
            if (planetRoot != null && string.IsNullOrEmpty(gameSessionService.State?.Player?.CurrentPlanetId))
                planetRoot.SetActive(false);
            return;
        }
        // Reuse the real planet services/menu in a separate station landing window.
        if (backgroundImage != null)
        {
            backgroundImage.sprite = null;
            backgroundImage.color = new Color(0.025f, 0.045f, 0.09f, 1f);
            backgroundImage.preserveAspect = false;
        }
        SetButtonActiveIfAlive(openMarketButton, true);
        SetButtonActiveIfAlive(openGovernmentButton, true);
        SetButtonActiveIfAlive(openHangarButton, true);
        SetButtonActiveIfAlive(refuelButton, true);
        RefreshStationButtons();
        PlanetGovernmentEntered();
        RefreshResearchAvailability();
        AppLog.Info(DebugLogChannel.StationInterface, typeof(PlanetController),
            "Station interior opened | Station=" + evt.StationId);
    }

    private void OnSystemEntered(StarSystemEnteredEvent evt)
    {
        HideResearch();
        if (planetRoot != null)
            planetRoot.SetActive(false);

        if (IsDebug())
            LogCustom("system entered");
    }

    private void SubscribeToEvents()
    {
        if (eventBus == null)
            return;

        eventBus.Subscribe<StationVisitChangedEvent>(OnStationVisitChanged);
        eventBus.Subscribe<PlanetEnteredEvent>(OnPlanetEntered);
        eventBus.Subscribe<StarSystemEnteredEvent>(OnSystemEntered);
    }

    private void UnsubscribeFromEvents()
    {
        if (eventBus == null)
            return;

        eventBus.Unsubscribe<StationVisitChangedEvent>(OnStationVisitChanged);
        eventBus.Unsubscribe<PlanetEnteredEvent>(OnPlanetEntered);
        eventBus.Unsubscribe<StarSystemEnteredEvent>(OnSystemEntered);
    }

    private void RefreshActionAvailability()
    {
        if (gameSessionService == null || configService == null)
            return;

        string planetId = gameSessionService.State.Player.CurrentPlanetId;

        if (string.IsNullOrWhiteSpace(planetId))
            return;

        PlanetConfig currentPlanet = configService.GetPlanetConfigById(planetId);

        if (currentPlanet == null)
            return;

        bool isInhabited = currentPlanet.IsInhabited;

        SetButtonActiveIfAlive(openMarketButton, isInhabited);
        SetButtonActiveIfAlive(openGovernmentButton, isInhabited);
        SetButtonActiveIfAlive(openHangarButton, isInhabited);
        SetButtonActiveIfAlive(refuelButton, isInhabited);
    }

    private void SetButtonActiveIfAlive(Button button, bool isActive)
    {
        if (button == null)
            return;

        if (!button)
            return;

        GameObject buttonObject = button.gameObject;

        if (buttonObject == null)
            return;

        buttonObject.SetActive(isActive);
    }

}
