using UnityEngine;

//Скрипт управляет:
//    стартом функционала на сцене Meta
public class MetaSceneController : CustomMonoBehaviour
{
    [Header("Screen Controllers")]
    [SerializeField] private MetaHudController metaHudController;
    [SerializeField] private SystemMapController2 systemMapController2;
    [SerializeField] private SystemMapHUDController systemMapHUDController;
    [SerializeField] private PlanetController planetController;
    [SerializeField] private PlanetGovernmentMissionPresenter planetGovernmentMissionPresenter;
    [SerializeField] private MarketScreenController marketScreenController;
    [SerializeField] private RefuelPanelController refuelPanelController;
    [SerializeField] private MissionScreenController missionScreenController;
    [SerializeField] private SystemShipMarkerController2 systemShipMarkerController2;
    [SerializeField] private SystemCameraController2A systemCameraController2A;

    [Header("Screen Roots")]
    [SerializeField] private GameObject galaxyMapScreenRoot2;
    [SerializeField] private GameObject systemMapScreenRoot;
    [SerializeField] private GameObject systemMapScreenRoot2;
    [SerializeField] private GameObject systemMapHUDRoot;
    [SerializeField] private GameObject planetRoot;
    [SerializeField] private GameObject governmentRoot;
    [SerializeField] private GameObject marketRoot;
    [SerializeField] private GameObject refuelRoot;

    private IGameSessionService gameSessionService;
    private SimpleEventBus eventBus;

    private void Start()
    {
        gameSessionService = Bootstrapper.Instance.ServiceRegistry.Get<IGameSessionService>();
        eventBus = Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();

        metaHudController?.Initialize();
        systemMapController2?.Initialize();
        systemMapHUDController?.Initialize();
        planetController?.Initialize();
        planetGovernmentMissionPresenter?.Initialize();
        marketScreenController?.Initialize();
        refuelPanelController?.Initialize();
        missionScreenController?.Initialize();
        systemShipMarkerController2?.Initialize();
        systemCameraController2A?.Initialize();
        var storyAnchor = systemMapHUDRoot != null ? systemMapHUDRoot : planetRoot;
        var services = Bootstrapper.Instance.ServiceRegistry;
        var startingPath = services.Get<StartingPathService>();
        var gameTime = services.Get<IGameTimeService>();
        gameObject.AddComponent<StartingPathLanguageMask2A>().Initialize(startingPath);
        if (DeveloperModeGate.IsEnabled)
            SystemNpcStressSpawnDebugPanel2A.EnsureCreated();

        if (galaxyMapScreenRoot2 != null)
            galaxyMapScreenRoot2.SetActive(false);
        if (systemMapScreenRoot != null)
            systemMapScreenRoot.SetActive(false);
        if (systemMapScreenRoot2 != null)
            systemMapScreenRoot2.SetActive(false);
        if (systemMapHUDRoot != null)
            systemMapHUDRoot.SetActive(false);
        if (planetRoot != null)
            planetRoot.SetActive(false);
        if (governmentRoot != null)
            governmentRoot.SetActive(false);
        if (marketRoot != null)
            marketRoot.SetActive(false);
        if (refuelRoot != null)
            refuelRoot.SetActive(false);

        var player = gameSessionService.State.Player;
        var currentPlanetId = player.CurrentPlanetId;
        var currentSystemId = player.CurrentSystemId;
        bool onPlanet = !string.IsNullOrEmpty(currentPlanetId);
        bool inSystem = !string.IsNullOrEmpty(currentSystemId);

        if (onPlanet)
        {
            eventBus.Publish(new PlanetEnteredEvent(currentPlanetId));
            LogCustom("enter to planet : " + currentPlanetId);
        }
        else if (inSystem)
        {
            eventBus.Publish(new StarSystemEnteredEvent(currentSystemId));
            LogCustom("enter to system : " + currentSystemId);
            if (!string.IsNullOrEmpty(player.CurrentStationId) &&
                services.TryGet<IStationVisitService>(out var visits))
            {
                visits.InitializeSession();
                planetController?.RestoreTutorialHangar();
            }
        }
        // else
        // {
        //     eventBus.Publish(new GalaxyEnteredEvent());
        //     LogCustom("enter to galaxy");
        // }

        // The system-entry event resets the camera before the story frames the station.
        StartingPathStoryView.Create(storyAnchor, startingPath, systemCameraController2A, gameTime,
            systemMapHUDController?.TutorialTopHud);
        var recoveryView = PlayerRecoveryView.Create(storyAnchor);
        planetController?.BindRecoveryView(recoveryView);
        if (onPlanet)
        {
            if (startingPath.ShouldRestoreTutorialMarket || startingPath.ShouldRestoreTradeMarket)
                planetController?.OpenMarket();
            else
                planetController?.RestoreTutorialRefuel();
        }
        if (inSystem && !onPlanet && string.IsNullOrEmpty(player.CurrentStationId) &&
            (startingPath.ShouldResumeTrainingOnSceneLoad ||
             startingPath.IsReturnFlight ||
             startingPath.ShouldResumeTradeJumpFlight ||
             startingPath.ShouldResumeTradePlanetFlight))
            gameTime.SetPaused(false);

        if (IsDebug())
            LogCustom("all meta systems initialized.");
    }
}
