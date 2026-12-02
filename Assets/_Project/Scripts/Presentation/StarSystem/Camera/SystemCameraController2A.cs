using UnityEngine;
using System.Collections.Generic;

public enum SystemCameraMode2A
{
    FollowShip,
    FreeLook,
    ReturningToShip,
    CenteringOnTarget,
    FollowNpc,
    FollowLoot,
    Combat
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
    private Rect _combatViewport;
    private SystemPlayerWeaponListHud2A _combatWeaponHud;
    private SystemPlayerThreatListHud2A _combatThreatHud;
    private SystemSelectedTargetInfoHud2A _combatInfoHud;
    private readonly Dictionary<string, float> _combatRanges = new();
    private readonly HashSet<string> _combatNear = new();
    private readonly HashSet<string> _combatSeen = new();
    private readonly List<SystemNpcRuntimeState> _combatCandidates = new();
    private readonly Vector3[] _combatCorners = new Vector3[4];
    private Vector2 _combatSortOrigin;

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

        ApplyCameraSizeForCurrentSystem();

        bool restoredZoom = _mapCameraController != null &&
            _mapCameraController.TryRestoreRememberedZoom();
        bool startFrameApplied = !restoredZoom && TryApplyNewGameStartFrame();

        if (!startFrameApplied)
        {
            Vector3 shipPosition =
                GetShipTargetPosition();

            Vector3 initialCameraPosition =
                new Vector3(
                    shipPosition.x,
                    shipPosition.y,
                    targetCamera.transform.position.z
                );

            /*
             * Корабль центрируется только настолько,
             * насколько позволяют заданные размеры карты.
             */
            MoveCameraTo(initialCameraPosition);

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

    private void OnDestroy()
    {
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

            switch (mode)
            {
                case SystemCameraMode2A.Combat:
                    UpdateCombatMode();
                    break;

                case SystemCameraMode2A.FollowShip:
                    UpdateFollowShip();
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

        mode =
            SystemCameraMode2A
                .CenteringOnTarget;

        _cameraVelocity =
            Vector3.zero;

        _zoomVelocity =
            0f;


        return true;
    }

    public void NotifyManualZoomStarted()
    {
        if (IsCombatMode) return;
        if (!_isSystemCameraActive)
            return;

        if (mode ==
            SystemCameraMode2A.ReturningToShip)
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

    private void CollectCombatTargets()
    {
        _combatRanges.Clear();
        if (!ResolveCombatServices()) return;
        var player = _gameSessionService.State.Player;
        var ship = player.PlayerShipState.GetActiveShip();
        if (ship?.EquippedWeaponIds == null || ship.CurrentHull <= 0) return;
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
        }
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
        _combatPlayerSprite = shipTarget != null ? shipTarget.GetComponentInChildren<SpriteRenderer>() : null;
        if (_combatPlayerSprite == null)
        {
            var playerView = FindFirstObjectByType<PlayerSystemMapShipView>();
            if (playerView != null) _combatPlayerSprite = playerView.GetComponentInChildren<SpriteRenderer>();
        }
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
        _combatRanges.Clear(); _combatNear.Clear(); _combatSeen.Clear(); _combatCandidates.Clear();
        _cameraVelocity = Vector3.zero; _zoomVelocity = 0f;
        _combatMoveVelocity = Vector3.zero; _combatZoomVelocity = 0f;
        _combatManualPanning = false; _combatPanUntil = 0f;
        if (targetCamera != null && _zoomBeforeCombat > 0f)
        {
            SetZoomImmediate(_zoomBeforeCombat);
            if (mode == SystemCameraMode2A.FreeLook) MoveCameraTo(_positionBeforeCombat);
        }
    }

    private float CombatHudEdge(RectTransform rect, bool top, float fallback)
    {
        if (rect == null || !rect.gameObject.activeInHierarchy) return fallback;
        rect.GetWorldCorners(_combatCorners);
        var canvas = rect.GetComponentInParent<Canvas>();
        var uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        float y = top ? float.PositiveInfinity : float.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            float screenY = RectTransformUtility.WorldToScreenPoint(uiCamera, _combatCorners[i]).y;
            y = top ? Mathf.Min(y, screenY) : Mathf.Max(y, screenY);
        }
        return Mathf.Clamp01((y - targetCamera.pixelRect.yMin) / Mathf.Max(1f, targetCamera.pixelRect.height));
    }

    private void CaptureCombatViewport()
    {
        var top = GameObject.Find("SafeAreaRoot_TopHud")?.transform.Find("PF_HudTopRoot") as RectTransform;
        var bottom = GameObject.Find("SafeAreaRoot_BottomHud")?.transform.Find("PF_SystemHudBottomRoot") as RectTransform;
        float upper = CombatHudEdge(top, true, .86f);
        float lower = CombatHudEdge(bottom, false, .14f);
        upper = Mathf.Min(upper, CombatHudEdge(_combatInfoHud?.CombatPanelRect, true, upper));
        lower = Mathf.Max(lower, CombatHudEdge(_combatWeaponHud?.CombatPanelRect, false, lower));
        lower = Mathf.Max(lower, CombatHudEdge(_combatThreatHud?.CombatPanelRect, false, lower));
        if (upper - lower < .25f) { lower = .15f; upper = .85f; }
        float padding = cameraConfig.CombatFramePadding;
        _combatViewport = Rect.MinMaxRect(padding, lower + padding, 1f - padding, upper - padding);
        // Deliberately fixed until leaving combat: expanded panels may occlude ships.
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
            if (pair.Value > 0f && Vector2.Distance(player, npc.CurrentPosition) > limit)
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
            if (_combatBinder != null && _combatBinder.TryGetView(npc.RuntimeNpcId, out var view))
            {
                var renderer = view.GetComponentInChildren<SpriteRenderer>();
                if (renderer != null)
                {
                    position = renderer.bounds.center;
                    radius = renderer.bounds.extents;
                }
                else position = view.transform.position;
            }
            Vector2 nextMin = min, nextMax = max;
            ExpandCombatBounds(ref nextMin, ref nextMax, position, radius);
            if (!capturedClosest)
            {
                closestMin = nextMin; closestMax = nextMax;
                capturedClosest = true;
            }
            if (CombatRequiredZoom(nextMin, nextMax) > maxZoom) continue;
            min = nextMin; max = nextMax;
            hasFittingEnemy = true;
        }
        // If a target is assigned but none fit the 10% player-size limit,
        // stay at the widest allowed combat frame instead of zooming into the player alone.
        // Bias toward the closest in-range candidate, if one exists.
        if (!hasFittingEnemy && capturedClosest)
        {
            min = closestMin; max = closestMax;
        }
        float required = hasFittingEnemy
            ? Mathf.Min(maxZoom, CombatRequiredZoom(min, max))
            : maxZoom;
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
        // Hard limit: never sacrifice the minimum player ship size for a distant enemy.
        targetCamera.orthographicSize = Mathf.Clamp(zoom, .01f, maxZoom);
        // Keep combat zoom automatic, but give manual pan priority over automatic centering.
        if (_combatManualPanning || Time.unscaledTime < _combatPanUntil)
        {
            _combatMoveVelocity = Vector3.zero;
            targetCamera.transform.position = ClampCameraPosition(targetCamera.transform.position);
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
        Vector2 dead = new Vector2(width * _combatViewport.width, height * _combatViewport.height) * cameraConfig.CombatDeadZone;
        if (fits && Mathf.Abs(center.x - actual.x) <= dead.x && Mathf.Abs(center.y - actual.y) <= dead.y)
        {
            desiredPosition = actual;
            _combatMoveVelocity = Vector3.zero;
        }
        Vector3 smooth = Vector3.SmoothDamp(actual, desiredPosition, ref _combatMoveVelocity,
            cameraConfig.CombatMoveSmoothTime, Mathf.Infinity, dt);
        // The player has priority even during the smooth camera transition.
        float xMin = player.x + playerRadius.x - (_combatViewport.xMax - .5f) * width;
        float xMax = player.x - playerRadius.x - (_combatViewport.xMin - .5f) * width;
        float yMin = player.y + playerRadius.y - (_combatViewport.yMax - .5f) * height;
        float yMax = player.y - playerRadius.y - (_combatViewport.yMin - .5f) * height;
        if (xMin <= xMax) smooth.x = Mathf.Clamp(smooth.x, xMin, xMax);
        if (yMin <= yMax) smooth.y = Mathf.Clamp(smooth.y, yMin, yMax);
        targetCamera.transform.position = smooth;
    }

    private void UpdateFollowShip()
    {
        Vector3 cameraPosition =
            targetCamera.transform.position;

        Vector3 shipPosition =
            GetShipTargetPosition();

        Vector3 desiredPosition =
            new Vector3(
                shipPosition.x,
                shipPosition.y,
                cameraPosition.z
            );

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

        Vector3 shipPosition =
            GetShipTargetPosition();

        Vector3 desiredPosition =
            new Vector3(
                shipPosition.x,
                shipPosition.y,
                cameraPosition.z
            );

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
            ExitCombatMode();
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
        ExitCombatMode();
        _mapCameraController?.FlushZoomPreference();
        ActivateSystemCameraSafely();
    }

    private void OnGalaxyEntered(
        GalaxyEnteredEvent evt
    )
    {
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
        ExitCombatMode();
        _mapCameraController?.FlushZoomPreference();
        _followedNpcId = null;
        _followedLootId = null;
        _isSystemCameraActive = false;
        mode = SystemCameraMode2A.FreeLook;

        _cameraVelocity = Vector3.zero;
        _zoomVelocity = 0f;
    }

    private void ApplyCameraSizeForCurrentSystem()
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

        SetZoomImmediate(
            _defaultOrthographicSizeForCurrentSystem
        );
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

        if (newGameConfig.StartSystem == null ||
            newGameConfig.StartSystem.Sun == null ||
            string.IsNullOrWhiteSpace(player.CurrentSystemId) ||
            player.CurrentSystemId != newGameConfig.StartSystem.Id)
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
                newGameConfig.StartSystem.Sun.LocalOffset.x,
                newGameConfig.StartSystem.Sun.LocalOffset.y,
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
}
