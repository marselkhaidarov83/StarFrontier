using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Serialization;
using Unity.Profiling;

public class Bootstrapper : CustomMonoBehaviour
{
    [Header("Game")]
    [Range(30, 120)]
    [SerializeField] private int targetFrameRate = 60;
    [SerializeField] private MissionGameplayConfig missionGameplay;
    [SerializeField] private GameTimeConfig gameTimeConfig;
    [SerializeField] private SaveConfig saveConfig;
    [SerializeField] private NewGameConfig newGameConfig;
    [SerializeField] private InvasionScheduleConfig invasionScheduleConfig;
    [SerializeField] private DebugLogConfig debugLogConfig;
    [SerializeField] private PlayerAnalyticsConfig playerAnalyticsConfig;
    private IPlayerAnalytics _playerAnalytics;
    private PlayerAnalyticsEventBridge _playerAnalyticsBridge;
    [SerializeField] private DebugSettings debugSettings;

    [Header("System Gameplay")]
    [SerializeField] private PlayerControlConfig playerControlConfig;
    [SerializeField] private ShipMovementConfig shipMovementConfig;
    [SerializeField] private SystemCameraConfig systemCameraConfig;
    [SerializeField] private TargetingConfig targetingConfig;
    [SerializeField] private InteractionConfig interactionConfig;
    [SerializeField] private SystemHudConfig systemHudConfig;
    [FormerlySerializedAs("systemVisualConfig")]
    [SerializeField] private GameVisualConfig gameVisualConfig;
    [SerializeField] private CombatFxVisualConfig combatFxVisualConfig;
    [SerializeField] private CombatDamagePopupVisualConfig2A combatDamagePopupVisualConfig;
    [SerializeField] private NpcBehaviourTransitionMatrixConfig npcBehaviourTransitionMatrixConfig;
    [SerializeField] private OffscreenNpcSimulationScheduleConfig offscreenNpcSimulationScheduleConfig;
    [SerializeField] private CurrentSystemNpcSimulationConfig currentSystemNpcSimulationConfig;
    [SerializeField, Min(0f)] private float spaceLootPlayerSafeRadius = 300f;
    [SerializeField, Min(0f)] private float spaceLootEjectionDistance = 100f;

    [Header("Research")]
    [SerializeField] private ResearchTreeConfig researchTree;

    [Header("Data")]
    [SerializeField] private GalaxyConfig galaxyConfig;
    [SerializeField] private List<EnemyConfig> enemies;
    [SerializeField] private List<AllyConfig> allies;
    [SerializeField] private List<AllySpawnRuleConfig> allySpawnRuleConfigs;
    [SerializeField] private List<EnemyInvasionGroupSpawnRuleConfig> enemyGroupSpawnRules;
    [SerializeField] private List<PopulationConfig> systemPopulationRules;
    [SerializeField] private List<PirateConfig> pirates;
    [SerializeField] private List<PirateGroupSpawnRuleConfig> pirateGroupSpawnRules;
    [SerializeField] private List<ModuleConfig> modules;
    [SerializeField] private List<WeaponConfig> weapons;
    [SerializeField] private List<MarketEquipmentCatalogEntry> equipmentCatalog = new();
    [SerializeField] private List<MarketHullCatalogEntry> hullCatalog = new();
    public IReadOnlyList<MarketEquipmentCatalogEntry> EquipmentCatalog => equipmentCatalog;
    public IReadOnlyList<MarketHullCatalogEntry> HullCatalog => hullCatalog;
    [SerializeField] private List<ItemConfig> items;

    [SerializeField] public int MaxAcceptedMissionCount = 3;



    public static Bootstrapper Instance;
    public IServiceRegistry ServiceRegistry;
    private bool _debugLogRuntimeSettingsApplied;

    private IGameStateMachine _gameStateMachine;
    private ISaveService _saveService;
    private IGameTimeService _gameTimeService;
    private SystemSpaceLootService _spaceLootService;
    private IPlayerControlService _playerControlService;
    private IShipMovementService _shipMovementService;
    private IInteractionService2A _interactionService;
    private ITickService _tickService;

    private ProfilerRecorder _mainThreadTimeRecorder;
    private ProfilerRecorder _renderThreadTimeRecorder;
    private ProfilerRecorder _gcAllocatedInFrameRecorder;
    private ProfilerRecorder _gcUsedMemoryRecorder;
    private ProfilerRecorder _totalUsedMemoryRecorder;
    private ProfilerRecorder _systemUsedMemoryRecorder;
    private ProfilerRecorder _playerLoopRecorder;
    private ProfilerRecorder _behaviourUpdateRecorder;
    private ProfilerRecorder _scriptRunBehaviourUpdateRecorder;
    private ProfilerRecorder _lateBehaviourUpdateRecorder;
    private ProfilerRecorder _scriptRunBehaviourLateUpdateRecorder;
    private ProfilerRecorder _cameraRenderRecorder;
    private ProfilerRecorder _canvasBuildBatchRecorder;
    private ProfilerRecorder _canvasSendWillRenderCanvasesRecorder;
    private ProfilerRecorder _gcCollectRecorder;

    private ProfilerRecorder _fixedBehaviourUpdateRecorder;
    private ProfilerRecorder _scriptRunDelayedStartupFrameRecorder;
    private ProfilerRecorder _scriptRunDelayedDynamicFrameRateRecorder;
    private ProfilerRecorder _scriptRunDelayedTasksRecorder;
    private ProfilerRecorder _unitySynchronizationContextExecuteTasksRecorder;
    private ProfilerRecorder _updateRectTransformRecorder;
    private ProfilerRecorder _updateCanvasRectTransformRecorder;
    private ProfilerRecorder _updateAllRenderersRecorder;
    private ProfilerRecorder _updateAllSkinnedMeshesRecorder;
    private ProfilerRecorder _finishFrameRenderingRecorder;
    private ProfilerRecorder _presentAfterDrawRecorder;

    private bool _externalFrameProfilersStarted;
    private double _lastBootstrapperUpdateMs;

    public OffscreenNpcSimulationScheduleConfig OffscreenNpcSimulationScheduleConfig =>
    offscreenNpcSimulationScheduleConfig;
    public CurrentSystemNpcSimulationConfig CurrentSystemNpcSimulationConfig =>
    currentSystemNpcSimulationConfig;
    public float SpaceLootPlayerSafeRadius => Mathf.Max(0f, spaceLootPlayerSafeRadius);
    public float SpaceLootEjectionDistance => Mathf.Max(0f, spaceLootEjectionDistance);

    public bool StopAutomaticAllySpawns =>
      NpcPopulationDebugSettings != null &&
      NpcPopulationDebugSettings.StopAutomaticAllySpawns;

    public bool StopAutomaticEnemySpawns =>
        NpcPopulationDebugSettings != null &&
        NpcPopulationDebugSettings.StopAutomaticEnemySpawns;

    public bool StopAutomaticInvasions =>
        NpcPopulationDebugSettings != null &&
        NpcPopulationDebugSettings.StopAutomaticInvasions;

    public bool OverrideAutomaticInvasionSchedule =>
        NpcPopulationDebugSettings != null &&
        NpcPopulationDebugSettings.OverrideAutomaticInvasionSchedule;

    public float DebugAutomaticInvasionPeriodSeconds =>
        NpcPopulationDebugSettings != null
            ? NpcPopulationDebugSettings.DebugAutomaticInvasionPeriodSeconds
            : 30f;

    public int DebugMaxActiveInvasions =>
        NpcPopulationDebugSettings != null
            ? NpcPopulationDebugSettings.DebugMaxActiveInvasions
            : 1;

    public bool DebugSpawnOnlyInCurrentSystem =>
        NpcPopulationDebugSettings != null &&
        NpcPopulationDebugSettings.DebugSpawnOnlyInCurrentSystem;

    public bool OverrideAutomaticSpawnInterval =>
        NpcPopulationDebugSettings != null &&
        NpcPopulationDebugSettings.OverrideAutomaticSpawnInterval;

    public float DebugAutomaticSpawnIntervalSeconds =>
        NpcPopulationDebugSettings != null
            ? NpcPopulationDebugSettings.DebugAutomaticSpawnIntervalSeconds
            : 5f;

    public bool OverrideAutomaticAllySpawnInterval => OverrideAutomaticSpawnInterval;

    public float DebugAutomaticAllySpawnIntervalSeconds =>
        DebugAutomaticSpawnIntervalSeconds;

    public bool OverrideNpcGalaxyLevel =>
        NpcPopulationDebugSettings != null &&
        NpcPopulationDebugSettings.OverrideNpcGalaxyLevel;

    public int DebugNpcGalaxyLevel =>
        NpcPopulationDebugSettings != null
            ? NpcPopulationDebugSettings.DebugNpcGalaxyLevel
            : 1;

    public bool OverrideEnemyGalaxyLevel =>
        NpcPopulationDebugSettings != null &&
        NpcPopulationDebugSettings.OverrideEnemyGalaxyLevel;

    public int DebugEnemyGalaxyLevel =>
        NpcPopulationDebugSettings != null
            ? NpcPopulationDebugSettings.DebugEnemyGalaxyLevel
            : 1;

    private DebugSettings NpcPopulationDebugSettings
    {
        get
        {
            if (debugSettings != null)
                return debugSettings;

            return GetComponent<DebugSettings>();
        }
    }

    public DebugLogConfig DebugLogConfig => debugLogConfig;

    public bool IsDebugLogEnabled(DebugLogChannel channel)
    {
        EnsureDebugLogRuntimeSettingsApplied();

        return debugLogConfig != null &&
               debugLogConfig.IsEnabled(channel);
    }

    public void LogDebug(DebugLogChannel channel, string message)
    {
        AppLog.Info(channel, message);
    }

    public void LogDebugWarning(DebugLogChannel channel, string message)
    {
        AppLog.Warning(channel, message);
    }

    public void LogDebugError(DebugLogChannel channel, string message)
    {
        AppLog.Error(channel, message);
    }

    public void LogDebugException(DebugLogChannel channel, Exception exception)
    {
        AppLog.Exception(channel, exception);
    }

    public Action<string> CreateDebugLogAction(DebugLogChannel channel)
    {
        if (!IsDebugLogEnabled(channel))
            return null;

        return message => LogDebug(channel, message);
    }

    private void Awake()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = targetFrameRate;

        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        AppLog.Configure(new UnityLogService());

        LogDebug(
            DebugLogChannel.Bootstrap,
            "Bootstrapper awaked");

        InitializeServiceRegistry();
        InitializeStateMachine();
        InitializeServices();
        InitializePlayerAnalytics();
        StartGameFlow();
    }

    private void InitializePlayerAnalytics()
    {
        if (playerAnalyticsConfig == null) return;
        try
        {
            _playerAnalytics = PlayerAnalyticsUnityFactory.Create(playerAnalyticsConfig, debugLogConfig,
                NpcPopulationDebugSettings, ServiceRegistry.Get<IGameSessionService>());
            ServiceRegistry.Register<IPlayerAnalytics>(_playerAnalytics);
            _playerAnalyticsBridge = new PlayerAnalyticsEventBridge(ServiceRegistry.Get<SimpleEventBus>(), _playerAnalytics);
        }
        catch (Exception)
        {
            // Analytics is optional; never expose an SDK key or stop game startup.
            AppLog.Warning(DebugLogChannel.Bootstrap, "Player analytics unavailable; gameplay continues.");
        }
    }

    private void InitializeServiceRegistry()
    {
        ServiceRegistry = new ServiceRegistry();

        LogDebug(
            DebugLogChannel.Bootstrap,
            "ServiceRegistry created");
    }

    private void InitializeStateMachine()
    {
        _gameStateMachine =
            RegisterService<IGameStateMachine, GameStateMachine>();
    }

    private void InitializeServices()
    {
        RegisterService<SimpleEventBus, SimpleEventBus>();
        RegisterService<IGameSessionService, GameSessionService>();

        RegisterService<IConfigService>(
            new ConfigService(
                missionGameplay,
                NpcPopulationDebugSettings,
                saveConfig,
                galaxyConfig,
                newGameConfig,
                invasionScheduleConfig,
                playerControlConfig,
                shipMovementConfig,
                systemCameraConfig,
                targetingConfig,
                interactionConfig,
                systemHudConfig,
                gameVisualConfig,
                items,
                enemies,
                allies,
                allySpawnRuleConfigs,
                pirates,
                pirateGroupSpawnRules,
                modules,
                weapons,
                combatFxVisualConfig,
                combatDamagePopupVisualConfig,
                npcBehaviourTransitionMatrixConfig,
                gameTimeConfig,
                equipmentCatalog,
                hullCatalog));

        RegisterService<IStationPaymentGateway>(new StationResourcePaymentGateway(ServiceRegistry.Get<IGameSessionService>()));
        RegisterService<IStationService, StationService>();
        RegisterService<IShipStatsService, ShipStatsService>();
        RegisterService<ISystemGameplayStateService, SystemGameplayStateService>();
        RegisterService<ITargetService2A, TargetService2A>();
        RegisterService<ISystemBoundsService, SystemBoundsService2A>();

        _playerControlService =
            RegisterService<IPlayerControlService, PlayerControlService2A>();

        _shipMovementService =
            RegisterService<IShipMovementService, ShipMovementService2A>();

        RegisterService<IPlayerShipSaveSyncService, PlayerShipSaveSyncService2A>();
        RegisterService<ISystemContextService, SystemContextService>();
        RegisterService<ISceneService, SceneService>();
        RegisterService<IInventoryService, InventoryService>();
        RegisterService<ISystemEncounterService, SystemEncounterService>();
        RegisterService<ISystemEnemyService, SystemEnemyService>();
        RegisterService<ISystemAllyService, SystemAllyService>();
        RegisterService<ISystemEncounterSaveService, SystemEncounterSaveService>();
        RegisterService<IPlanetMarketService>(new PlanetMarketService(
            ServiceRegistry.Get<IGameSessionService>(), ServiceRegistry.Get<IConfigService>(),
            ServiceRegistry.Get<IInventoryService>(), ServiceRegistry.Get<SimpleEventBus>()));
        RegisterService<IEconomyService, EconomyService>();
        RegisterService<IMarketTransactionService, MarketTransactionService>();
        RegisterService<IRefuelService, RefuelService>();
        RegisterService<IGalaxyDiscoveryService, GalaxyDiscoveryService>();
        RegisterService<IRouteService, RouteService>();
        RegisterService<IOrbitalMotionService, OrbitalMotionService>();
        RegisterService<ISystemShipRouteService2A, SystemShipRouteService2A>();
        RegisterService<IHangarService, HangarService>();
        RegisterService<ISystemTravelService, SystemTravelService>();
        RegisterService<ITravelService, TravelService2A>();

        _interactionService =
            RegisterService<IInteractionService2A, InteractionService2A>();

        RegisterService<IRepairService, RepairService>();
        RegisterService<IRewardService, RewardService>();
        RegisterService<IPlanetMissionOfferStateService, PlanetMissionOfferStateService>();
        RegisterService<IPlanetMissionOfferGenerator, PlanetMissionOfferGenerator>();
        RegisterService<IGovernmentRewardPayoutService, DebugGovernmentRewardPayoutService>();
        RegisterService<IGovernmentRewardService, GovernmentRewardService>();
        RegisterService<IDamageService2A, DamageService2A>();
        RegisterService<ISystemNpcRuntimeService, SystemNpcRuntimeService>();
        RegisterService<SystemSpaceLootService, SystemSpaceLootService>();
        _spaceLootService = ServiceRegistry.Get<SystemSpaceLootService>();
        RegisterService<ISystemSecurityService, SystemSecurityService>();
        RegisterService<IEnemyFactionService, EnemyFactionService>();
        RegisterService<IEnemySpawnService, EnemySpawnService>();
        RegisterService<IInvasionService, InvasionService>();
        RegisterService<IInvasionSchedulerService, InvasionSchedulerService>();
        RegisterService<ISystemNpcPopulationService, SystemNpcPopulationService>();
        RegisterService<IStationCombatService2A, StationCombatService2A>();
        RegisterService<IStationInfrastructureService, StationInfrastructureService>();
        RegisterService<IResearchService>(new ResearchService(researchTree,
            ServiceRegistry.Get<IGameSessionService>(), ServiceRegistry.Get<IConfigService>(),
            ServiceRegistry.Get<IStationInfrastructureService>(), ServiceRegistry.Get<IStationPaymentGateway>(),
            ServiceRegistry.Get<SimpleEventBus>()));
        RegisterService<IStationCardService, StationCardService>();
        RegisterService<IStationVisitService, StationVisitService>();
        RegisterService<IStationFacilityService, StationFacilityService>();
        RegisterService<IGalaxyPopulationService, GalaxyPopulationService>();
        RegisterService<IGalaxyNpcSimulationScheduleService, GalaxyNpcSimulationScheduleService>();
        RegisterService<ISystemNpcBehaviorService, SystemNpcBehaviorService>();
        RegisterService<IGalaxyNpcBehaviorService, GalaxyNpcBehaviorService>();
        RegisterService<ISystemNpcSimulationSaveService, SystemNpcSimulationSaveService>();
        RegisterService<ISystemNpcOfflineRelocationService, SystemNpcOfflineRelocationService>();

        _saveService =
            RegisterService<ISaveService, SaveService2A>();

        RegisterService<IPlayerCombatTargetService, PlayerCombatTargetService>();
        RegisterService<ISystemEnemyMovementService, SystemEnemyMovementService>();
        RegisterService<ISystemNpcMovementRouteService, SystemNpcMovementRouteService>();
        RegisterService<ISystemShipRoutePlanner2A, SystemShipRoutePlanner2A>();
        RegisterService<ISystemNpcOffscreenSimulationService, SystemNpcOffscreenSimulationService>();
        RegisterService<ISystemNpcMovementService, SystemNpcMovementService>();
        RegisterService<IGalaxyNpcMovementService, GalaxyNpcMovementService>();
        RegisterService<IGalaxyNpcWarmupService, GalaxyNpcWarmupService>();
        RegisterService<ISystemNpcCombatService, SystemNpcCombatService>();
        RegisterService<IGalaxyNpcCombatService, GalaxyNpcCombatService>();
        RegisterService<IPlayerAttackService, PlayerAttackService>();
        RegisterService<IContinueGameService, ContinueGameService>();
        RegisterService<INewGameService, NewGameService>();
        RegisterService<IMissionService, MissionService>();
        var startingPath = RegisterService<StartingPathService, StartingPathService>();
        RegisterService<PlayerRecoveryService, PlayerRecoveryService>();
        var missionTracker = RegisterService<IMissionTracker, MissionTracker>();
        RegisterService<IPlanetGovernmentMissionService, PlanetGovernmentMissionService>();

        _tickService =
            RegisterService<ITickService, TickService>();

        _gameTimeService =
            RegisterService<IGameTimeService, GameTimeService>();

        _tickService.Register(_gameTimeService, TickOrder.GameTime);
        _tickService.Register(_playerControlService, TickOrder.PlayerControl);
        _tickService.Register(_shipMovementService, TickOrder.ShipMovement);
        _tickService.Register((ITickable)missionTracker, TickOrder.Targeting);
        _tickService.Register(startingPath, TickOrder.Targeting);
        _tickService.Register(_interactionService, TickOrder.Interaction);

        RegisterService<IGameTimePauseScopeService, GameTimePauseScopeService>();
    }

    private TInterface RegisterService<TInterface, TImplementation>()
        where TImplementation : TInterface, new()
    {
        TImplementation service =
            new TImplementation();

        return RegisterService<TInterface>(service);
    }

    private TInterface RegisterService<TInterface>(
        TInterface service)
    {
        ServiceRegistry.Register<TInterface>(service);

        LogDebug(
            DebugLogChannel.Bootstrap,
            $"{service.GetType().Name} registered as {typeof(TInterface).Name}");

        return service;
    }

    private void StartGameFlow()
    {
        _gameStateMachine.Enter(new BootstrapState());
    }

    private void Update()
    {
        double startedAt =
            Time.realtimeSinceStartupAsDouble;

        double profilerStartMs = 0.0;
        double tickMs = 0.0;

        bool hasTickService = false;

        try
        {
            double phaseStartedAt =
                Time.realtimeSinceStartupAsDouble;

            EnsureExternalFrameProfilersStarted();

            profilerStartMs =
                (Time.realtimeSinceStartupAsDouble - phaseStartedAt) * 1000.0;

            hasTickService =
                _tickService != null;

            phaseStartedAt =
                Time.realtimeSinceStartupAsDouble;

            _tickService?.Tick(Time.deltaTime);
            // Ejection is a short visual flight and continues while game time is paused.
            _spaceLootService?.TickEjection(Time.unscaledDeltaTime);

            tickMs =
                (Time.realtimeSinceStartupAsDouble - phaseStartedAt) * 1000.0;
        }
        finally
        {
            _lastBootstrapperUpdateMs =
                (Time.realtimeSinceStartupAsDouble - startedAt) * 1000.0;

            if (_lastBootstrapperUpdateMs >= 1.0 &&
                IsPerformanceLogEnabled(DebugLogPerformanceArea.GameTimeLoadAnalytics))
            {
                LogPerformance(
                    DebugLogPerformanceArea.GameTimeLoadAnalytics,
                    "[VISUAL_UPDATE_SPIKE]" +
                    " Marker=Bootstrapper.Update" +
                    " | UnityFrame=" + Time.frameCount +
                    " | Ms=" + _lastBootstrapperUpdateMs.ToString("F2") +
                    " | ThresholdMs=1.00" +
                    " | HasTickService=" + hasTickService +
                    " | ProfilerStartMs=" + profilerStartMs.ToString("F3") +
                    " | TickMs=" + tickMs.ToString("F3"));
            }
        }
    }

    private void LateUpdate()
    {
        LogExternalFrameDiagnosticsIfNeeded();
    }

    private void OnDestroy()
    {
        _playerAnalyticsBridge?.Dispose();
        _playerAnalytics?.FinishSession();
        _playerAnalytics?.Flush();
        StopExternalFrameProfilers();
    }

    private void EnsureExternalFrameProfilersStarted()
    {
        if (_externalFrameProfilersStarted)
            return;

        _externalFrameProfilersStarted = true;

        _mainThreadTimeRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Internal,
                "Main Thread");

        _renderThreadTimeRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Internal,
                "Render Thread");

        _playerLoopRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Internal,
                "PlayerLoop");

        _behaviourUpdateRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Scripts,
                "BehaviourUpdate");

        _scriptRunBehaviourUpdateRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Scripts,
                "Update.ScriptRunBehaviourUpdate");

        _lateBehaviourUpdateRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Scripts,
                "LateBehaviourUpdate");

        _scriptRunBehaviourLateUpdateRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Scripts,
                "PreLateUpdate.ScriptRunBehaviourLateUpdate");

        _fixedBehaviourUpdateRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Scripts,
                "FixedUpdate.ScriptRunBehaviourFixedUpdate");

        _scriptRunDelayedStartupFrameRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Scripts,
                "EarlyUpdate.ScriptRunDelayedStartupFrame");

        _scriptRunDelayedDynamicFrameRateRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Scripts,
                "Update.ScriptRunDelayedDynamicFrameRate");

        _scriptRunDelayedTasksRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Scripts,
                "Update.ScriptRunDelayedTasks");

        _unitySynchronizationContextExecuteTasksRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Scripts,
                "UnitySynchronizationContext.ExecuteTasks");

        _updateRectTransformRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Render,
                "UpdateRectTransform");

        _updateCanvasRectTransformRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Render,
                "UpdateCanvasRectTransform");

        _cameraRenderRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Render,
                "Camera.Render");

        _canvasBuildBatchRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Render,
                "Canvas.BuildBatch");

        _canvasSendWillRenderCanvasesRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Render,
                "Canvas.SendWillRenderCanvases");

        _updateAllRenderersRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Render,
                "UpdateAllRenderers");

        _updateAllSkinnedMeshesRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Render,
                "UpdateAllSkinnedMeshes");

        _finishFrameRenderingRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Render,
                "FinishFrameRendering");

        _presentAfterDrawRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Render,
                "PresentAfterDraw");

        _gcCollectRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Memory,
                "GC.Collect");

        _gcAllocatedInFrameRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Memory,
                "GC Allocated In Frame");

        _gcUsedMemoryRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Memory,
                "GC Used Memory");

        _totalUsedMemoryRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Memory,
                "Total Used Memory");

        _systemUsedMemoryRecorder =
            StartProfilerRecorder(
                ProfilerCategory.Memory,
                "System Used Memory");
    }

    private ProfilerRecorder StartProfilerRecorder(
        ProfilerCategory category,
        string markerName)
    {
        try
        {
            return ProfilerRecorder.StartNew(
                category,
                markerName,
                1);
        }
        catch (Exception e)
        {
            LogPerformance(
                DebugLogPerformanceArea.GameTimeLoadAnalytics,
                "[FRAME_EXTERNAL_RECORDER_FAILED]" +
                " Marker=" + markerName +
                " | Error=" + e.Message);

            return default;
        }
    }

    private void StopExternalFrameProfilers()
    {
        StopProfilerRecorder(ref _mainThreadTimeRecorder);
        StopProfilerRecorder(ref _renderThreadTimeRecorder);
        StopProfilerRecorder(ref _playerLoopRecorder);
        StopProfilerRecorder(ref _behaviourUpdateRecorder);
        StopProfilerRecorder(ref _scriptRunBehaviourUpdateRecorder);
        StopProfilerRecorder(ref _lateBehaviourUpdateRecorder);
        StopProfilerRecorder(ref _scriptRunBehaviourLateUpdateRecorder);
        StopProfilerRecorder(ref _fixedBehaviourUpdateRecorder);
        StopProfilerRecorder(ref _scriptRunDelayedStartupFrameRecorder);
        StopProfilerRecorder(ref _scriptRunDelayedDynamicFrameRateRecorder);
        StopProfilerRecorder(ref _scriptRunDelayedTasksRecorder);
        StopProfilerRecorder(ref _unitySynchronizationContextExecuteTasksRecorder);
        StopProfilerRecorder(ref _updateRectTransformRecorder);
        StopProfilerRecorder(ref _updateCanvasRectTransformRecorder);
        StopProfilerRecorder(ref _cameraRenderRecorder);
        StopProfilerRecorder(ref _canvasBuildBatchRecorder);
        StopProfilerRecorder(ref _canvasSendWillRenderCanvasesRecorder);
        StopProfilerRecorder(ref _updateAllRenderersRecorder);
        StopProfilerRecorder(ref _updateAllSkinnedMeshesRecorder);
        StopProfilerRecorder(ref _finishFrameRenderingRecorder);
        StopProfilerRecorder(ref _presentAfterDrawRecorder);
        StopProfilerRecorder(ref _gcCollectRecorder);
        StopProfilerRecorder(ref _gcAllocatedInFrameRecorder);
        StopProfilerRecorder(ref _gcUsedMemoryRecorder);
        StopProfilerRecorder(ref _totalUsedMemoryRecorder);
        StopProfilerRecorder(ref _systemUsedMemoryRecorder);

        _externalFrameProfilersStarted = false;
    }

    private void StopProfilerRecorder(
        ref ProfilerRecorder recorder)
    {
        if (!recorder.Valid)
            return;

        recorder.Dispose();
        recorder = default;
    }

    private void LogExternalFrameDiagnosticsIfNeeded()
    {
        if (!IsPerformanceLogEnabled(DebugLogPerformanceArea.GameTimeLoadAnalytics))
            return;

        if (debugLogConfig == null)
            return;

        double frameMs =
            Time.unscaledDeltaTime > 0f
                ? Time.unscaledDeltaTime * 1000.0
                : 0.0;

        if (frameMs < debugLogConfig.GameTimeFrameSpikeWarningMs)
            return;

        int currentTick =
            _gameTimeService != null
                ? _gameTimeService.CurrentQuantTick
                : -1;

        int gc0 =
            GC.CollectionCount(0);

        int gc1 =
            GC.CollectionCount(1);

        int gc2 =
            GC.CollectionCount(2);

        long managedMemory =
            GC.GetTotalMemory(false);

        double mainThreadMs =
            ProfilerRecorderNanosecondsToMs(_mainThreadTimeRecorder);

        double playerLoopMs =
            ProfilerRecorderNanosecondsToMs(_playerLoopRecorder);

        double behaviourUpdateMs =
            ProfilerRecorderNanosecondsToMs(_behaviourUpdateRecorder);

        double scriptRunBehaviourUpdateMs =
            ProfilerRecorderNanosecondsToMs(_scriptRunBehaviourUpdateRecorder);

        double lateBehaviourUpdateMs =
            ProfilerRecorderNanosecondsToMs(_lateBehaviourUpdateRecorder);

        double scriptRunBehaviourLateUpdateMs =
            ProfilerRecorderNanosecondsToMs(_scriptRunBehaviourLateUpdateRecorder);

        double gcCollectMs =
            ProfilerRecorderNanosecondsToMs(_gcCollectRecorder);

        double cameraRenderMs =
            ProfilerRecorderNanosecondsToMs(_cameraRenderRecorder);

        double canvasBuildBatchMs =
            ProfilerRecorderNanosecondsToMs(_canvasBuildBatchRecorder);

        double canvasSendWillRenderCanvasesMs =
            ProfilerRecorderNanosecondsToMs(_canvasSendWillRenderCanvasesRecorder);

        double knownPlayerLoopMs =
            behaviourUpdateMs +
            lateBehaviourUpdateMs +
            cameraRenderMs +
            canvasBuildBatchMs +
            canvasSendWillRenderCanvasesMs +
            gcCollectMs;

        double mainThreadOutsidePlayerLoopMs =
            Mathf.Max(
                0f,
                (float)(mainThreadMs - playerLoopMs));

        double playerLoopOutsideKnownMs =
            Mathf.Max(
                0f,
                (float)(playerLoopMs - knownPlayerLoopMs));

        LogPerformance(
            DebugLogPerformanceArea.GameTimeLoadAnalytics,
            "[FRAME_EXTERNAL]" +
            " UnityFrame=" + Time.frameCount +
            " | Tick=" + currentTick +
            " | IsPaused=" + (_gameTimeService != null && _gameTimeService.IsPaused) +
            " | FrameMs=" + frameMs.ToString("F2") +
            " | BootstrapperUpdateMs=" + _lastBootstrapperUpdateMs.ToString("F2") +
            " | MainThreadMs=" + mainThreadMs.ToString("F2") +
            " | RenderThreadMs=" + ProfilerRecorderNanosecondsToMs(_renderThreadTimeRecorder).ToString("F2") +
            " | PlayerLoopMs=" + playerLoopMs.ToString("F2") +
            " | MainThreadOutsidePlayerLoopMs=" + mainThreadOutsidePlayerLoopMs.ToString("F2") +
            " | PlayerLoopOutsideKnownMs=" + playerLoopOutsideKnownMs.ToString("F2") +
            " | BehaviourUpdateMs=" + behaviourUpdateMs.ToString("F2") +
            " | ScriptRunBehaviourUpdateMs=" + scriptRunBehaviourUpdateMs.ToString("F2") +
            " | LateBehaviourUpdateMs=" + lateBehaviourUpdateMs.ToString("F2") +
            " | ScriptRunBehaviourLateUpdateMs=" + scriptRunBehaviourLateUpdateMs.ToString("F2") +
            " | FixedBehaviourUpdateMs=" + ProfilerRecorderNanosecondsToMs(_fixedBehaviourUpdateRecorder).ToString("F2") +
            " | ScriptRunDelayedStartupFrameMs=" + ProfilerRecorderNanosecondsToMs(_scriptRunDelayedStartupFrameRecorder).ToString("F2") +
            " | ScriptRunDelayedDynamicFrameRateMs=" + ProfilerRecorderNanosecondsToMs(_scriptRunDelayedDynamicFrameRateRecorder).ToString("F2") +
            " | ScriptRunDelayedTasksMs=" + ProfilerRecorderNanosecondsToMs(_scriptRunDelayedTasksRecorder).ToString("F2") +
            " | UnitySynchronizationContextExecuteTasksMs=" + ProfilerRecorderNanosecondsToMs(_unitySynchronizationContextExecuteTasksRecorder).ToString("F2") +
            " | UpdateRectTransformMs=" + ProfilerRecorderNanosecondsToMs(_updateRectTransformRecorder).ToString("F2") +
            " | UpdateCanvasRectTransformMs=" + ProfilerRecorderNanosecondsToMs(_updateCanvasRectTransformRecorder).ToString("F2") +
            " | CameraRenderMs=" + cameraRenderMs.ToString("F2") +
            " | CanvasBuildBatchMs=" + canvasBuildBatchMs.ToString("F2") +
            " | CanvasSendWillRenderCanvasesMs=" + canvasSendWillRenderCanvasesMs.ToString("F2") +
            " | UpdateAllRenderersMs=" + ProfilerRecorderNanosecondsToMs(_updateAllRenderersRecorder).ToString("F2") +
            " | UpdateAllSkinnedMeshesMs=" + ProfilerRecorderNanosecondsToMs(_updateAllSkinnedMeshesRecorder).ToString("F2") +
            " | FinishFrameRenderingMs=" + ProfilerRecorderNanosecondsToMs(_finishFrameRenderingRecorder).ToString("F2") +
            " | PresentAfterDrawMs=" + ProfilerRecorderNanosecondsToMs(_presentAfterDrawRecorder).ToString("F2") +
            " | GcCollectMs=" + gcCollectMs.ToString("F2") +
            " | GcAllocatedInFrameMb=" + ProfilerRecorderBytesToMb(_gcAllocatedInFrameRecorder).ToString("F2") +
            " | GcUsedMemoryMb=" + ProfilerRecorderBytesToMb(_gcUsedMemoryRecorder).ToString("F2") +
            " | TotalUsedMemoryMb=" + ProfilerRecorderBytesToMb(_totalUsedMemoryRecorder).ToString("F2") +
            " | SystemUsedMemoryMb=" + ProfilerRecorderBytesToMb(_systemUsedMemoryRecorder).ToString("F2") +
            " | ManagedMemoryMb=" + BytesToMegabytes(managedMemory).ToString("F2") +
            " | Gc0=" + gc0 +
            " | Gc1=" + gc1 +
            " | Gc2=" + gc2);
    }

    private static double ProfilerRecorderNanosecondsToMs(
        ProfilerRecorder recorder)
    {
        if (!recorder.Valid)
            return 0.0;

        return recorder.LastValue / 1000000.0;
    }

    private static double ProfilerRecorderBytesToMb(
        ProfilerRecorder recorder)
    {
        if (!recorder.Valid)
            return 0.0;

        return BytesToMegabytes(recorder.LastValue);
    }

    private static double BytesToMegabytes(long bytes)
    {
        return bytes / (1024.0 * 1024.0);
    }

    private void OnApplicationPause(
    bool pause)
    {
        _playerAnalytics?.OnApplicationPause(pause);
        if (!pause)
            return;

        if (saveConfig != null && saveConfig.AutoSaveOnPause)
            SaveCurrentGame("app_pause");
    }

    private void OnApplicationQuit()
    {
        _playerAnalytics?.FinishSession();
        _playerAnalytics?.Flush();
        if (saveConfig != null && saveConfig.AutoSaveOnQuit)
            SaveCurrentGame("app_quit");
    }

    public void SaveCurrentGame(
        string reason = "manual")
    {
        string normalizedReason =
            string.IsNullOrWhiteSpace(reason)
                ? "manual"
                : reason;

        int unityFrame =
            Time.frameCount;

        int tick =
            _gameTimeService != null
                ? _gameTimeService.CurrentQuantTick
                : -1;

        LogSaveLifecycle(
            "[Bootstrapper] SAVE_CURRENT_GAME_START" +
            " | Reason=" + normalizedReason +
            " | UnityFrame=" + unityFrame +
            " | Tick=" + tick);

        if (_saveService == null)
        {
            AppLog.Warning(DebugLogChannel.Save,
                typeof(Bootstrapper),
                "SaveCurrentGame skipped: ISaveService is missing.");

            LogSaveLifecycle(
                "[Bootstrapper] SAVE_CURRENT_GAME_SKIPPED" +
                " | Reason=" + normalizedReason +
                " | UnityFrame=" + unityFrame +
                " | Tick=" + tick +
                " | Cause=SaveServiceMissing");

            return;
        }

        _saveService.Save(normalizedReason);
    }

    private void LogSaveLifecycle(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        if (IsPerformanceLogEnabled(DebugLogPerformanceArea.Save))
        {
            LogPerformance(
                DebugLogPerformanceArea.Save,
                message);
        }
    }

    private void EnsureDebugLogRuntimeSettingsApplied()
    {
        if (_debugLogRuntimeSettingsApplied)
            return;

        _debugLogRuntimeSettingsApplied = true;

        if (debugLogConfig == null)
            return;

        if (debugLogConfig.DisableInfoLogStackTrace)
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
    }

    public bool IsPerformanceLogEnabled(DebugLogPerformanceArea area)
    {
        EnsureDebugLogRuntimeSettingsApplied();

        return debugLogConfig != null &&
               debugLogConfig.IsPerformanceEnabled(area);
    }

    public void LogPerformance(
    DebugLogPerformanceArea area,
    string message,
    [CallerMemberName] string callerMemberName = "",
    [CallerFilePath] string callerFilePath = "",
    [CallerLineNumber] int callerLineNumber = 0)
    {
        EnsureDebugLogRuntimeSettingsApplied();

        if (!IsPerformanceLogEnabled(area) ||
            string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        string callerFileName = callerFilePath;

        if (!string.IsNullOrWhiteSpace(callerFileName))
        {
            int slashIndex = callerFileName.LastIndexOf('/');
            int backslashIndex = callerFileName.LastIndexOf('\\');
            int separatorIndex = Math.Max(slashIndex, backslashIndex);

            if (separatorIndex >= 0 && separatorIndex + 1 < callerFileName.Length)
                callerFileName = callerFileName.Substring(separatorIndex + 1);
        }

        AppLog.Info(
            DebugLogChannel.Bootstrap,
            "[PerfLog][" + area + "] " +
            message +
            " | Source=" + callerFileName +
            ":" + callerLineNumber +
            ":" + callerMemberName);
    }
}
