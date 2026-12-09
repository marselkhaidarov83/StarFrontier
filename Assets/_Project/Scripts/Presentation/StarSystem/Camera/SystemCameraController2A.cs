using UnityEngine;
using System.Collections.Generic;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using System.Threading.Tasks;
#endif

public enum SystemCameraMode2A
{
    FollowShip,
    FreeLook,
    ReturningToShip,
    CenteringOnTarget,
    FollowNpc,
    FollowLoot,
    Combat,
    FramingFlightPractice
}

public sealed class SystemCameraController2A : CustomMonoBehaviour
{
    [Header("References")]
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Transform shipTarget;
    [SerializeField] private SystemCameraConfig cameraConfig;

    [Header("State")]
    [SerializeField]
    private SystemCameraMode2A mode =
        SystemCameraMode2A.FollowShip;

    private SimpleEventBus _eventBus;
    private IGameSessionService _gameSessionService;
    private IConfigService _configService;
    private ISystemTravelService _systemTravelService;
    private ISystemNpcRuntimeService _npcRuntimeService;
    private SystemSpaceLootService _spaceLootService;
    private string _followedNpcId;
    private string _followedLootId;

    private MapCameraController _mapCameraController;

    private bool _isInitialized;
    private bool _isSystemCameraActive;
    private bool _isSubscribedToEvents;

    private Vector3 _cameraVelocity;
    private float _zoomVelocity;

    /*
 * Положение цели запоминается в момент нажатия.
 *
 * Даже если планета продолжает двигаться,
 * камера не будет следовать за ней после клика.
 */
    private Vector3 _centerOnTargetPosition;

    private const float
        CenterOnTargetPositionTolerance =
            1f;
    private const float PracticeShipViewportHeight = .07f;
    private const float PracticeShipViewportY = .195f;
    private const float PracticeFrameDuration = .9f;
    private const float RangerStationViewportWidth = .20f;
    private const float RangerStationViewportY = .24f;
    private float _practiceFrameStartedAt;
    private float _practiceStartZoom;
    private float _practiceTargetZoom;
    private bool _restoreRangerStationZoom;
    private Vector2 _practiceStartOffsetPerZoom;
    private RectTransform _firstJumpDialog;
    private SystemExitNodeView2A _firstJumpExit;
    private SpriteRenderer _firstJumpShip;
    private bool _holdFirstJumpFrame;
    private bool _firstJumpFrameApplied;

    private float
        _defaultOrthographicSizeForCurrentSystem;

    private IPlayerAttackService _combatAttack;
    private SystemNpcViewBinder _combatBinder;
    private SpriteRenderer _combatPlayerSprite;
    private SystemCameraMode2A _modeBeforeCombat;
    private Vector3 _positionBeforeCombat;
    private float _zoomBeforeCombat;
    private Vector3 _combatMoveVelocity;
    private bool _combatManualPanning;
    private float _combatPanUntil;
    private float _combatZoomVelocity, _zoomInSince = -1f;
    private Rect _combatViewport, _combatPreferredViewport, _combatFallbackViewport;
    private RectTransform _combatTopHud, _bottomHud;
    private float _combatHudUpper, _combatHudLower;
    private SystemPlayerWeaponListHud2A _combatWeaponHud;
    private SystemPlayerThreatListHud2A _combatThreatHud;
    private SystemSelectedTargetInfoHud2A _combatInfoHud;
    private readonly Dictionary<string, float> _combatRanges = new();
    private readonly HashSet<string> _combatWeaponTargets = new();
    private string _selectedCameraNpcId, _combatPursuitId;
    private readonly HashSet<string> _combatNear = new();
    private readonly HashSet<string> _combatSeen = new();
    private readonly List<SystemNpcRuntimeState> _combatCandidates = new();
    private readonly Vector3[] _uiCorners = new Vector3[4];
    private Vector2 _combatSortOrigin;
    private readonly HashSet<string> _combatFramed = new();
    private readonly HashSet<string> _combatPreviousFramed = new();
    private Vector2 _combatPreviousMin, _combatPreviousMax;
    private float _combatPreviousTime = -1f;

    public bool IsCombatMode => mode == SystemCameraMode2A.Combat;
    public SystemCameraMode2A Mode => mode;

    public Camera TargetCamera => targetCamera;

    public bool IsSystemCameraActive =>
        _isSystemCameraActive;

    /*
     * Свойство сохранено для совместимости с другим кодом.
     * Фактическое значение берётся из MapCameraController.
     */
    public float MaxOrthographicSizeWithoutEmptySpace
    {
        get
        {
            ResolveMapCameraController();

            if (_mapCameraController != null)
            {
                return _mapCameraController
                    .MaxOrthographicSizeWithoutEmptySpace;
            }

            if (cameraConfig != null)
                return cameraConfig.MaxOrthographicSize;

            return 2000f;
        }
    }

    public void Initialize()
    {
        LogCustom(
            "[SystemCameraController2A] Initialize started"
        );

        if (_isInitialized)
        {
            LogCustom(
                "[SystemCameraController2A] Already initialized"
            );

            return;
        }

        if (targetCamera == null)
            targetCamera = Camera.main;

        if (targetCamera == null)
        {
            AppLog.Error(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "Target Camera is null and Camera.main not found");

            return;
        }

        if (cameraConfig == null)
        {
            AppLog.Error(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "Camera Config is not assigned");

            return;
        }

        if (Bootstrapper.Instance == null)
        {
            AppLog.Error(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "Bootstrapper.Instance is null");

            return;
        }

        if (Bootstrapper.Instance.ServiceRegistry == null)
        {
            AppLog.Error(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "ServiceRegistry is null");

            return;
        }

        Bootstrapper.Instance.ServiceRegistry
            .TryGet<SimpleEventBus>(
                out _eventBus
            );

        Bootstrapper.Instance.ServiceRegistry
            .TryGet<IGameSessionService>(
                out _gameSessionService
            );

        Bootstrapper.Instance.ServiceRegistry
            .TryGet<IConfigService>(
                out _configService
            );

        Bootstrapper.Instance.ServiceRegistry
            .TryGet<ISystemTravelService>(
                out _systemTravelService
            );

        if (_eventBus == null)
        {
            AppLog.Error(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "SimpleEventBus not found");

            return;
        }

        if (_gameSessionService == null)
        {
            AppLog.Warning(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "IGameSessionService not found");
        }

        if (_configService == null)
        {
            AppLog.Warning(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "IConfigService not found");
        }

        if (_systemTravelService == null)
        {
            AppLog.Warning(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "ISystemTravelService not found");
        }

        ResolveMapCameraController();

        SubscribeToEvents();
        ActivateSystemCameraSafely();

        _isInitialized = true;

        LogCustom(
            "[SystemCameraController2A] " +
            "Initialize finished safely"
        );
    }

    private void ResolveMapCameraController()
    {
        if (_mapCameraController != null)
            return;

        if (targetCamera == null)
            return;

        _mapCameraController =
            targetCamera.GetComponent<MapCameraController>();
    }

    private void ActivateSystemCameraSafely()
    {
        ExitCombatMode();
        LogCustom(
            "[SystemCameraController2A] " +
            "ActivateSystemCameraSafely started"
        );

        _isSystemCameraActive = true;

        if (targetCamera == null)
        {
            AppLog.Error(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "Cannot activate: targetCamera is null");

            return;
        }

        ResolveMapCameraController();

        UpdateDefaultCameraSizeForCurrentSystem();

        bool restoredZoom = _mapCameraController != null &&
            _mapCameraController.TryRestoreRememberedZoom();
        if (!restoredZoom && cameraConfig != null)
            SetZoomImmediate(_defaultOrthographicSizeForCurrentSystem);
        var path = _gameSessionService?.State?.Player?.StartingPath;
        if (!_isInitialized)
            _restoreRangerStationZoom = restoredZoom &&
                path is { Version: StartingPathState.CurrentVersion, RangerDeparturePending: true };

        if (!restoredZoom && path is { Version: StartingPathState.CurrentVersion } &&
            (StartingPathState.IsFlightPractice(path.Step) ||
                path.Step is StartingPathStep.PanCamera or StartingPathStep.ReturnCamera))
        {
            ApplyFramingZoom(GetFlightPracticeZoom(targetCamera.orthographicSize));
            _mapCameraController?.RememberZoom(targetCamera.orthographicSize);
            restoredZoom = true;
        }
        bool startFrameApplied = !restoredZoom && TryApplyNewGameStartFrame();

        if (!startFrameApplied)
        {
            MoveCameraTo(GetFollowShipCameraPosition());
            mode = SystemCameraMode2A.FollowShip;
        }

        _cameraVelocity = Vector3.zero;
        _zoomVelocity = 0f;

        LogCustom(
            "[SystemCameraController2A] " +
            "ActivateSystemCameraSafely finished. " +
            "StartFrameApplied = " +
            startFrameApplied
        );
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private void OnDisable()
    {
        if (_captureCanvas != null) _captureCanvas.gameObject.SetActive(false);
        if (_captureActive) StopCombatCapture();
    }
#endif

    private void OnDestroy()
    {
        #if UNITY_EDITOR || DEVELOPMENT_BUILD
        StopCombatCapture();
        if (_captureCanvas != null) Destroy(_captureCanvas.gameObject);
        #endif
        ExitCombatMode();
        UnsubscribeFromEvents();
    }

    private void LateUpdate()
    {
        double startedAt =
            Time.realtimeSinceStartupAsDouble;

        try
        {
            if (!_isInitialized)
                return;

            if (!_isSystemCameraActive)
                return;

            if (targetCamera == null)
                return;

            if (_firstJumpDialog != null && UpdateFirstJumpFrame())
                return;

            switch (mode)
            {
                case SystemCameraMode2A.Combat:
                    UpdateCombatMode();
                    break;

                case SystemCameraMode2A.FollowShip:
                    UpdateFollowShip();
                    break;

                case SystemCameraMode2A.FramingFlightPractice:
                    UpdateFlightPracticeFrame();
                    break;

                case SystemCameraMode2A.ReturningToShip:
                    UpdateReturnToShip();
                    break;

                case SystemCameraMode2A.CenteringOnTarget:
                    UpdateCenterOnTarget();
                    break;

                case SystemCameraMode2A.FollowNpc:
                    UpdateFollowNpc();
                    break;

                case SystemCameraMode2A.FollowLoot:
                    UpdateFollowLoot();
                    break;

                case SystemCameraMode2A.FreeLook:
                    ReclampCurrentPosition();
                    break;
            }
        }
        finally
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            RefreshCaptureUI();
#endif
            VisualUpdatePerfLog.LogIfSlow(
                "SystemCameraController2A.LateUpdate",
                startedAt,
                "Mode=" + mode);
        }
    }

    public void EnterFreeLook()
    {
        if (IsCombatMode) return;
        if (!_isSystemCameraActive)
            return;

        mode = SystemCameraMode2A.FreeLook;
        _followedNpcId = null;
        _followedLootId = null;
        _cameraVelocity = Vector3.zero;
    }

    // Follow the selected ship without changing zoom or the player's movement target.
    public bool FocusOnNpc(string runtimeNpcId)
    {
        if (IsCombatMode) return false;
        if (!_isInitialized || !_isSystemCameraActive || targetCamera == null)
            return false;

        if (_npcRuntimeService == null && Bootstrapper.Instance != null)
            Bootstrapper.Instance.ServiceRegistry.TryGet(out _npcRuntimeService);

        _followedNpcId = runtimeNpcId;
        _followedLootId = null;
        if (!TryGetFollowedNpc(out _))
        {
            _followedNpcId = null;
            return false;
        }

        mode = SystemCameraMode2A.FollowNpc;
        _cameraVelocity = Vector3.zero;
        _zoomVelocity = 0f;
        ResolveMapCameraController();
        UpdateFollowNpc();
        return true;
    }

    public bool FocusOnLoot(string lootId)
    {
        if (IsCombatMode) return false;
        if (!_isInitialized || !_isSystemCameraActive || targetCamera == null)
            return false;

        if (_spaceLootService == null && Bootstrapper.Instance != null)
            Bootstrapper.Instance.ServiceRegistry.TryGet(out _spaceLootService);

        _followedLootId = lootId;
        if (!TryGetFollowedLoot(out _))
        {
            _followedLootId = null;
            return false;
        }

        _followedNpcId = null;
        mode = SystemCameraMode2A.FollowLoot;
        _cameraVelocity = Vector3.zero;
        _zoomVelocity = 0f;
        ResolveMapCameraController();
        UpdateFollowLoot();
        return true;
    }

    private bool TryGetFollowedLoot(out SpaceLootRuntimeState loot)
    {
        loot = null;
        if (_spaceLootService == null || string.IsNullOrWhiteSpace(_followedLootId))
            return false;

        foreach (SpaceLootRuntimeState candidate in _spaceLootService.Loot)
        {
            if (candidate == null || candidate.LootId != _followedLootId ||
                candidate.SystemId != _gameSessionService?.State?.Player?.CurrentSystemId)
                continue;

            loot = candidate;
            return true;
        }

        return false;
    }

    private void UpdateFollowLoot()
    {
        if (!TryGetFollowedLoot(out SpaceLootRuntimeState loot))
        {
            EnterFreeLook();
            return;
        }

        MoveCameraTo(new Vector3(loot.Position.x, loot.Position.y,
            targetCamera.transform.position.z));
    }

    private bool TryGetFollowedNpc(out SystemNpcRuntimeState npc)
    {
        npc = null;
        return _npcRuntimeService != null && !string.IsNullOrWhiteSpace(_followedNpcId) &&
            _npcRuntimeService.TryGetNpc(_followedNpcId, out npc) && npc != null &&
            npc.IsAlive && !npc.IsOnPlanet &&
            !string.IsNullOrWhiteSpace(npc.CurrentSystemId) &&
            npc.CurrentSystemId == _gameSessionService?.State?.Player?.CurrentSystemId;
    }

    private void UpdateFollowNpc()
    {
        if (!TryGetFollowedNpc(out SystemNpcRuntimeState npc))
        {
            EnterFreeLook();
            return;
        }

        Vector3 position = npc.CurrentPosition;
        MoveCameraTo(new Vector3(position.x, position.y, targetCamera.transform.position.z));
    }

    public void FocusFlightPractice()
    {
        if (targetCamera == null) return;
        ReturnToShip();
        _practiceStartZoom = Mathf.Max(.01f, targetCamera.orthographicSize);
        _practiceTargetZoom = GetFlightPracticeZoom(_practiceStartZoom);
        _mapCameraController?.RememberZoom(_practiceTargetZoom);
        _mapCameraController?.FlushZoomPreference();
        _practiceStartOffsetPerZoom = (Vector2)(targetCamera.transform.position - GetShipTargetPosition()) /
            _practiceStartZoom;
        _practiceFrameStartedAt = Time.unscaledTime;
        mode = SystemCameraMode2A.FramingFlightPractice;
    }

    private float GetFlightPracticeZoom(float currentZoom)
    {
        var renderer = ResolvePlayerSprite();
        float shipHeight = renderer != null ? renderer.bounds.size.y : 0f;
        return shipHeight > 0f ? shipHeight / (2f * PracticeShipViewportHeight) : currentZoom * .20f;
    }

    private void UpdateFlightPracticeFrame()
    {
        float progress = Mathf.Clamp01((Time.unscaledTime - _practiceFrameStartedAt) / PracticeFrameDuration);
        float blend = Mathf.SmoothStep(0f, 1f, progress);
        float zoom = _practiceStartZoom * Mathf.Pow(_practiceTargetZoom / _practiceStartZoom, blend);
        ApplyFramingZoom(zoom);

        Vector2 startOffset = _practiceStartOffsetPerZoom * targetCamera.orthographicSize;
        Vector3 ship = GetShipTargetPosition();
        var from = new Vector3(ship.x + startOffset.x, ship.y + startOffset.y, targetCamera.transform.position.z);
        MoveCameraTo(Vector3.Lerp(from, GetFollowShipCameraPosition(), blend));
        if (progress >= 1f)
            mode = SystemCameraMode2A.FollowShip;
    }

    private void ApplyFramingZoom(float zoom)
    {
        ResolveMapCameraController();
        if (_mapCameraController != null)
            _mapCameraController.SetZoomImmediate(zoom);
        else
            targetCamera.orthographicSize = Mathf.Clamp(zoom, .01f, MaxOrthographicSizeWithoutEmptySpace);
    }

    public void FrameFirstJumpArrival(RectTransform dialog, bool holdPosition)
    {
        if (targetCamera == null || !_isSystemCameraActive) return;

        _holdFirstJumpFrame = holdPosition;
        _firstJumpDialog = dialog;
    }

    public void EndFirstJumpFrame()
    {
        if (_firstJumpDialog == null) return;

        _firstJumpDialog = null;
        _firstJumpExit = null;
        _firstJumpShip = null;
        bool frameWasApplied = _firstJumpFrameApplied;
        _firstJumpFrameApplied = false;
        if (frameWasApplied) EnterFreeLook();
    }

    private bool UpdateFirstJumpFrame()
    {
        if (_holdFirstJumpFrame && _firstJumpFrameApplied) return true;

        if (_firstJumpExit == null)
        {
            var route = _configService?.NewGameConfig?.TradeRoute;
            if (route == null) return false;
            foreach (var exit in FindObjectsByType<SystemExitNodeView2A>(FindObjectsSortMode.None))
            {
                if (exit.Route != route) continue;
                _firstJumpExit = exit;
                break;
            }
            if (_firstJumpExit == null) return false;
        }

        if (_firstJumpShip == null) _firstJumpShip = ResolvePlayerSprite();
        Bounds bounds = _firstJumpExit.GetMapBounds();
        bounds.Encapsulate(_firstJumpShip != null
            ? _firstJumpShip.bounds
            : new Bounds(GetShipTargetPosition(), Vector3.zero));

        float bottom = GetBottomHudViewportEdge();
        const float defaultArrivalDialogBottom = .36f;
        // A save can reopen on the second line without the arrival dialog having been laid out.
        float top = _holdFirstJumpFrame
            ? defaultArrivalDialogBottom
            : GetUiViewportEdge(_firstJumpDialog, useLowerEdge: true, fallback: defaultArrivalDialogBottom);
        if (top <= bottom) return false;

        // Center the group below the dialog and clear of the controls on the right.
        const float centerX = .46f;
        float height = 2f * targetCamera.orthographicSize;
        var center = bounds.center;
        center.x += (.5f - centerX) * height * targetCamera.aspect;
        center.y += (.5f - (bottom + top) * .5f) * height;
        center.z = targetCamera.transform.position.z;
        // The exit can be near the map edge, where normal camera limits would obstruct this frame.
        targetCamera.transform.position = center;
        _firstJumpFrameApplied = true;
        return true;
    }

    public bool FrameRangerStation()
    {
        var station = _systemTravelService?.State?.Destination?.StationData;
        if (station == null || !CanCenterOnMovementTarget) return false;

        ExitCombatMode();
        float stationWidth = GetStationWorldSize(station);
        var icon = station.EffectiveIcon;
        if (icon != null)
        {
            Vector3 size = icon.bounds.size;
            float longestSide = Mathf.Max(size.x, size.y);
            if (longestSide > 0f) stationWidth *= size.x / longestSide;
        }

        float zoom = _restoreRangerStationZoom ? targetCamera.orthographicSize :
            stationWidth / (2f * Mathf.Max(.01f, targetCamera.aspect) * RangerStationViewportWidth);
        _restoreRangerStationZoom = false;
        ApplyFramingZoom(zoom);
        _mapCameraController?.RememberZoom(targetCamera.orthographicSize);
        _mapCameraController?.FlushZoomPreference();
        var position = _systemTravelService.GetCurrentDestinationPosition();
        position.y += (.5f - RangerStationViewportY) * 2f * targetCamera.orthographicSize;
        position.z = targetCamera.transform.position.z;
        MoveCameraTo(position);
        _cameraVelocity = Vector3.zero;
        mode = SystemCameraMode2A.FreeLook;
        return true;
    }

    public void ReturnToShip()
    {
        ExitCombatMode();
        if (targetCamera == null)
        {
            AppLog.Error(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "ReturnToShip failed: targetCamera is null");

            return;
        }

        if (!_isSystemCameraActive)
        {
            AppLog.Warning(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "ReturnToShip called while camera is inactive. " +
                "Reactivating.");

            ActivateSystemCameraSafely();
        }

        ResolveMapCameraController();

        _followedNpcId = null;
        _followedLootId = null;
        mode = SystemCameraMode2A.ReturningToShip;

        _cameraVelocity = Vector3.zero;
        _zoomVelocity = 0f;

    }

    /// <summary>
    /// Можно ли сейчас центрировать камеру
    /// на цели движения корабля.
    /// </summary>
    public bool CanCenterOnMovementTarget
    {
        get
        {
            return
                _isInitialized &&
                _isSystemCameraActive &&
                targetCamera != null &&
                _systemTravelService != null &&
                _systemTravelService.State != null &&
                _systemTravelService.State.HasDestination;
        }
    }

    /// <summary>
    /// Один раз центрирует камеру на текущей
    /// цели движения корабля.
    ///
    /// После центрирования камера остаётся
    /// в режиме FreeLook и больше не следует
    /// ни за кораблём, ни за самой целью.
    /// </summary>
    /// <summary>
    /// Плавно перемещает камеру к текущей
    /// цели движения корабля.
    ///
    /// Положение цели сохраняется в момент клика.
    /// После завершения перехода камера остаётся
    /// в режиме FreeLook.
    /// </summary>
    public bool CenterOnMovementTarget()
    {
        ExitCombatMode();
        if (!CanCenterOnMovementTarget)
        {
            AppLog.Warning(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "CenterOnMovementTarget skipped: " +
                "movement target is unavailable.");

            return false;
        }

        ResolveMapCameraController();

        /*
         * Запоминаем положение цели только один раз.
         *
         * Если целью является движущаяся планета,
         * камера переместится к положению планеты
         * на момент нажатия и не будет следовать
         * за ней дальше.
         */
        _followedNpcId = null;
        _followedLootId = null;
        _centerOnTargetPosition =
            _systemTravelService
                .GetCurrentDestinationPosition();

        _cameraVelocity =
            Vector3.zero;

        _zoomVelocity =
            0f;

        mode = SystemCameraMode2A.CenteringOnTarget;

        return true;
    }

    public void NotifyManualZoomStarted()
    {
        if (IsCombatMode) return;
        if (!_isSystemCameraActive)
            return;

        if (mode is SystemCameraMode2A.ReturningToShip or SystemCameraMode2A.FramingFlightPractice)
        {
            /*
             * При ручном зуме продолжаем следить за кораблём
             * в обычном режиме слежения.
             */
            mode =
                SystemCameraMode2A.FollowShip;

            _zoomVelocity =
                0f;

            return;
        }

        if (mode ==
            SystemCameraMode2A.CenteringOnTarget)
        {
            /*
             * При ручном вмешательстве прекращаем
             * автоматическое центрирование и остаёмся
             * в текущей точке карты.
             */
            mode =
                SystemCameraMode2A.FreeLook;

            _cameraVelocity =
                Vector3.zero;

            _zoomVelocity =
                0f;
        }
    }

    public void BeginManualPan()
    {
        if (IsCombatMode)
        {
            _combatManualPanning = true;
            _combatMoveVelocity = Vector3.zero;
        }
        else EnterFreeLook();
    }

    public void EndManualPan()
    {
        if (!IsCombatMode) return;
        _combatManualPanning = false;
        _combatPanUntil = Time.unscaledTime + cameraConfig.CombatPanResumeDelay;
    }

    public void MoveFreeLookByScreenDelta(
        Vector2 screenDelta
    )
    {
        if (!_isSystemCameraActive)
            return;

        if (targetCamera == null)
            return;

        if (!IsCombatMode) EnterFreeLook();
        else
        {
            _combatPanUntil = Time.unscaledTime + cameraConfig.CombatPanResumeDelay;
            _combatMoveVelocity = Vector3.zero;
        }

        float unitsPerPixel =
            GetWorldUnitsPerScreenPixel();

        Vector3 worldDelta = new Vector3(
            screenDelta.x * unitsPerPixel,
            screenDelta.y * unitsPerPixel,
            0f
        );

        Vector3 currentPosition =
            targetCamera.transform.position;

        Vector3 nextPosition =
            currentPosition -
            worldDelta * cameraConfig.DragSensitivity;

        MoveCameraTo(nextPosition);
        if ((targetCamera.transform.position - currentPosition).sqrMagnitude > .0001f &&
            Bootstrapper.Instance?.ServiceRegistry != null &&
            Bootstrapper.Instance.ServiceRegistry.TryGet<StartingPathService>(out var startingPath))
            startingPath.ObserveCameraPan();
    }

    public void ReclampCurrentPosition()
    {
        if (!_isSystemCameraActive)
            return;

        if (targetCamera == null)
            return;

        MoveCameraTo(
            targetCamera.transform.position
        );
    }

    private bool ResolveCombatServices()
    {
        if (!_isInitialized || !_isSystemCameraActive || targetCamera == null ||
            Bootstrapper.Instance == null || cameraConfig == null) return false;
        var registry = Bootstrapper.Instance.ServiceRegistry;
        if (_npcRuntimeService == null) registry.TryGet(out _npcRuntimeService);
        if (_combatAttack == null) registry.TryGet(out _combatAttack);
        return _npcRuntimeService != null && _combatAttack != null &&
            !string.IsNullOrEmpty(_gameSessionService?.State?.Player?.CurrentSystemId);
    }

    private bool IsCombatEnemy(SystemNpcRuntimeState npc, string systemId)
        => npc != null && npc.IsAlive && npc.IsHostileToPlayer && npc.CurrentSystemId == systemId;

    public bool HasCombatEnemies()
    {
        if (!ResolveCombatServices()) return false;
        string systemId = _gameSessionService.State.Player.CurrentSystemId;
        foreach (var npc in _npcRuntimeService.Npcs)
            if (IsCombatEnemy(npc, systemId)) return true;
        return false;
    }

    // The travel destination is the authoritative pursuit state. The explicit
    // panel request also covers selection before/without a successful route.
    private string ResolveCameraPursuitTarget(string systemId)
    {
        if (IsValidCameraNpc(_selectedCameraNpcId, systemId))
            return _selectedCameraNpcId;
        var destination = _systemTravelService?.State?.Destination;
        if (destination != null && destination.Type == TravelDestinationType.Npc &&
            IsValidCameraNpc(destination.RuntimeNpcId, systemId))
            return destination.RuntimeNpcId;
        return null;
    }

    private bool IsValidCameraNpc(string id, string systemId) =>
        !string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(systemId) && _npcRuntimeService != null &&
        _npcRuntimeService.TryGetNpc(id, out var npc) && npc != null &&
        npc.IsAvailableForCombat() && npc.CurrentSystemId == systemId;

    private void OnCameraNpcSelected(SystemSelectedTargetInfoPanelRequestedEvent2A evt)
    {
        _selectedCameraNpcId = evt.TargetType == SystemGameplayTargetType.Enemy ||
            evt.TargetType == SystemGameplayTargetType.Ally ? evt.TargetId : null;
    }

    private void OnCameraDestinationSelected(DestinationSelectedEvent evt)
    {
        _selectedCameraNpcId = evt.DestinationType == TravelDestinationType.Npc
            ? evt.RuntimeNpcId : null;
    }

    private void OnCameraNpcSelectionClosed(SystemSelectedTargetInfoPanelCloseRequestedEvent2A evt)
        => _selectedCameraNpcId = null;

    private void OnCameraObjectsOpened(SystemObjectsPanelRequestedEvent2A evt)
        => _selectedCameraNpcId = null;

    private void OnCameraObjectsClosed(SystemObjectsPanelCloseRequestedEvent2A evt)
        => _selectedCameraNpcId = null;

    private void CollectCombatTargets()
    {
        _combatRanges.Clear();
        _combatWeaponTargets.Clear();
        _combatPursuitId = null;
        if (!ResolveCombatServices()) return;
        var player = _gameSessionService.State.Player;
        var ship = player.PlayerShipState.GetActiveShip();
        if (ship == null || ship.CurrentHull <= 0) return;
        if (ship.EquippedWeaponIds != null)
        foreach (var pair in _combatAttack.WeaponTargetNpcIdsBySlot)
        {
            if (pair.Key < 0 || pair.Key >= ship.EquippedWeaponIds.Count ||
                string.IsNullOrEmpty(ship.EquippedWeaponIds[pair.Key]) ||
                string.IsNullOrEmpty(pair.Value) ||
                !_npcRuntimeService.TryGetNpc(pair.Value, out var npc) ||
                !IsCombatEnemy(npc, player.CurrentSystemId) || !npc.IsAvailableForCombat()) continue;
            var installed = ShipLoadoutRules.Weapon(ship, pair.Key);
            // Range is a weapon stat, not the result of a current hit/reach check.
            float range = installed?.RolledStats.Range ?? 0f;
            if (!(range > 0f) || float.IsInfinity(range))
            {
                var config = _configService?.GetWeaponConfigById(ship.EquippedWeaponIds[pair.Key]);
                range = config != null ? Mathf.Max(config.RangeMin, config.RangeMax) : 0f;
                if (!(range > 0f) || float.IsInfinity(range)) range = 0f;
            }
            _combatRanges.TryGetValue(pair.Value, out float previous);
            _combatRanges[pair.Value] = Mathf.Max(previous, range);
            _combatWeaponTargets.Add(pair.Value);
        }
        _combatPursuitId = ResolveCameraPursuitTarget(player.CurrentSystemId);
        if (!string.IsNullOrEmpty(_combatPursuitId) && !_combatRanges.ContainsKey(_combatPursuitId))
            _combatRanges.Add(_combatPursuitId, 0f);
    }

    public bool CanEnterCombatMode()
    {
        CollectCombatTargets();
        return _combatRanges.Count != 0;
    }

    public void ToggleCombatMode()
    {
        if (IsCombatMode) { ExitCombatMode(); return; }
        if (!CanEnterCombatMode()) return;
        _modeBeforeCombat = mode;
        _positionBeforeCombat = targetCamera.transform.position;
        _zoomBeforeCombat = targetCamera.orthographicSize;
        _combatMoveVelocity = Vector3.zero;
        _combatZoomVelocity = 0f;
        _combatManualPanning = false;
        _combatPanUntil = 0f;
        _zoomInSince = -1f;
        _combatNear.Clear(); _combatSeen.Clear();
        _combatFramed.Clear(); _combatPreviousFramed.Clear(); _combatPreviousTime = -1f;
        _combatPlayerSprite = ResolvePlayerSprite();
        _combatBinder = FindFirstObjectByType<SystemNpcViewBinder>();
        _combatWeaponHud = FindFirstObjectByType<SystemPlayerWeaponListHud2A>(FindObjectsInactive.Include);
        _combatThreatHud = FindFirstObjectByType<SystemPlayerThreatListHud2A>(FindObjectsInactive.Include);
        _combatInfoHud = FindFirstObjectByType<SystemSelectedTargetInfoHud2A>(FindObjectsInactive.Include);
        mode = SystemCameraMode2A.Combat;
        _combatWeaponHud?.SetCombatHudMode(true);
        _combatThreatHud?.SetCombatHudMode(true);
        _combatInfoHud?.SetCombatHudMode(true, PreferredCombatTarget());
        Canvas.ForceUpdateCanvases();
        CaptureCombatViewport();
    }

    private string PreferredCombatTarget()
    {
        if (!string.IsNullOrEmpty(_combatPursuitId)) return _combatPursuitId;
        if (_combatAttack != null && !string.IsNullOrEmpty(_combatAttack.CurrentTargetNpcId) &&
            _combatRanges.ContainsKey(_combatAttack.CurrentTargetNpcId)) return _combatAttack.CurrentTargetNpcId;
        string closest = null;
        float best = float.PositiveInfinity;
        Vector2 player = GetShipTargetPosition();
        foreach (var pair in _combatRanges)
            if (_npcRuntimeService.TryGetNpc(pair.Key, out var npc))
            {
                float distance = ((Vector2)npc.CurrentPosition - player).sqrMagnitude;
                if (distance < best) { best = distance; closest = pair.Key; }
            }
        return closest;
    }

    private void ExitCombatMode()
    {
        if (!IsCombatMode) return;
        mode = _modeBeforeCombat;
        if (mode == SystemCameraMode2A.Combat) mode = SystemCameraMode2A.FollowShip;
        if (_combatWeaponHud != null) _combatWeaponHud.SetCombatHudMode(false);
        if (_combatThreatHud != null) _combatThreatHud.SetCombatHudMode(false);
        if (_combatInfoHud != null) _combatInfoHud.SetCombatHudMode(false, null);
        _combatWeaponHud = null; _combatThreatHud = null; _combatInfoHud = null;
        _combatRanges.Clear(); _combatWeaponTargets.Clear(); _combatPursuitId = null;
        _combatNear.Clear(); _combatSeen.Clear(); _combatCandidates.Clear();
        _combatFramed.Clear(); _combatPreviousFramed.Clear(); _combatPreviousTime = -1f;
        _cameraVelocity = Vector3.zero; _zoomVelocity = 0f;
        _combatMoveVelocity = Vector3.zero; _combatZoomVelocity = 0f;
        _combatManualPanning = false; _combatPanUntil = 0f;
        if (targetCamera != null && _zoomBeforeCombat > 0f)
        {
            SetZoomImmediate(_zoomBeforeCombat);
            if (mode == SystemCameraMode2A.FreeLook) MoveCameraTo(_positionBeforeCombat);
        }
    }

    private float GetUiViewportEdge(RectTransform rect, bool useLowerEdge, float fallback)
    {
        if (rect == null || !rect.gameObject.activeInHierarchy) return fallback;
        rect.GetWorldCorners(_uiCorners);
        var canvas = rect.GetComponentInParent<Canvas>();
        var uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        float y = useLowerEdge ? float.PositiveInfinity : float.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            float screenY = RectTransformUtility.WorldToScreenPoint(uiCamera, _uiCorners[i]).y;
            y = useLowerEdge ? Mathf.Min(y, screenY) : Mathf.Max(y, screenY);
        }
        return Mathf.Clamp01((y - targetCamera.pixelRect.yMin) / Mathf.Max(1f, targetCamera.pixelRect.height));
    }

    private float GetBottomHudViewportEdge()
    {
        if (_bottomHud == null)
            _bottomHud = GameObject.Find("SafeAreaRoot_BottomHud")?.transform.Find("PF_SystemHudBottomRoot") as RectTransform;
        return GetUiViewportEdge(_bottomHud, false, .14f);
    }

    private void CaptureCombatViewport()
    {
        if (_combatTopHud == null)
            _combatTopHud = GameObject.Find("SafeAreaRoot_TopHud")?.transform.Find("PF_HudTopRoot") as RectTransform;
        float upper = GetUiViewportEdge(_combatTopHud, true, .86f);
        float lower = GetBottomHudViewportEdge();
        upper = Mathf.Min(upper, GetUiViewportEdge(_combatInfoHud?.CombatPanelRect, true, upper));
        lower = Mathf.Max(lower, GetUiViewportEdge(_combatWeaponHud?.CombatPanelRect, false, lower));
        lower = Mathf.Max(lower, GetUiViewportEdge(_combatThreatHud?.CombatPanelRect, false, lower));
        _combatHudUpper = upper;
        _combatHudLower = lower;
        // Never invent an unobstructed viewport if expanded HUDs occupy it.
        // A tiny positive interval keeps geometry valid; the real HUD bounds
        // are separately logged for diagnosis.
        if (upper <= lower + .002f)
        {
            float middle = Mathf.Clamp((upper + lower) * .5f, .001f, .999f);
            lower = middle - .001f;
            upper = middle + .001f;
        }
        float side = Mathf.Clamp(Mathf.Max(.10f, cameraConfig.CombatFramePadding), 0f, .45f);
        float vertical = Mathf.Min(Mathf.Max(.05f, cameraConfig.CombatFramePadding), (upper - lower) * .20f);
        _combatPreferredViewport = Rect.MinMaxRect(side, lower + vertical, 1f - side, upper - vertical);
        float fallback = Mathf.Clamp(cameraConfig.CombatFramePadding, 0f, .45f);
        float fallbackVertical = Mathf.Min(fallback, (upper - lower) * .10f);
        _combatFallbackViewport = Rect.MinMaxRect(fallback, lower + fallbackVertical, 1f - fallback, upper - fallbackVertical);
        _combatViewport = _combatPreferredViewport;
    }

    private static void ExpandCombatBounds(ref Vector2 min, ref Vector2 max, Vector2 position, Vector2 radius)
    {
        min = Vector2.Min(min, position - radius);
        max = Vector2.Max(max, position + radius);
    }

    private float CombatRequiredZoom(Vector2 min, Vector2 max)
    {
        Vector2 size = max - min;
        return Mathf.Max(.01f, Mathf.Max(size.x / (2f * targetCamera.aspect * _combatViewport.width),
            size.y / (2f * _combatViewport.height)));
    }

    private int CompareCombatDistance(SystemNpcRuntimeState a, SystemNpcRuntimeState b)
    {
        bool ap = a.RuntimeNpcId == _combatPursuitId;
        bool bp = b.RuntimeNpcId == _combatPursuitId;
        if (ap != bp) return ap ? -1 : 1;
        float da = ((Vector2)a.CurrentPosition - _combatSortOrigin).sqrMagnitude;
        float db = ((Vector2)b.CurrentPosition - _combatSortOrigin).sqrMagnitude;
        int result = da.CompareTo(db);
        return result != 0 ? result : System.StringComparer.Ordinal.Compare(a.RuntimeNpcId, b.RuntimeNpcId);
    }

    private void UpdateCombatMode()
    {
        CollectCombatTargets();
        if (_combatRanges.Count == 0) { ExitCombatMode(); return; }
        _combatInfoHud?.EnsureCombatInfoTarget(PreferredCombatTarget());
        Rect previousViewport = _combatViewport;
        // Read actual panel geometry each frame so an expanded HUD cannot
        // silently overlap the previously captured fixed battle viewport.
        CaptureCombatViewport();
        Vector2 player = GetShipTargetPosition();
        Vector2 playerRadius = Vector2.one * 4f;
        float shipWidth = 8f;
        if (_combatPlayerSprite != null && _combatPlayerSprite.sprite != null)
        {
            var bounds = _combatPlayerSprite.bounds;
            player = bounds.center;
            playerRadius = Vector2.Max(Vector2.one * .01f, (Vector2)bounds.extents);
            // Use a conservative, orientation-independent sprite width for the zoom cap.
            // Ship turns must not constantly change the maximum allowed zoom.
            var localSize = _combatPlayerSprite.sprite.bounds.size;
            var scale = _combatPlayerSprite.transform.lossyScale;
            shipWidth = Mathf.Max(.02f, Mathf.Min(
                localSize.x * Mathf.Abs(scale.x), localSize.y * Mathf.Abs(scale.y)));
        }
        float maxZoom = Mathf.Max(.01f, Mathf.Min(MaxOrthographicSizeWithoutEmptySpace,
            shipWidth / (2f * Mathf.Max(.01f, targetCamera.aspect) * cameraConfig.CombatMinShipWidth)));
        Vector2 min = player - playerRadius, max = player + playerRadius;
        _combatNear.RemoveWhere(id => !_combatRanges.ContainsKey(id));
        _combatSeen.RemoveWhere(id => !_combatRanges.ContainsKey(id));
        _combatCandidates.Clear();
        _combatFramed.Clear();
        foreach (var pair in _combatRanges)
        {
            if (!_npcRuntimeService.TryGetNpc(pair.Key, out var npc)) continue;
            float limit = pair.Value * (_combatNear.Contains(pair.Key)
                ? cameraConfig.CombatExcludeRangeFactor : cameraConfig.CombatIncludeRangeFactor);
            // Newly assigned targets start with the full exclusion radius.
            if (_combatSeen.Add(pair.Key))
                limit = pair.Value * cameraConfig.CombatExcludeRangeFactor;
            // Unknown/invalid range cannot by itself disqualify an assigned enemy;
            // the geometric player-size cap still limits zoom.
            // Pursuit is independent of weapon reach; only the existing geometric
            // player-size cap limits how far a selected ship can be framed.
            if (pair.Key != _combatPursuitId && pair.Value > 0f && Vector2.Distance(player, npc.CurrentPosition) > limit)
            {
                _combatNear.Remove(pair.Key);
                continue;
            }
            _combatNear.Add(pair.Key);
            _combatCandidates.Add(npc);
        }
        _combatSortOrigin = player;
        _combatCandidates.Sort(CompareCombatDistance);
        bool hasFittingEnemy = false;
        Vector2 closestMin = min, closestMax = max;
        bool capturedClosest = false;
        foreach (var npc in _combatCandidates)
        {
            Vector2 position = npc.CurrentPosition;
            Vector2 radius = playerRadius;
            Vector2 hullPosition = position, hullRadius = radius;
            if (_combatBinder != null && _combatBinder.TryGetView(npc.RuntimeNpcId, out var view))
            {
                var renderer = view.GetComponentInChildren<SpriteRenderer>();
                if (renderer != null)
                {
                    Bounds visualBounds = renderer.bounds;
                    hullPosition = visualBounds.center;
                    hullRadius = visualBounds.extents;
                    var targetMarker = view.GetComponent<CombatWeaponTargetMarkerView2A>();
                    if (targetMarker != null && targetMarker.TryGetCombatVisualBounds(out var targetBounds))
                        visualBounds.Encapsulate(targetBounds);
                    var statusMarker = view.GetComponent<CombatEnemyStatusMarkerView2A>();
                    if (statusMarker != null && statusMarker.TryGetCombatVisualBounds(out var statusBounds))
                        visualBounds.Encapsulate(statusBounds);
                    position = visualBounds.center;
                    radius = visualBounds.extents;
                }
                else position = hullPosition = view.transform.position;
            }
            Vector2 nextMin = min, nextMax = max;
            ExpandCombatBounds(ref nextMin, ref nextMax, position, radius);
            if (!capturedClosest)
            {
                closestMin = nextMin; closestMax = nextMax;
                capturedClosest = true;
            }
            if (CombatRequiredZoom(nextMin, nextMax) > maxZoom && !hasFittingEnemy)
            {
                // A tighter composition must not unnecessarily discard the
                // priority target. Relax the extra margins before giving up
                // the existing hard player-size cap; if needed retain hulls.
                Rect preferred = _combatViewport;
                _combatViewport = _combatFallbackViewport;
                if (CombatRequiredZoom(nextMin, nextMax) > maxZoom)
                {
                    Vector2 hullMin = min, hullMax = max;
                    ExpandCombatBounds(ref hullMin, ref hullMax, hullPosition, hullRadius);
                    if (CombatRequiredZoom(hullMin, hullMax) <= maxZoom)
                    { nextMin = hullMin; nextMax = hullMax; }
                    else _combatViewport = preferred;
                }
            }
            if (CombatRequiredZoom(nextMin, nextMax) > maxZoom) continue;
            min = nextMin; max = nextMax;
            _combatFramed.Add(npc.RuntimeNpcId);
            hasFittingEnemy = true;
        }
        // If a target is assigned but none fit the 10% player-size limit,
        // stay at the widest allowed combat frame instead of zooming into the player alone.
        // Bias toward the closest in-range candidate, if one exists.
        if (!hasFittingEnemy && capturedClosest)
        {
            min = closestMin; max = closestMax;
        }
        // Only forecast when the selected set is stable; never use prediction
        // to drop a target that fits now or violate the existing player-size cap.
        float hardRequired = hasFittingEnemy ? CombatRequiredZoom(min, max) :
            CombatRequiredZoom(player - playerRadius, player + playerRadius);
        float required = hasFittingEnemy ? hardRequired : maxZoom;
        Vector2 predictedMin = min, predictedMax = max;
        float now = Time.unscaledTime;
        float elapsed = now - _combatPreviousTime;
        if (hasFittingEnemy && previousViewport == _combatViewport && _combatPreviousTime >= 0f && elapsed > .001f && elapsed < .2f &&
            _combatPreviousFramed.SetEquals(_combatFramed))
        {
            const float lead = .35f;
            predictedMin = Vector2.Min(min, min + (min - _combatPreviousMin) * (lead / elapsed));
            predictedMax = Vector2.Max(max, max + (max - _combatPreviousMax) * (lead / elapsed));
            required = Mathf.Max(required, Mathf.Min(maxZoom, CombatRequiredZoom(predictedMin, predictedMax)));
        }
        _combatPreviousMin = min; _combatPreviousMax = max; _combatPreviousTime = now;
        _combatPreviousFramed.Clear();
        _combatPreviousFramed.UnionWith(_combatFramed);
        #if UNITY_EDITOR || DEVELOPMENT_BUILD
        _captureRequiredZoom = hardRequired;
        _captureDesiredZoom = required;
        _captureMaxZoom = maxZoom;
        #endif
        float dt = Mathf.Max(0f, Time.unscaledDeltaTime);
        float current = targetCamera.orthographicSize;
        float desired = current;
        if (required > current)
        {
            _zoomInSince = -1f;
            desired = required;
        }
        else if (required < current * (1f - cameraConfig.CombatDeadZone))
        {
            if (_zoomInSince < 0f) _zoomInSince = Time.unscaledTime;
            if (Time.unscaledTime - _zoomInSince >= cameraConfig.CombatZoomInDelay) desired = required;
        }
        else _zoomInSince = -1f;
        desired = Mathf.Min(desired, maxZoom);
        if (Mathf.Approximately(desired, current)) _combatZoomVelocity = 0f;
        float zoom = Mathf.SmoothDamp(current, desired, ref _combatZoomVelocity,
            desired > current ? cameraConfig.CombatZoomOutSmoothTime : cameraConfig.CombatZoomInSmoothTime,
            Mathf.Infinity, dt);
        // Smooth zoom is preferred, but must never delay a geometrically
        // possible fit. Manual pan keeps its existing priority.
        bool manual = _combatManualPanning || Time.unscaledTime < _combatPanUntil;
        if (!manual && zoom < hardRequired && hardRequired <= maxZoom)
        {
            zoom = Mathf.Min(maxZoom, hardRequired * 1.0001f);
            _combatZoomVelocity = 0f;
        }
        // Never sacrifice the minimum player ship size for a distant enemy.
        targetCamera.orthographicSize = Mathf.Clamp(zoom, .01f, maxZoom);
        // Keep combat zoom automatic, but give manual pan priority over automatic centering.
        if (manual)
        {
            _combatMoveVelocity = Vector3.zero;
            targetCamera.transform.position = ClampCameraPosition(targetCamera.transform.position);
            #if UNITY_EDITOR || DEVELOPMENT_BUILD
            _captureDesiredPosition = targetCamera.transform.position;
            #endif
            return;
        }
        float height = 2f * targetCamera.orthographicSize;
        float width = height * targetCamera.aspect;
        Vector2 center = (min + max) * .5f - new Vector2(
            (_combatViewport.center.x - .5f) * width, (_combatViewport.center.y - .5f) * height);
        Vector3 actual = targetCamera.transform.position;
        Vector3 desiredPosition = new Vector3(center.x, center.y, actual.z);
        bool fits = min.x >= actual.x + (_combatViewport.xMin - .5f) * width &&
            max.x <= actual.x + (_combatViewport.xMax - .5f) * width &&
            min.y >= actual.y + (_combatViewport.yMin - .5f) * height &&
            max.y <= actual.y + (_combatViewport.yMax - .5f) * height;
        // Position dead zone is independent of the larger zoom dead zone.
        // Tight group centering is essential during fast pursuit.
        Vector2 dead = new Vector2(width, height) * .01f;
        if (fits && Mathf.Abs(center.x - actual.x) <= dead.x && Mathf.Abs(center.y - actual.y) <= dead.y)
        {
            desiredPosition = actual;
            _combatMoveVelocity = Vector3.zero;
        }
        Vector3 smooth = Vector3.SmoothDamp(actual, desiredPosition, ref _combatMoveVelocity,
            Mathf.Min(.12f, cameraConfig.CombatMoveSmoothTime), Mathf.Infinity, dt);
        if (hasFittingEnemy)
        {
            // Limit composition error to 2% of screen on each axis, even at
            // low FPS. Both ends of the group receive equal priority.
            float sx = Mathf.Clamp(smooth.x, center.x - width * .02f, center.x + width * .02f);
            float sy = Mathf.Clamp(smooth.y, center.y - height * .02f, center.y + height * .02f);
            if (sx != smooth.x) _combatMoveVelocity.x = 0f;
            if (sy != smooth.y) _combatMoveVelocity.y = 0f;
            smooth.x = sx; smooth.y = sy;
        }
        // Clamp to the feasible center interval for ALL admitted ships.
        // If they cannot fit under the agreed zoom cap, preserve player priority.
        Vector2 safeMin = hasFittingEnemy && hardRequired <= targetCamera.orthographicSize
            ? min : player - playerRadius;
        Vector2 safeMax = hasFittingEnemy && hardRequired <= targetCamera.orthographicSize
            ? max : player + playerRadius;
        float xMin = safeMax.x - (_combatViewport.xMax - .5f) * width;
        float xMax = safeMin.x - (_combatViewport.xMin - .5f) * width;
        float yMin = safeMax.y - (_combatViewport.yMax - .5f) * height;
        float yMax = safeMin.y - (_combatViewport.yMin - .5f) * height;
        if (xMin <= xMax)
        {
            float x = Mathf.Clamp(smooth.x, xMin, xMax);
            if (x != smooth.x) _combatMoveVelocity.x = 0f;
            smooth.x = x;
        }
        else { smooth.x = (xMin + xMax) * .5f; _combatMoveVelocity.x = 0f; }
        if (yMin <= yMax)
        {
            float y = Mathf.Clamp(smooth.y, yMin, yMax);
            if (y != smooth.y) _combatMoveVelocity.y = 0f;
            smooth.y = y;
        }
        else { smooth.y = (yMin + yMax) * .5f; _combatMoveVelocity.y = 0f; }
        #if UNITY_EDITOR || DEVELOPMENT_BUILD
        _captureDesiredPosition = desiredPosition;
        #endif
        targetCamera.transform.position = smooth;
    }

    private void UpdateFollowShip()
    {
        Vector3 cameraPosition =
            targetCamera.transform.position;

        Vector3 desiredPosition = GetFollowShipCameraPosition();

        /*
         * Сначала ограничиваем желаемую позицию.
         * Если корабль находится у края, камера не пытается
         * постоянно ехать в недостижимую точку за границей.
         */
        Vector3 clampedDesiredPosition =
            ClampCameraPosition(desiredPosition);

        float distance = Vector2.Distance(
            new Vector2(
                cameraPosition.x,
                cameraPosition.y
            ),
            new Vector2(
                clampedDesiredPosition.x,
                clampedDesiredPosition.y
            )
        );

        // Sub-pixel tolerance avoids stopping and restarting the camera at close zoom.
        float stopTolerance = Mathf.Min(cameraConfig.FollowDeadZone,
            GetWorldUnitsPerScreenPixel() * 0.5f);
        if (distance <= stopTolerance)
        {
            _cameraVelocity = Vector3.zero;

            /*
             * Даже стоящую камеру повторно ограничиваем:
             * это необходимо после изменения зума.
             */
            MoveCameraTo(clampedDesiredPosition);
            return;
        }

        Vector3 smoothedPosition =
            Vector3.SmoothDamp(
                cameraPosition,
                clampedDesiredPosition,
                ref _cameraVelocity,
                cameraConfig.FollowSmoothTime,
                Mathf.Infinity,
                Time.unscaledDeltaTime
            );

        // Prevent smoothing lag from pushing the ship outside the useful
        // viewport at close zoom. Preserve map-bound clamping.
        float halfShortSide = targetCamera.orthographicSize * Mathf.Min(1f, targetCamera.aspect);
        float maxLag = Mathf.Max(0.001f, halfShortSide * 0.35f);
        smoothedPosition = Vector3.MoveTowards(clampedDesiredPosition, smoothedPosition, maxLag);
        MoveCameraTo(smoothedPosition);
    }

    /// <summary>
    /// Плавно перемещает камеру к сохранённому
    /// положению цели, сохраняя текущий масштаб.
    ///
    /// После завершения камера переходит
    /// в FreeLook и больше ни за чем не следует.
    /// </summary>
    private void UpdateCenterOnTarget()
    {
        if (targetCamera == null)
        {
            mode =
                SystemCameraMode2A.FreeLook;

            return;
        }

        Vector3 cameraPosition =
            targetCamera.transform.position;

        Vector3 desiredPosition =
            new Vector3(
                _centerOnTargetPosition.x,
                _centerOnTargetPosition.y,
                cameraPosition.z
            );

        /*
         * Ограничение пересчитывается для текущего масштаба камеры.
         */
        Vector3 clampedDesiredPosition =
            ClampCameraPosition(
                desiredPosition);

        Vector3 smoothedPosition =
            Vector3.SmoothDamp(
                cameraPosition,
                clampedDesiredPosition,
                ref _cameraVelocity,
                cameraConfig.ReturnSmoothTime
            );

        MoveCameraTo(
            smoothedPosition);

        Vector3 actualCameraPosition =
            targetCamera.transform.position;

        float remainingDistance =
            Vector2.Distance(
                new Vector2(
                    actualCameraPosition.x,
                    actualCameraPosition.y
                ),
                new Vector2(
                    clampedDesiredPosition.x,
                    clampedDesiredPosition.y
                )
            );

        bool positionReached =
            remainingDistance <=
            CenterOnTargetPositionTolerance;

        if (!positionReached)
        {
            return;
        }

        /*
         * Фиксируем конечную позицию без остаточной
         * погрешности SmoothDamp.
         */
        MoveCameraTo(
            clampedDesiredPosition);

        mode =
            SystemCameraMode2A.FreeLook;

        _cameraVelocity =
            Vector3.zero;

        _zoomVelocity =
            0f;
    }

    private void UpdateReturnToShip()
    {
        Vector3 cameraPosition =
            targetCamera.transform.position;

        Vector3 desiredPosition = GetFollowShipCameraPosition();

        Vector3 clampedDesiredPosition =
            ClampCameraPosition(desiredPosition);

        Vector3 smoothedPosition =
            Vector3.SmoothDamp(
                cameraPosition,
                clampedDesiredPosition,
                ref _cameraVelocity,
                cameraConfig.ReturnSmoothTime
            );

        MoveCameraTo(smoothedPosition);

        float remainingDistance = Vector2.Distance(
            targetCamera.transform.position, clampedDesiredPosition);
        if (remainingDistance <= CenterOnTargetPositionTolerance)
        {
            MoveCameraTo(clampedDesiredPosition);
            mode = SystemCameraMode2A.FollowShip;
            _cameraVelocity = Vector3.zero;
            if (Bootstrapper.Instance?.ServiceRegistry != null &&
                Bootstrapper.Instance.ServiceRegistry.TryGet<StartingPathService>(out var startingPath))
                startingPath.ObserveCameraFollowingShip();
        }
    }

    private float GetDefaultOrthographicSizeForCurrentSystem()
    {
        if (_defaultOrthographicSizeForCurrentSystem > 0f)
        {
            return ClampOrthographicSize(
                _defaultOrthographicSizeForCurrentSystem
            );
        }

        if (cameraConfig == null)
        {
            return Mathf.Min(
                1200f,
                MaxOrthographicSizeWithoutEmptySpace
            );
        }

        return ClampOrthographicSize(
            cameraConfig.DefaultOrthographicSize
        );
    }

    private float ClampOrthographicSize(float value)
    {
        float maximum =
            MaxOrthographicSizeWithoutEmptySpace;

        if (cameraConfig == null)
        {
            return Mathf.Clamp(
                value,
                0.01f,
                maximum
            );
        }

        float minimum =
            Mathf.Min(
                cameraConfig.MinOrthographicSize,
                maximum
            );

        return Mathf.Clamp(
            value,
            minimum,
            maximum
        );
    }

    private void SetZoomImmediate(float value)
    {
        float clampedValue =
            ClampOrthographicSize(value);

        ResolveMapCameraController();

        if (_mapCameraController != null)
        {
            _mapCameraController.SetZoomImmediate(
                clampedValue
            );

            return;
        }

        if (targetCamera != null)
        {
            targetCamera.orthographicSize =
                clampedValue;
        }
    }

    private void MoveCameraTo(Vector3 position)
    {
        Vector3 clampedPosition =
            ClampCameraPosition(position);

        targetCamera.transform.position =
            clampedPosition;
    }

    private Vector3 ClampCameraPosition(
        Vector3 position
    )
    {
        ResolveMapCameraController();

        if (_mapCameraController == null ||
            targetCamera == null)
        {
            return position;
        }

        return _mapCameraController.ClampPositionToMap(
            position,
            targetCamera.orthographicSize
        );
    }

    private Vector3 GetFollowShipCameraPosition()
    {
        Vector3 ship = GetShipTargetPosition();
        var path = _gameSessionService?.State?.Player?.StartingPath;
        bool practiceWrapUp = path is { Step: StartingPathStep.PanCamera, PendingStory: { Count: > 0 } } &&
            path.PendingStory[0] is (StartingPathStoryCue.FlightPracticeComplete or StartingPathStoryCue.FirstSignal);
        if (path is { Version: StartingPathState.CurrentVersion } &&
            (StartingPathState.IsFlightPractice(path.Step) || practiceWrapUp))
            ship.y += (.5f - PracticeShipViewportY) * 2f * targetCamera.orthographicSize;
        return new Vector3(ship.x, ship.y, targetCamera.transform.position.z);
    }

    private SpriteRenderer ResolvePlayerSprite()
    {
        var renderer = shipTarget != null ? shipTarget.GetComponentInChildren<SpriteRenderer>() : null;
        return renderer != null ? renderer :
            FindFirstObjectByType<PlayerSystemMapShipView>()?.GetComponentInChildren<SpriteRenderer>();
    }

    private Vector3 GetShipTargetPosition()
    {
        if (shipTarget != null)
            return shipTarget.position;

        if (_systemTravelService != null &&
            _systemTravelService.State != null)
        {
            return _systemTravelService.State
                .GetCurrentPosition();
        }

        return Vector3.zero;
    }

    private float GetWorldUnitsPerScreenPixel()
    {
        if (targetCamera == null)
            return 1f;

        if (Screen.height <= 0)
            return 1f;

        return
            targetCamera.orthographicSize *
            2f /
            Screen.height;
    }

    private void SubscribeToEvents()
    {
        if (_isSubscribedToEvents)
        {
            AppLog.Warning(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "SubscribeToEvents skipped: already subscribed");

            return;
        }

        if (_eventBus == null)
        {
            AppLog.Error(DebugLogChannel.SystemMap,
                typeof(SystemCameraController2A),
                "Cannot subscribe: eventBus is null");

            return;
        }

        _eventBus.Subscribe<DestinationSelectedEvent>(OnCameraDestinationSelected);
        _eventBus.Subscribe<SystemSelectedTargetInfoPanelRequestedEvent2A>(OnCameraNpcSelected);
        _eventBus.Subscribe<SystemSelectedTargetInfoPanelCloseRequestedEvent2A>(OnCameraNpcSelectionClosed);
        _eventBus.Subscribe<SystemObjectsPanelRequestedEvent2A>(OnCameraObjectsOpened);
        _eventBus.Subscribe<SystemObjectsPanelCloseRequestedEvent2A>(OnCameraObjectsClosed);
        _eventBus.Subscribe<StationVisitChangedEvent>(OnStationVisitChanged);
        _eventBus.Subscribe<GalaxyEnteredEvent>(
            OnGalaxyEntered
        );

        _eventBus.Subscribe<PlanetEnteredEvent>(
            OnPlanetEntered
        );

        _eventBus.Subscribe<StarSystemEnteredEvent>(
            OnSystemEntered
        );

        _isSubscribedToEvents = true;
    }

    private void UnsubscribeFromEvents()
    {
        if (!_isSubscribedToEvents)
            return;

        if (_eventBus == null)
            return;

        _eventBus.Unsubscribe<DestinationSelectedEvent>(OnCameraDestinationSelected);
        _eventBus.Unsubscribe<SystemSelectedTargetInfoPanelRequestedEvent2A>(OnCameraNpcSelected);
        _eventBus.Unsubscribe<SystemSelectedTargetInfoPanelCloseRequestedEvent2A>(OnCameraNpcSelectionClosed);
        _eventBus.Unsubscribe<SystemObjectsPanelRequestedEvent2A>(OnCameraObjectsOpened);
        _eventBus.Unsubscribe<SystemObjectsPanelCloseRequestedEvent2A>(OnCameraObjectsClosed);
        _eventBus.Unsubscribe<StationVisitChangedEvent>(OnStationVisitChanged);
        _eventBus.Unsubscribe<GalaxyEnteredEvent>(
            OnGalaxyEntered
        );

        _eventBus.Unsubscribe<PlanetEnteredEvent>(
            OnPlanetEntered
        );

        _eventBus.Unsubscribe<StarSystemEnteredEvent>(
            OnSystemEntered
        );

        _isSubscribedToEvents = false;
    }

    private void OnStationVisitChanged(StationVisitChangedEvent evt)
    {
        if (evt.Inside)
        {
            _selectedCameraNpcId = null;
            ExitCombatMode();
            if (_isSystemCameraActive && targetCamera != null)
            {
                ResolveMapCameraController();
                _mapCameraController?.RememberZoom(targetCamera.orthographicSize);
            }
            _mapCameraController?.FlushZoomPreference();
            _followedNpcId = null; _followedLootId = null;
            _isSystemCameraActive = false; mode = SystemCameraMode2A.FreeLook;
            _cameraVelocity = Vector3.zero; _zoomVelocity = 0f;
        }
        else if (string.IsNullOrEmpty(_gameSessionService?.State?.Player?.CurrentPlanetId))
            ActivateSystemCameraSafely();
    }

    private void OnSystemEntered(
        StarSystemEnteredEvent evt
    )
    {
        _selectedCameraNpcId = null;
        ExitCombatMode();
        _mapCameraController?.FlushZoomPreference();
        ActivateSystemCameraSafely();
    }

    private void OnGalaxyEntered(
        GalaxyEnteredEvent evt
    )
    {
        _selectedCameraNpcId = null;
        ExitCombatMode();
        _mapCameraController?.FlushZoomPreference();
        _followedNpcId = null;
        _followedLootId = null;
        _isSystemCameraActive = false;

        _cameraVelocity = Vector3.zero;
        _zoomVelocity = 0f;
    }

    private void OnPlanetEntered(
        PlanetEnteredEvent evt
    )
    {
        _selectedCameraNpcId = null;
        ExitCombatMode();
        _mapCameraController?.FlushZoomPreference();
        _followedNpcId = null;
        _followedLootId = null;
        _isSystemCameraActive = false;
        mode = SystemCameraMode2A.FreeLook;

        _cameraVelocity = Vector3.zero;
        _zoomVelocity = 0f;
    }

    private void UpdateDefaultCameraSizeForCurrentSystem()
    {
        if (targetCamera == null)
            return;

        if (cameraConfig == null)
            return;

        float desiredSize =
            cameraConfig.DefaultOrthographicSize;

        StarSystemConfig currentSystem =
            GetCurrentSystemConfig();

        if (currentSystem != null)
        {
            float largestObjectRadius =
                GetLargestObjectRadius(
                    currentSystem
                );

            desiredSize = Mathf.Max(
                desiredSize,
                largestObjectRadius * 4.5f
            );
        }

        targetCamera.orthographic = true;

        _defaultOrthographicSizeForCurrentSystem =
            ClampOrthographicSize(desiredSize);
    }

    private bool TryApplyNewGameStartFrame()
    {
        if (targetCamera == null ||
            cameraConfig == null ||
            !cameraConfig.UseNewGameStartFrame ||
            _gameSessionService == null ||
            _gameSessionService.State == null ||
            _gameSessionService.State.Player == null ||
            _configService == null ||
            _configService.NewGameConfig == null)
        {
            return false;
        }

        PlayerState player =
            _gameSessionService
                .State
                .Player;

        NewGameConfig newGameConfig =
            _configService
                .NewGameConfig;

        var startSystem = player.StartingPath?.Version == StartingPathState.CurrentVersion
            ? newGameConfig.OpeningSystem : newGameConfig.StartSystem;
        if (startSystem?.Sun == null || string.IsNullOrWhiteSpace(player.CurrentSystemId) ||
            player.CurrentSystemId != startSystem.Id)
        {
            return false;
        }

        Vector3 configuredStartPosition =
            newGameConfig.StartShipPosition;

        if (Vector2.Distance(
                new Vector2(
                    player.SystemMapShipPosition.x,
                    player.SystemMapShipPosition.y),
                new Vector2(
                    configuredStartPosition.x,
                    configuredStartPosition.y)) > 0.5f)
        {
            return false;
        }

        Vector3 shipPosition =
            GetShipTargetPosition();

        Vector3 sunPosition =
            new Vector3(
                startSystem.Sun.LocalOffset.x,
                startSystem.Sun.LocalOffset.y,
                shipPosition.z);

        float shipViewportY =
            cameraConfig
                .StartFrameShipBottomViewportPercent;

        float sunViewportY =
            cameraConfig
                .StartFrameSunBottomViewportPercent;

        float viewportGap =
            sunViewportY - shipViewportY;

        float worldGap =
            sunPosition.y - shipPosition.y;

        if (viewportGap <= 0.0001f ||
            worldGap <= 0.0001f)
        {
            return false;
        }

        float visibleHeight =
            worldGap /
            viewportGap;

        float desiredOrthographicSize =
            Mathf.Max(
                visibleHeight * 0.5f,
                cameraConfig.StartFrameMinOrthographicSize);

        desiredOrthographicSize =
            ClampNewGameStartFrameOrthographicSize(
                desiredOrthographicSize);

        SetZoomImmediate(
            desiredOrthographicSize);

        float cameraY =
            shipPosition.y -
            (shipViewportY - 0.5f) *
            desiredOrthographicSize *
            2f;

        Vector3 cameraPosition =
            new Vector3(
                (shipPosition.x + sunPosition.x) * 0.5f,
                cameraY,
                targetCamera.transform.position.z);

        MoveCameraTo(
            cameraPosition);

        mode =
            SystemCameraMode2A.FreeLook;

        return true;
    }

    private float ClampNewGameStartFrameOrthographicSize(
        float value)
    {
        float maximum =
            MaxOrthographicSizeWithoutEmptySpace;

        float minimum =
            Mathf.Min(
                cameraConfig.StartFrameMinOrthographicSize,
                maximum);

        return Mathf.Clamp(
            value,
            minimum,
            maximum);
    }

    private float GetLargestObjectRadius(
        StarSystemConfig systemConfig
    )
    {
        float largestRadius = 0f;

        if (systemConfig.Sun != null)
        {
            largestRadius = Mathf.Max(
                largestRadius,
                GetSunWorldSize(systemConfig.Sun) * 0.5f
            );
        }

        if (systemConfig.PlanetRefs != null)
        {
            foreach (
                PlanetConfig planet
                in systemConfig.PlanetRefs
            )
            {
                if (planet == null ||
                    planet.PlanetOrbit == null)
                {
                    continue;
                }

                largestRadius = Mathf.Max(
                    largestRadius,
                    GetPlanetWorldSize(
                        planet) * 0.5f
                );
            }
        }

        if (systemConfig.Station != null)
        {
            largestRadius = Mathf.Max(
                largestRadius,
                GetStationWorldSize(
                    systemConfig.Station) * 0.5f
            );
        }

        return largestRadius;
    }

    private float GetSunWorldSize(SunConfig sun)
    {
        if (_configService != null &&
            _configService.GameVisualConfig != null)
        {
            return _configService
                .GameVisualConfig
                .GetSunWorldSize(sun);
        }

        return sun != null
            ? sun.VisualSize
            : 0f;
    }

    private float GetPlanetWorldSize(PlanetConfig planet)
    {
        if (_configService != null &&
            _configService.GameVisualConfig != null)
        {
            return _configService
                .GameVisualConfig
                .GetPlanetWorldSize(planet);
        }

        return planet != null
            ? planet.VisualSize
            : 0f;
    }

    private float GetStationWorldSize(StationConfig station)
    {
        if (_configService != null &&
            _configService.GameVisualConfig != null)
        {
            return _configService
                .GameVisualConfig
                .GetStationWorldSize(station);
        }

        return station != null
            ? GameVisualConfig.DefaultStationVisualSize
            : 0f;
    }

    private StarSystemConfig GetCurrentSystemConfig()
    {
        if (_gameSessionService == null ||
            _gameSessionService.State == null ||
            _gameSessionService.State.Player == null)
        {
            return null;
        }

        string currentSystemId =
            _gameSessionService.State.Player
                .CurrentSystemId;

        if (string.IsNullOrWhiteSpace(
                currentSystemId
            ))
        {
            return null;
        }

        if (_configService == null)
            return null;

        if (_configService.TryGetStarSystem(
                currentSystemId,
                out StarSystemConfig systemConfig
            ))
        {
            return systemConfig;
        }

        return null;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Developer-only recorder. No scene wiring, saves, combat-state mutation
    // or production UI. Capture the actual composed Game View at end of frame.
    private float _captureRequiredZoom, _captureDesiredZoom, _captureMaxZoom;
    private Vector3 _captureDesiredPosition;
    private System.IO.StreamWriter _captureFrames, _captureEvents;
    private Coroutine _captureCoroutine;
    private string _captureDirectory, _captureArchive, _captureStatus = "";
    private double _captureStart, _captureNextImage;
    private long _captureImageBytes;
    private int _captureCount, _captureLossFrames, _captureSavedImages, _captureDroppedImages;
    private RenderTexture _captureFullRT, _captureSmallRT;
    private AsyncGPUReadbackRequest _captureReadback;
    private bool _captureReadbackPending;
    private string _capturePendingFile;
    private int _capturePendingWidth, _capturePendingHeight;
    private Task<long> _captureEncodeTask;
    private bool _captureUseAsync, _captureGodModeAtStart;
    private double _captureEnd;
    private bool _captureActive, _captureShown;
    private const float CaptureMaxSeconds = 120f;
    private const long CaptureMaxBytes = 200L * 1024L * 1024L;
    private readonly Dictionary<string, Vector3> _capturePreviousPositions = new();
    private double _capturePreviousSample;

    [System.Serializable]
    private sealed class CaptureShip
    {
        public string id, name, type, behavior, combatState, target, framing;
        public Vector3 world, statePosition, direction, velocity;
        public Rect viewportBounds;
        public float range;
        public int hull, shield, speed;
        public bool visible, insideSafe, hasRenderer, assigned, pursuit;
    }

    [System.Serializable]
    private sealed class CaptureFrame
    {
        public int frame, width, height, imageWidth, imageHeight;
        public Vector2 compositionOffset;
        public float groupCenterErrorX, groupCenterErrorY;
        public double seconds, frameMs, previousCaptureMs;
        public string mode, system, image, selectedTarget;
        public Vector3 camera, desiredCamera;
        public Quaternion cameraRotation;
        public float zoom, requiredZoom, desiredZoom, maxZoom;
        public Rect viewport, cameraPixelRect;
        public bool manualPan, automaticLoss, relaxedCombatMargins, godModeEnabled;
        public float hudUpper, hudLower;
        public bool hudBlocksBattleArea;
        public List<CaptureShip> ships = new();
        public List<CaptureAssignment> assignments = new();
    }

    [System.Serializable]
    private sealed class CaptureAssignment
    {
        public int slot;
        public string npc;
    }

    [System.Serializable]
    private sealed class CaptureEvent
    {
        public int frame, damage, hull, shield;
        public double seconds;
        public string kind, actor, target, weapon, system, projectile, targetType, reason;
        public int requestedDamage, appliedDamage;
        public bool allowDamage, damageOnArrival, targetAvailable, spawnHitFx, godModeEnabled;
        public Vector3 position, targetPosition;
        public float projectileSpeed;
        public bool didHit;
    }

    [System.Serializable]
    private sealed class CaptureSummary
    {
        public int frames, automaticLossFrames, savedImages, droppedImages;
        public bool asyncGpuReadback, godModeAtStart, godModeAtEnd;
        public string graphicsDevice;
        public double seconds;
        public string unity, platform, version, note;
    }

    [ContextMenu("Combat Analyzer/Start recording")]
    private void StartCombatCapture()
    {
        if (!Application.isPlaying || _captureActive || !_isInitialized || !_isSystemCameraActive ||
            targetCamera == null || _eventBus == null) return;
        try
        {
            string root = System.IO.Path.Combine(Application.persistentDataPath, "CombatVisualAnalyzer");
            _captureDirectory = System.IO.Path.Combine(root,
                System.DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" + System.Guid.NewGuid().ToString("N").Substring(0, 6));
            System.IO.Directory.CreateDirectory(_captureDirectory);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(_captureDirectory, "frames"));
            _captureFrames = new System.IO.StreamWriter(System.IO.Path.Combine(_captureDirectory, "telemetry.jsonl"));
            _captureEvents = new System.IO.StreamWriter(System.IO.Path.Combine(_captureDirectory, "events.jsonl"));
            _captureArchive = null;
            _captureStart = Time.realtimeSinceStartupAsDouble;
            _captureNextImage = _captureStart;
            _captureImageBytes = 0;
            _captureCount = _captureLossFrames = _captureSavedImages = _captureDroppedImages = 0;
            _captureUseAsync = SystemInfo.supportsAsyncGPUReadback;
            _captureGodModeAtStart = _configService?.DebugSettings?.IsGodModeEnabled == true;
            _captureEnd = 0;
            _capturePreviousPositions.Clear();
            _capturePreviousSample = 0;
            _captureActive = true;
            _captureStatus = "REC";
            _eventBus.Subscribe<GalaxyNpcProjectileCreatedEvent>(CaptureProjectileCreated);
            _eventBus.Subscribe<GalaxyNpcProjectileImpactEvent>(CaptureProjectileImpact);
            _eventBus.Subscribe<SystemNpcWeaponFiredEvent>(CaptureNpcFire);
            _eventBus.Subscribe<SystemNpcProjectileHitEvent>(CaptureNpcHit);
            _eventBus.Subscribe<SystemNpcDamagedEvent>(CaptureNpcDamage);
            _eventBus.Subscribe<PlayerDamagedByNpcEvent>(CapturePlayerDamage);
            _eventBus.Subscribe<PlayerCombatTargetService.DamageDiagnosticEvent>(CapturePlayerDamageDiagnostic);
            _eventBus.Subscribe<SystemNpcCombatService.ProjectileResolutionDiagnosticEvent>(CaptureProjectileResolutionDiagnostic);
            _captureCoroutine = StartCoroutine(CaptureCombatFrames());
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("Combat Analyzer start: " + ex.Message);
            StopCombatCapture();
        }
    }

    [ContextMenu("Combat Analyzer/Stop and export ZIP")]
    private void StopCombatCapture()
    {
        if (_captureCoroutine != null)
        {
            StopCoroutine(_captureCoroutine);
            _captureCoroutine = null;
        }
        FinishCombatCapture();
    }

    private void FinishCombatCapture()
    {
        if (!_captureActive)
        {
            _captureFrames?.Dispose(); _captureFrames = null;
            _captureEvents?.Dispose(); _captureEvents = null;
            return;
        }
        _captureEnd = Time.realtimeSinceStartupAsDouble;
        _captureActive = false;
        if (_eventBus != null)
        {
            _eventBus.Unsubscribe<GalaxyNpcProjectileCreatedEvent>(CaptureProjectileCreated);
            _eventBus.Unsubscribe<GalaxyNpcProjectileImpactEvent>(CaptureProjectileImpact);
            _eventBus.Unsubscribe<SystemNpcWeaponFiredEvent>(CaptureNpcFire);
            _eventBus.Unsubscribe<SystemNpcProjectileHitEvent>(CaptureNpcHit);
            _eventBus.Unsubscribe<SystemNpcDamagedEvent>(CaptureNpcDamage);
            _eventBus.Unsubscribe<PlayerDamagedByNpcEvent>(CapturePlayerDamage);
            _eventBus.Unsubscribe<PlayerCombatTargetService.DamageDiagnosticEvent>(CapturePlayerDamageDiagnostic);
            _eventBus.Unsubscribe<SystemNpcCombatService.ProjectileResolutionDiagnosticEvent>(CaptureProjectileResolutionDiagnostic);
        }
        try
        {
            // Drain the single in-flight readback/encode before creating the ZIP.
            try { DrainCaptureImage(true); }
            finally { ReleaseCaptureTextures(); }
            _captureFrames?.Dispose(); _captureFrames = null;
            _captureEvents?.Dispose(); _captureEvents = null;
            var summary = new CaptureSummary
            {
                frames = _captureCount, automaticLossFrames = _captureLossFrames,
                seconds = _captureEnd - _captureStart,
                savedImages = _captureSavedImages, droppedImages = _captureDroppedImages,
                asyncGpuReadback = _captureUseAsync,
                godModeAtStart = _captureGodModeAtStart,
                godModeAtEnd = _configService?.DebugSettings?.IsGodModeEnabled == true,
                graphicsDevice = SystemInfo.graphicsDeviceType.ToString(),
                unity = Application.unityVersion, platform = Application.platform.ToString(),
                version = Application.version,
                note = "10 Hz target JPEG, max 720x1600, asynchronous readback where supported, bounded encoder + rendered-frame JSONL. " +
                    "Image names are scheduled frame IDs; an exceptional dropped image may be absent from ZIP. " +
                    "insideSafe uses projected hull AABB and dynamic HUD-aware combat viewport, not pixel occlusion. " +
                    "projectile_impact.didHit is the legacy visual FX flag; projectile_damage_resolution.didHit indicates actual damage. " +
                    "player_damage_resolution provides the damage disposition, including god_mode. " +
                    "Group-center error is normalized screen distance from hull group midpoint to safe viewport center. " +
                    "Excluded range/size targets and manual pan are not automatic framing failures."
            };
            System.IO.File.WriteAllText(System.IO.Path.Combine(_captureDirectory, "summary.json"),
                JsonUtility.ToJson(summary, true));
            string archive = _captureDirectory + ".zip";
            // Store already-compressed JPEGs without recompressing. Keep source
            // files if export fails so diagnostics are recoverable.
            using (var stream = System.IO.File.Create(archive))
            using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create))
            {
                foreach (string file in System.IO.Directory.GetFiles(_captureDirectory, "*", System.IO.SearchOption.AllDirectories))
                {
                    string relative = file.Substring(_captureDirectory.Length + 1).Replace('\\', '/');
                    var entry = zip.CreateEntry(relative, file.EndsWith(".jpg")
                        ? System.IO.Compression.CompressionLevel.NoCompression
                        : System.IO.Compression.CompressionLevel.Fastest);
                    using (var input = System.IO.File.OpenRead(file))
                    using (var output = entry.Open()) input.CopyTo(output);
                }
            }
            _captureArchive = archive;
            _captureStatus = "ZIP saved";
            Debug.Log("Combat Analyzer ZIP: " + archive);
            try { System.IO.Directory.Delete(_captureDirectory, true); }
            catch (System.Exception cleanup) { Debug.LogWarning("Combat Analyzer cleanup: " + cleanup.Message); }
        }
        catch (System.Exception ex)
        {
            _captureStatus = "Export failed (raw files kept)";
            Debug.LogWarning("Combat Analyzer export failed; raw folder: " + _captureDirectory + " / " + ex.Message);
        }
    }

    private System.Collections.IEnumerator CaptureCombatFrames()
    {
        var end = new WaitForEndOfFrame();
        double previousCost = 0;
        while (_captureActive)
        {
            yield return end;
            if (!_captureActive) break;
            double now = Time.realtimeSinceStartupAsDouble;
            if (!_isSystemCameraActive || targetCamera == null || now - _captureStart >= CaptureMaxSeconds ||
                _captureImageBytes >= CaptureMaxBytes)
                break;
            try
            {
                var sample = BuildCaptureFrame(now);
                sample.previousCaptureMs = previousCost;
                DrainCaptureImage(false);
                if (now >= _captureNextImage)
                {
                    _captureNextImage += .1;
                    if (_captureNextImage <= now) _captureNextImage = now + .1;
                    if (_captureReadbackPending || _captureEncodeTask != null)
                        _captureDroppedImages++;
                    else
                    {
                        try { ScheduleCaptureImage(sample); }
                        catch (System.Exception ex)
                        {
                            _captureDroppedImages++;
                            Debug.LogWarning("Combat Analyzer image capture: " + ex.Message);
                        }
                    }
                }
                _captureFrames.WriteLine(JsonUtility.ToJson(sample));
                _captureCount++;
                if (sample.automaticLoss) _captureLossFrames++;
                previousCost = (Time.realtimeSinceStartupAsDouble - now) * 1000;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Combat Analyzer capture: " + ex.Message);
                break;
            }
        }
        _captureCoroutine = null;
        FinishCombatCapture();
    }

    private void EnsureCaptureTextures(int width, int height, int smallWidth, int smallHeight)
    {
        if (_captureFullRT != null && _captureFullRT.width == width && _captureFullRT.height == height &&
            _captureSmallRT != null && _captureSmallRT.width == smallWidth && _captureSmallRT.height == smallHeight)
            return;
        ReleaseCaptureTextures();
        _captureFullRT = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        _captureSmallRT = new RenderTexture(smallWidth, smallHeight, 0, RenderTextureFormat.ARGB32);
        _captureFullRT.filterMode = FilterMode.Bilinear;
        _captureSmallRT.filterMode = FilterMode.Bilinear;
        _captureFullRT.Create();
        _captureSmallRT.Create();
    }

    private void ReleaseCaptureTextures()
    {
        if (_captureFullRT != null) { _captureFullRT.Release(); Destroy(_captureFullRT); _captureFullRT = null; }
        if (_captureSmallRT != null) { _captureSmallRT.Release(); Destroy(_captureSmallRT); _captureSmallRT = null; }
    }

    private void ScheduleCaptureImage(CaptureFrame sample)
    {
        if (_captureImageBytes >= CaptureMaxBytes) return;
        float ratio = Mathf.Min(1f, 720f / Mathf.Max(1, Screen.width), 1600f / Mathf.Max(1, Screen.height));
        int width = Mathf.Max(1, Mathf.RoundToInt(Screen.width * ratio));
        int height = Mathf.Max(1, Mathf.RoundToInt(Screen.height * ratio));
        EnsureCaptureTextures(Screen.width, Screen.height, width, height);
        RenderTexture previousActive = RenderTexture.active;
        try
        {
            ScreenCapture.CaptureScreenshotIntoRenderTexture(_captureFullRT);
            Graphics.Blit(_captureFullRT, _captureSmallRT);
        }
        finally { RenderTexture.active = previousActive; }
        _capturePendingFile = System.IO.Path.Combine(_captureDirectory, "frames/" + sample.frame.ToString("D08") + ".jpg");
        _capturePendingWidth = width;
        _capturePendingHeight = height;
        if (_captureUseAsync)
        {
            try
            {
                _captureReadback = AsyncGPUReadback.Request(_captureSmallRT, 0, TextureFormat.RGBA32);
                _captureReadbackPending = true;
            }
            catch (System.Exception ex)
            {
                _captureUseAsync = false;
                Debug.LogWarning("Combat Analyzer async GPU fallback: " + ex.Message);
            }
        }
        if (!_captureReadbackPending)
        {
            // Unsupported GPU: read only the reduced image, not the full Game View.
            RenderTexture prior = RenderTexture.active;
            Texture2D texture = null;
            try
            {
                RenderTexture.active = _captureSmallRT;
                texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                QueueCaptureEncode(texture.GetRawTextureData(), false);
            }
            finally
            {
                RenderTexture.active = prior;
                if (texture != null) Destroy(texture);
            }
        }
        sample.image = "frames/" + sample.frame.ToString("D08") + ".jpg";
        sample.imageWidth = width;
        sample.imageHeight = height;
    }

    private void QueueCaptureEncode(byte[] pixels, bool flipRows)
    {
        string file = _capturePendingFile;
        int width = _capturePendingWidth, height = _capturePendingHeight;
        long remaining = CaptureMaxBytes - _captureImageBytes;
        // Only managed bytes and Unity's documented thread-safe array encoder
        // cross the thread boundary. No Texture2D, Camera or scene calls here.
        _captureEncodeTask = Task.Run(() =>
        {
            // Metal/top-origin GPU readback in the supplied OSXEditor archive
            // produced upside-down JPEGs. Convert to the CPU texture row order.
            if (flipRows)
            {
                int stride = width * 4;
                var row = new byte[stride];
                for (int y = 0; y < height / 2; y++)
                {
                    int a = y * stride, b = (height - 1 - y) * stride;
                    System.Buffer.BlockCopy(pixels, a, row, 0, stride);
                    System.Buffer.BlockCopy(pixels, b, pixels, a, stride);
                    System.Buffer.BlockCopy(row, 0, pixels, b, stride);
                }
            }
            byte[] jpg = ImageConversion.EncodeArrayToJPG(pixels, GraphicsFormat.R8G8B8A8_UNorm,
                (uint)width, (uint)height, 0, 75);
            if (jpg == null || jpg.Length == 0) return 0L;
            if (jpg.Length > remaining) return -1L;
            System.IO.File.WriteAllBytes(file, jpg);
            return (long)jpg.Length;
        });
    }

    private void DrainCaptureImage(bool wait)
    {
        if (_captureReadbackPending)
        {
            if (wait && !_captureReadback.done) _captureReadback.WaitForCompletion();
            if (_captureReadback.done)
            {
                _captureReadbackPending = false;
                try
                {
                    if (_captureReadback.hasError)
                    {
                        _captureDroppedImages++;
                        _captureUseAsync = false;
                    }
                    else QueueCaptureEncode(_captureReadback.GetData<byte>().ToArray(), SystemInfo.graphicsUVStartsAtTop);
                }
                catch (System.Exception ex)
                {
                    _captureDroppedImages++;
                    _captureUseAsync = false;
                    Debug.LogWarning("Combat Analyzer readback: " + ex.Message);
                }
            }
        }
        if (_captureEncodeTask == null || (!wait && !_captureEncodeTask.IsCompleted)) return;
        try
        {
            long length = _captureEncodeTask.GetAwaiter().GetResult();
            if (length > 0) { _captureImageBytes += length; _captureSavedImages++; }
            else
            {
                _captureDroppedImages++;
                if (length < 0) _captureImageBytes = CaptureMaxBytes;
            }
        }
        catch (System.Exception ex)
        {
            _captureDroppedImages++;
            Debug.LogWarning("Combat Analyzer encode: " + ex.Message);
        }
        finally { _captureEncodeTask = null; }
    }

    private CaptureFrame BuildCaptureFrame(double now)
    {
        var frame = new CaptureFrame
        {
            frame = Time.frameCount, seconds = now - _captureStart, frameMs = Time.unscaledDeltaTime * 1000,
            width = Screen.width, height = Screen.height,
            camera = targetCamera.transform.position, cameraRotation = targetCamera.transform.rotation,
            cameraPixelRect = targetCamera.pixelRect, zoom = targetCamera.orthographicSize, mode = mode.ToString(),
            viewport = IsCombatMode ? _combatViewport : new Rect(0, 0, 1, 1),
            relaxedCombatMargins = IsCombatMode && _combatViewport != _combatPreferredViewport,
            godModeEnabled = _configService?.DebugSettings?.IsGodModeEnabled == true,
            hudUpper = IsCombatMode ? _combatHudUpper : 1f,
            hudLower = IsCombatMode ? _combatHudLower : 0f,
            hudBlocksBattleArea = IsCombatMode && _combatHudUpper <= _combatHudLower,
            manualPan = IsCombatMode && (_combatManualPanning || Time.unscaledTime < _combatPanUntil),
            requiredZoom = IsCombatMode ? _captureRequiredZoom : 0f,
            desiredZoom = IsCombatMode ? _captureDesiredZoom : 0f,
            maxZoom = IsCombatMode ? _captureMaxZoom : 0f,
            desiredCamera = IsCombatMode ? _captureDesiredPosition : targetCamera.transform.position,
            system = _gameSessionService?.State?.Player?.CurrentSystemId
        };
        ResolveCombatServices();
        string pursuitId = IsCombatMode ? _combatPursuitId : ResolveCameraPursuitTarget(frame.system);
        frame.selectedTarget = pursuitId ?? _combatAttack?.CurrentTargetNpcId;
        if (_combatAttack != null)
            foreach (var pair in _combatAttack.WeaponTargetNpcIdsBySlot)
                frame.assignments.Add(new CaptureAssignment { slot = pair.Key, npc = pair.Value });
        if (_combatPlayerSprite == null)
            _combatPlayerSprite = ResolvePlayerSprite();
        if (_combatBinder == null) _combatBinder = FindFirstObjectByType<SystemNpcViewBinder>();
        var ship = _gameSessionService?.State?.Player?.PlayerShipState?.GetActiveShip();
        var player = new CaptureShip
        {
            id = "player", type = "Player", framing = "player", world = GetShipTargetPosition(),
            statePosition = GetShipTargetPosition(), hull = ship != null ? ship.CurrentHull : 0,
            shield = ship != null ? ship.CurrentShield : 0
        };
        ProjectCaptureShip(player, _combatPlayerSprite, frame.viewport, now);
        frame.ships.Add(player);
        if (IsCombatMode && !frame.manualPan && !player.insideSafe)
            frame.automaticLoss = true;
        if (_npcRuntimeService != null && !string.IsNullOrEmpty(frame.system))
            foreach (var npc in _npcRuntimeService.Npcs)
            {
                if (npc == null || !npc.IsAlive || npc.CurrentSystemId != frame.system || npc.IsOnPlanet) continue;
                bool candidate = _combatRanges.TryGetValue(npc.RuntimeNpcId, out float range);
                bool assigned = IsCombatMode && _combatWeaponTargets.Contains(npc.RuntimeNpcId);
                if (!IsCombatMode)
                    foreach (var assignment in frame.assignments)
                        if (assignment.npc == npc.RuntimeNpcId) { assigned = true; break; }
                bool pursuit = npc.RuntimeNpcId == pursuitId;
                string framing = !IsCombatMode ? "normal" : !candidate ? "unassigned" :
                    !_combatNear.Contains(npc.RuntimeNpcId) ? "range_excluded" :
                    _combatFramed.Contains(npc.RuntimeNpcId) ? "included" : "size_cap_excluded";
                var item = new CaptureShip
                {
                    id = npc.RuntimeNpcId, name = npc.DisplayName, type = npc.NpcType.ToString(),
                    behavior = npc.CurrentBehavior.ToString(), combatState = npc.CombatState.ToString(),
                    target = npc.CurrentTargetRuntimeNpcId, world = npc.CurrentPosition, statePosition = npc.CurrentPosition,
                    direction = npc.FacingDirection, speed = npc.Speed, hull = npc.CurrentHull, shield = npc.CurrentShield,
                    framing = framing, range = range, assigned = assigned, pursuit = pursuit
                };
                SpriteRenderer renderer = null;
                if (_combatBinder != null && _combatBinder.TryGetView(npc.RuntimeNpcId, out var view))
                    renderer = view.GetComponentInChildren<SpriteRenderer>();
                ProjectCaptureShip(item, renderer, frame.viewport, now);
                if (IsCombatMode && !frame.manualPan && framing == "included" && (!item.hasRenderer || !item.insideSafe))
                    frame.automaticLoss = true;
                frame.ships.Add(item);
            }
        if (IsCombatMode)
        {
            Vector2 min = new Vector2(player.viewportBounds.xMin, player.viewportBounds.yMin);
            Vector2 max = new Vector2(player.viewportBounds.xMax, player.viewportBounds.yMax);
            bool included = false;
            foreach (var item in frame.ships)
            {
                if (item.framing != "included" || !item.hasRenderer) continue;
                min = Vector2.Min(min, new Vector2(item.viewportBounds.xMin, item.viewportBounds.yMin));
                max = Vector2.Max(max, new Vector2(item.viewportBounds.xMax, item.viewportBounds.yMax));
                included = true;
            }
            if (included)
            {
                frame.compositionOffset = (min + max) * .5f - frame.viewport.center;
                frame.groupCenterErrorX = Mathf.Abs(frame.compositionOffset.x);
                frame.groupCenterErrorY = Mathf.Abs(frame.compositionOffset.y);
            }
        }
        _capturePreviousSample = now;
        return frame;
    }

    private void ProjectCaptureShip(CaptureShip ship, SpriteRenderer renderer, Rect safe, double now)
    {
        ship.hasRenderer = renderer != null && renderer.sprite != null;
        if (ship.hasRenderer)
        {
            Bounds bounds = renderer.bounds;
            ship.world = bounds.center;
            if (ship.id == "player") ship.direction = renderer.transform.up;
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            bool inFront = true;
            for (int i = 0; i < 8; i++)
            {
                var p = targetCamera.WorldToViewportPoint(bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
                inFront &= p.z > 0;
            }
            ship.viewportBounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            bool drawn = renderer.enabled && renderer.gameObject.activeInHierarchy && !renderer.forceRenderingOff;
            ship.visible = drawn && inFront && max.x >= 0 && min.x <= 1 && max.y >= 0 && min.y <= 1;
            const float epsilon = .0001f;
            ship.insideSafe = drawn && inFront && min.x >= safe.xMin - epsilon && max.x <= safe.xMax + epsilon &&
                min.y >= safe.yMin - epsilon && max.y <= safe.yMax + epsilon;
        }
        if (_capturePreviousPositions.TryGetValue(ship.id, out var previous) && now > _capturePreviousSample)
            ship.velocity = (ship.world - previous) / (float)(now - _capturePreviousSample);
        _capturePreviousPositions[ship.id] = ship.world;
    }

    private void WriteCaptureEvent(CaptureEvent evt)
    {
        if (!_captureActive || _captureEvents == null) return;
        try
        {
            evt.frame = Time.frameCount;
            if (string.IsNullOrEmpty(evt.system)) evt.system = _gameSessionService?.State?.Player?.CurrentSystemId;
            evt.seconds = Time.realtimeSinceStartupAsDouble - _captureStart;
            _captureEvents.WriteLine(JsonUtility.ToJson(evt));
        }
        catch (System.Exception ex) { Debug.LogWarning("Combat Analyzer event: " + ex.Message); }
    }

    private void CaptureProjectileCreated(GalaxyNpcProjectileCreatedEvent evt)
    {
        if (evt.SystemId != _gameSessionService?.State?.Player?.CurrentSystemId) return;
        WriteCaptureEvent(new CaptureEvent
        {
            kind = "projectile_created", projectile = evt.ProjectileId, system = evt.SystemId,
            actor = evt.ShooterNpcId, target = evt.TargetNpcId, targetType = evt.TargetType.ToString(),
            weapon = evt.WeaponConfigId, position = evt.StartPosition, targetPosition = evt.TargetPosition,
            projectileSpeed = evt.ProjectileSpeed
        });
    }

    private void CaptureProjectileImpact(GalaxyNpcProjectileImpactEvent evt)
    {
        if (evt.SystemId != _gameSessionService?.State?.Player?.CurrentSystemId) return;
        WriteCaptureEvent(new CaptureEvent
        {
            kind = "projectile_impact", projectile = evt.ProjectileId, system = evt.SystemId,
            actor = evt.ShooterNpcId, target = evt.TargetNpcId, targetType = evt.TargetType.ToString(),
            damage = evt.Damage, position = evt.HitPosition, didHit = evt.DidHit, spawnHitFx = evt.DidHit
        });
    }

    private void CapturePlayerDamageDiagnostic(PlayerCombatTargetService.DamageDiagnosticEvent evt)
        => WriteCaptureEvent(new CaptureEvent
        {
            kind = "player_damage_resolution", target = "player", reason = evt.Reason,
            requestedDamage = evt.Requested, appliedDamage = evt.Applied,
            godModeEnabled = _configService?.DebugSettings?.IsGodModeEnabled == true
        });

    private void CaptureProjectileResolutionDiagnostic(SystemNpcCombatService.ProjectileResolutionDiagnosticEvent evt)
    {
        if (evt.SystemId != _gameSessionService?.State?.Player?.CurrentSystemId) return;
        WriteCaptureEvent(new CaptureEvent
        {
            kind = "projectile_damage_resolution", system = evt.SystemId, projectile = evt.ProjectileId,
            actor = evt.ShooterId, target = evt.TargetId, targetType = evt.TargetType, weapon = evt.WeaponId,
            requestedDamage = evt.Damage, allowDamage = evt.AllowDamage, damageOnArrival = evt.DamageOnArrival,
            targetAvailable = evt.TargetAvailable, didHit = evt.DidHit, spawnHitFx = evt.SpawnHitFx,
            godModeEnabled = _configService?.DebugSettings?.IsGodModeEnabled == true
        });
    }

    private void CaptureNpcFire(SystemNpcWeaponFiredEvent evt) => WriteCaptureEvent(new CaptureEvent
    { kind = "npc_fire", actor = evt.ShooterNpcId, target = evt.TargetNpcId, weapon = evt.WeaponConfigId, damage = evt.Damage, position = evt.StartPosition });
    private void CaptureNpcHit(SystemNpcProjectileHitEvent evt) => WriteCaptureEvent(new CaptureEvent
    { kind = "npc_hit", actor = evt.ShooterNpcId, target = evt.TargetNpcId, damage = evt.Damage, position = evt.HitPosition });
    private void CaptureNpcDamage(SystemNpcDamagedEvent evt) => WriteCaptureEvent(new CaptureEvent
    { kind = "npc_damage", target = evt.RuntimeNpcId, damage = evt.Damage, hull = evt.CurrentHull, shield = evt.CurrentShield });
    private void CapturePlayerDamage(PlayerDamagedByNpcEvent evt) => WriteCaptureEvent(new CaptureEvent
    { kind = "player_damage", target = "player", damage = evt.Damage, hull = evt.CurrentHull, shield = evt.CurrentShield });

    private RectTransform _captureTopHud, _captureToggleRect, _capturePanel;
    private Canvas _captureCanvas;
    private Button _captureToggle, _captureStartButton, _captureShowZip, _captureHide;
    private Text _captureToggleText, _captureTitle, _captureStatusText;
    private Font _captureFont;

    private void EnsureCaptureUI()
    {
        if (_captureCanvas != null) return;
        // A genuine uGUI raycaster consumes pointer down/up/click before the
        // world Physics2DRaycaster can dispatch them to SystemMapClickArea2.
        // Keep the full-screen canvas itself transparent to raycasts.
        var root = new GameObject("CombatVisualAnalyzerCanvas", typeof(RectTransform),
            typeof(Canvas), typeof(GraphicRaycaster));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        _captureCanvas = root.GetComponent<Canvas>();
        _captureCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _captureCanvas.sortingOrder = 32760;
        _captureFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _captureToggle = MakeCaptureButton(root.transform, "SF_REC", "SF REC", out _captureToggleText);
        _captureToggleRect = (RectTransform)_captureToggle.transform;
        _captureToggle.onClick.AddListener(() =>
        {
            if (_captureActive) StopCombatCapture();
            else _captureShown = true;
            RefreshCaptureUI();
        });
        var panel = new GameObject("RecorderPanel", typeof(RectTransform), typeof(Image));
        _capturePanel = panel.GetComponent<RectTransform>();
        _capturePanel.SetParent(root.transform, false);
        var backdrop = panel.GetComponent<Image>();
        backdrop.color = new Color(.035f, .07f, .11f, .96f);
        backdrop.raycastTarget = true; // also consume clicks in the panel gaps
        _captureTitle = MakeCaptureText(_capturePanel, "Title", "Combat Visual Analyzer");
        _captureStatusText = MakeCaptureText(_capturePanel, "Status", "");
        _captureStartButton = MakeCaptureButton(_capturePanel, "Start", "Start (10 fps, max 120s)", out _);
        _captureStartButton.onClick.AddListener(() => { StartCombatCapture(); RefreshCaptureUI(); });
#if UNITY_EDITOR
        _captureShowZip = MakeCaptureButton(_capturePanel, "ShowZIP", "Show ZIP", out _);
        _captureShowZip.onClick.AddListener(() =>
        {
            if (!string.IsNullOrEmpty(_captureArchive))
                UnityEditor.EditorUtility.RevealInFinder(_captureArchive);
        });
#endif
        _captureHide = MakeCaptureButton(_capturePanel, "Hide", "Hide", out _);
        _captureHide.onClick.AddListener(() => { _captureShown = false; RefreshCaptureUI(); });
    }

    private Button MakeCaptureButton(Transform parent, string name, string label, out Text text)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = new Color(.09f, .33f, .49f, 1f);
        image.raycastTarget = true;
        var button = go.GetComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        text = MakeCaptureText(go.transform, "Label", label);
        var rect = text.rectTransform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
        return button;
    }

    private Text MakeCaptureText(Transform parent, string name, string label)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var text = go.GetComponent<Text>();
        text.font = _captureFont;
        text.fontStyle = FontStyle.Bold;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false;
        text.text = label;
        return text;
    }

    private static void SetCaptureRect(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private void RefreshCaptureUI()
    {
        if (!Application.isPlaying || !_isInitialized || !_isSystemCameraActive || targetCamera == null ||
            _configService?.DebugSettings?.ShowCombatRecorder != true)
        {
            if (_captureCanvas != null) _captureCanvas.gameObject.SetActive(false);
            return;
        }
        EnsureCaptureUI();
        if (!_captureCanvas.gameObject.activeSelf) _captureCanvas.gameObject.SetActive(true);
        Rect safe = Screen.safeArea;
        float scale = Mathf.Max(.65f, safe.width / 400f);
        float x = safe.xMin + 8f * scale;
        float top = Screen.height - safe.yMax;
        if (_captureTopHud == null)
            _captureTopHud = GameObject.Find("SafeAreaRoot_TopHud")?.transform.Find("PF_HudTopRoot") as RectTransform;
        float y = top + safe.height * .12f;
        if (_captureTopHud != null)
        {
            float edge = GetUiViewportEdge(_captureTopHud, true, .88f);
            y = Screen.height - (targetCamera.pixelRect.yMin + edge * targetCamera.pixelRect.height);
        }
        // Keep the entire selected-target header unobstructed. In combat
        // place the recorder below the live info panel, even when expanded.
        if (IsCombatMode && _combatInfoHud != null)
        {
            float edge = GetUiViewportEdge(_combatInfoHud.CombatPanelRect, true, 1f);
            y = Mathf.Max(y, Screen.height - (targetCamera.pixelRect.yMin + edge * targetCamera.pixelRect.height));
        }
        y = Mathf.Clamp(y, top, top + safe.height * .55f) + 8f * scale;
        float height = (_captureActive ? 36f : 48f) * scale;
        float width = Mathf.Min((_captureActive ? 118f : 148f) * scale, safe.xMax - x - 8f * scale);
        bool showPanel = !_captureActive && _captureShown;
        _captureToggle.gameObject.SetActive(!showPanel);
        _capturePanel.gameObject.SetActive(showPanel);
        SetCaptureRect(_captureToggleRect, x, y, width, height);
        _captureToggleText.text = _captureActive ? "STOP REC" : "SF REC";
        _captureToggleText.fontSize = Mathf.RoundToInt((_captureActive ? 17f : 21f) * scale);
        _captureToggle.image.color = _captureActive ? new Color(.7f, .13f, .12f) : new Color(.09f, .33f, .49f);
        if (!showPanel) return;
        float panelWidth = Mathf.Min(360f * scale, safe.xMax - x - 8f * scale);
        float inset = 8f * scale;
        float inner = panelWidth - 2f * inset;
        float row = inset;
        SetCaptureRect(_captureTitle.rectTransform, inset, row, inner, 28f * scale);
        _captureTitle.fontSize = Mathf.RoundToInt(19f * scale);
        row += 28f * scale;
        SetCaptureRect(_captureStatusText.rectTransform, inset, row, inner, 30f * scale);
        _captureStatusText.fontSize = Mathf.RoundToInt(16f * scale);
        _captureStatusText.text = _captureStatus;
        row += 34f * scale;
        LayoutCaptureButton(_captureStartButton, inset, row, inner, height, scale);
        row += height + inset;
        if (_captureShowZip != null)
        {
            bool available = !string.IsNullOrEmpty(_captureArchive);
            _captureShowZip.gameObject.SetActive(available);
            if (available)
            {
                LayoutCaptureButton(_captureShowZip, inset, row, inner, height, scale);
                row += height + inset;
            }
        }
        LayoutCaptureButton(_captureHide, inset, row, inner, height, scale);
        row += height + inset;
        SetCaptureRect(_capturePanel, x, y, panelWidth, row);
    }

    private static void LayoutCaptureButton(Button button, float x, float y, float width, float height, float scale)
    {
        SetCaptureRect((RectTransform)button.transform, x, y, width, height);
        button.GetComponentInChildren<Text>().fontSize = Mathf.RoundToInt(21f * scale);
    }
#endif

}
