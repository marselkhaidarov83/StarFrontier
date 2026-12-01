using System.Collections.Generic;
using UnityEngine;

public enum SystemCameraMode2A
{
    FollowShip,
    FreeLook,
    ReturningToShip,
    CenteringOnTarget,
    FollowNpc,
    FollowLoot,
    CombatDuel,
    CombatGroup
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

    private IPlayerAttackService _combatAttackService;
    private IPlayerCombatTargetService _combatPlayerTargetService;
    private SystemNpcViewBinder _combatNpcBinder;
    private SpriteRenderer _combatPlayerRenderer;
    private readonly HashSet<string> _combatVisibleNpcIds = new();
    private Quaternion _combatOriginalRotation;
    private float _combatOriginalZoom;
    private string _duelNpcId;
    private Vector2 _duelLastPlayerPosition, _duelLastNpcPosition;
    private bool _duelHasPreviousPositions, _duelPlayerAbove;
    private RectTransform _duelTopHud, _duelBottomHud;
    private readonly Vector3[] _duelHudCorners = new Vector3[4];
    private SystemPlayerWeaponListHud2A _duelWeaponHud;
    private SystemPlayerThreatListHud2A _duelThreatHud;
    private SystemSelectedTargetInfoHud2A _duelInfoHud;
    private bool _duelHudActive;
    private readonly Dictionary<Transform, Quaternion> _combatMapVisualRotations = new();
    private float _nextMapVisualRefresh;

    public bool IsCombatFraming => mode == SystemCameraMode2A.CombatDuel ||
                                  mode == SystemCameraMode2A.CombatGroup;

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
        StopCombatFraming();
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

    private void OnDisable()
    {
        StopCombatFraming();
    }

    private void OnDestroy()
    {
        StopCombatFraming();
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

                case SystemCameraMode2A.CombatDuel:
                case SystemCameraMode2A.CombatGroup:
                    UpdateCombatFraming();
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
        if (!_isSystemCameraActive)
            return;

        StopCombatFraming();
        mode = SystemCameraMode2A.FreeLook;
        _followedNpcId = null;
        _followedLootId = null;
        _cameraVelocity = Vector3.zero;
    }

    // Follow the selected ship without changing zoom or the player's movement target.
    public bool FocusOnNpc(string runtimeNpcId)
    {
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

        StopCombatFraming();
        mode = SystemCameraMode2A.FollowNpc;
        _cameraVelocity = Vector3.zero;
        _zoomVelocity = 0f;
        ResolveMapCameraController();
        UpdateFollowNpc();
        return true;
    }

    public bool FocusOnLoot(string lootId)
    {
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

        StopCombatFraming();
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

        StopCombatFraming();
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
        StopCombatFraming();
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
        if (!_isSystemCameraActive)
            return;

        if (IsCombatFraming)
        {
            StopCombatFraming();
            return;
        }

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

    public void MoveFreeLookByScreenDelta(
        Vector2 screenDelta
    )
    {
        if (!_isSystemCameraActive)
            return;

        if (targetCamera == null)
            return;

        EnterFreeLook();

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
        if (IsCombatFraming) return;

        if (!_isSystemCameraActive)
            return;

        if (targetCamera == null)
            return;

        MoveCameraTo(
            targetCamera.transform.position
        );
    }

    // Read the existing combat state; never command movement, targeting or attack from the camera.
    public static bool IsPlayerAttackerForCamera(SystemNpcRuntimeState npc, string systemId)
    {
        return npc != null && !string.IsNullOrEmpty(systemId) &&
            npc.IsAvailableForCombat() && npc.CurrentSystemId == systemId &&
            npc.IsHostileToPlayer && npc.IsFighting &&
            (npc.CombatState == SystemNpcCombatState.HasTarget ||
             npc.CombatState == SystemNpcCombatState.Attacking) &&
            string.IsNullOrEmpty(npc.CurrentTargetRuntimeNpcId) &&
            !StationAttackRules2A.IsAttack(npc.CurrentBehavior);
    }

    private bool ResolveCombatCameraContext(out string systemId)
    {
        systemId = _gameSessionService?.State?.Player?.CurrentSystemId;
        if (!_isInitialized || !_isSystemCameraActive || targetCamera == null ||
            !targetCamera.orthographic || string.IsNullOrEmpty(systemId)) return false;
        var registry = Bootstrapper.Instance?.ServiceRegistry;
        if (registry == null) return false;
        if (_npcRuntimeService == null) registry.TryGet(out _npcRuntimeService);
        if (_combatAttackService == null) registry.TryGet(out _combatAttackService);
        if (_combatPlayerTargetService == null) registry.TryGet(out _combatPlayerTargetService);
        if (_combatNpcBinder == null)
            _combatNpcBinder = FindFirstObjectByType<SystemNpcViewBinder>();
        return _npcRuntimeService != null && _combatNpcBinder != null &&
            _combatPlayerTargetService != null &&
            _combatPlayerTargetService.IsPlayerAvailableInSystem(systemId);
    }

    private bool TryGetDuelNpc(string npcId, string systemId, out SystemNpcRuntimeState npc)
    {
        npc = null;
        return !string.IsNullOrEmpty(npcId) &&
            _npcRuntimeService.TryGetNpc(npcId, out npc) && npc != null &&
            npc.IsAvailableForCombat() && npc.IsHostileToPlayer && npc.CurrentSystemId == systemId;
    }

    private SystemNpcRuntimeState ResolveDuelNpc(string systemId)
    {
        if (TryGetDuelNpc(_combatAttackService?.CurrentTargetNpcId, systemId, out var selected))
            return selected;
        if (TryGetDuelNpc(_duelNpcId, systemId, out var previous)) return previous;
        Vector2 player = GetShipTargetPosition();
        SystemNpcRuntimeState nearest = null;
        float best = float.PositiveInfinity;
        foreach (var npc in _npcRuntimeService.Npcs)
        {
            if (!IsPlayerAttackerForCamera(npc, systemId)) continue;
            float distance = ((Vector2)npc.CurrentPosition - player).sqrMagnitude;
            if (distance < best) { best = distance; nearest = npc; }
        }
        return nearest;
    }

    public bool CanUseCombatCamera(bool duel)
    {
        if (!ResolveCombatCameraContext(out string systemId)) return false;
        if (duel) return ResolveDuelNpc(systemId) != null;
        foreach (var npc in _npcRuntimeService.Npcs)
            if (IsPlayerAttackerForCamera(npc, systemId)) return true;
        return false;
    }

    public bool ToggleCombatCamera(bool duel)
    {
        var requested = duel ? SystemCameraMode2A.CombatDuel : SystemCameraMode2A.CombatGroup;
        if (mode == requested) { ReturnToShip(); return true; }
        if (!CanUseCombatCamera(duel)) return false;
        if (!IsCombatFraming)
        {
            ResolveMapCameraController();
            _combatOriginalRotation = targetCamera.transform.rotation;
            float ordinaryZoom = _mapCameraController != null ? _mapCameraController.TargetZoom : 0f;
            _combatOriginalZoom = ordinaryZoom > 0f ? ordinaryZoom : targetCamera.orthographicSize;
        }
        _duelNpcId = null;
        _duelHasPreviousPositions = false;
        _duelPlayerAbove = false;
        _followedNpcId = _followedLootId = null;
        _cameraVelocity = Vector3.zero;
        _zoomVelocity = 0f;
        mode = requested;
        SetDuelHud(duel);
        if (!duel) RestoreCombatMapVisuals();
        UpdateCombatFraming();
        return IsCombatFraming;
    }

    private void StopCombatFraming()
    {
        if (!IsCombatFraming) return;
        mode = SystemCameraMode2A.FollowShip;
        SetDuelHud(false);
        RestoreCombatMapVisuals();
        if (_combatNpcBinder != null) _combatNpcBinder.ApplyCombatCameraPresentation(null, 0f);
        _combatVisibleNpcIds.Clear();
        _duelNpcId = null;
        _duelHasPreviousPositions = false;
        _cameraVelocity = Vector3.zero;
        _zoomVelocity = 0f;
        if (targetCamera != null && _combatOriginalZoom > 0f)
        {
            targetCamera.transform.rotation = _combatOriginalRotation;
            SetZoomImmediate(_combatOriginalZoom);
        }
        _combatOriginalZoom = 0f;
    }

    public static bool ResolveDuelPlayerAbove(Vector2 playerMinusEnemy, Vector2 playerVelocity,
        Vector2 enemyVelocity, bool enemyRetreating, bool previous)
    {
        if (enemyRetreating) return false;
        if (playerMinusEnemy.sqrMagnitude < 0.0001f) return previous;
        Vector2 axis = playerMinusEnemy.normalized;
        float playerAway = Vector2.Dot(playerVelocity, axis);
        float enemyAway = Vector2.Dot(enemyVelocity, -axis);
        const float epsilon = .05f;
        if (playerAway > epsilon && playerAway > enemyAway + epsilon) return true;
        if (enemyAway > epsilon && enemyAway > playerAway + epsilon) return false;
        if (playerAway < -epsilon && enemyAway >= -epsilon) return false;
        if (enemyAway < -epsilon && playerAway >= -epsilon) return true;
        return previous;
    }

    private void UpdateDuelRotation(SystemNpcRuntimeState npc, Vector2 player, Vector2 enemy)
    {
        if (_duelNpcId != npc.RuntimeNpcId)
        {
            _duelNpcId = npc.RuntimeNpcId;
            _duelHasPreviousPositions = false;
        }
        float dt = Mathf.Max(Time.unscaledDeltaTime, .0001f);
        Vector2 pv = Vector2.zero, ev = Vector2.zero;
        if (_duelHasPreviousPositions)
        {
            pv = (player - _duelLastPlayerPosition) / dt;
            ev = (enemy - _duelLastNpcPosition) / dt;
        }
        else
        {
            if (_systemTravelService?.State != null && _systemTravelService.State.HasDestination)
                pv = ((Vector2)_systemTravelService.GetCurrentDestinationPosition() - player).normalized;
            ev = (Vector2)npc.TickMovementDirection;
        }
        _duelLastPlayerPosition = player;
        _duelLastNpcPosition = enemy;
        _duelHasPreviousPositions = true;

        Vector2 axis = player - enemy;
        _duelPlayerAbove = ResolveDuelPlayerAbove(axis, pv, ev,
            npc.CombatState == SystemNpcCombatState.Retreating, _duelPlayerAbove);
        if (axis.sqrMagnitude < .0001f) return;
        Vector3 screenUp = _duelPlayerAbove ? (Vector3)axis : (Vector3)(-axis);
        float roll = Vector3.SignedAngle(_combatOriginalRotation * Vector3.up, screenUp, Vector3.forward);
        Quaternion desired = Quaternion.AngleAxis(roll, Vector3.forward) * _combatOriginalRotation;
        targetCamera.transform.rotation = Quaternion.RotateTowards(targetCamera.transform.rotation, desired, 540f * dt);
    }

    private Vector2 GetCombatNpcPosition(SystemNpcRuntimeState npc, out float radius)
    {
        radius = 4f;
        if (_combatNpcBinder.TryGetView(npc.RuntimeNpcId, out var view))
        {
            radius = Mathf.Max(radius, view.WorldSize * .5f);
            return view.transform.position;
        }
        return npc.CurrentPosition;
    }

    private static void ExpandCombatBounds(Vector2 position, float radius, Vector2 right, Vector2 up,
        ref Vector2 minimum, ref Vector2 maximum)
    {
        Vector2 projected = new Vector2(Vector2.Dot(position, right), Vector2.Dot(position, up));
        Vector2 padding = Vector2.one * Mathf.Max(1f, radius);
        minimum = Vector2.Min(minimum, projected - padding);
        maximum = Vector2.Max(maximum, projected + padding);
    }

    private void UpdateCombatFraming()
    {
        if (!ResolveCombatCameraContext(out string systemId)) { ReturnToShip(); return; }
        Vector2 player = GetShipTargetPosition();
        _combatVisibleNpcIds.Clear();
        if (mode == SystemCameraMode2A.CombatDuel)
        {
            var npc = ResolveDuelNpc(systemId);
            if (npc == null) { ReturnToShip(); return; }
            // Assign all weapons, without issuing a new movement command.
            // Idempotent: no events or state changes when all slots are already assigned.
            if (_combatAttackService is PlayerAttackService attack)
                attack.AssignAllWeaponsForDuel(npc.RuntimeNpcId);
            UpdateDuelRotation(npc, player, GetCombatNpcPosition(npc, out _));
            _combatVisibleNpcIds.Add(npc.RuntimeNpcId);
        }
        else
        {
            targetCamera.transform.rotation = Quaternion.RotateTowards(targetCamera.transform.rotation,
                _combatOriginalRotation, 540f * Mathf.Max(Time.unscaledDeltaTime, .0001f));
            foreach (var npc in _npcRuntimeService.Npcs)
                if (IsPlayerAttackerForCamera(npc, systemId)) _combatVisibleNpcIds.Add(npc.RuntimeNpcId);
            if (_combatVisibleNpcIds.Count == 0) { ReturnToShip(); return; }
        }

        Vector2 right = ((Vector2)targetCamera.transform.right).normalized;
        Vector2 up = ((Vector2)targetCamera.transform.up).normalized;
        Vector2 minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        float playerRadius = 4f;
        if (shipTarget != null)
        {
            if (_combatPlayerRenderer == null)
                _combatPlayerRenderer = shipTarget.GetComponentInChildren<SpriteRenderer>();
            if (_combatPlayerRenderer != null)
                playerRadius = Mathf.Max(playerRadius, _combatPlayerRenderer.bounds.extents.magnitude);
        }
        ExpandCombatBounds(player, playerRadius, right, up, ref minimum, ref maximum);
        foreach (string npcId in _combatVisibleNpcIds)
        {
            if (!_npcRuntimeService.TryGetNpc(npcId, out var npc) || npc == null) continue;
            Vector2 position = GetCombatNpcPosition(npc, out float radius);
            ExpandCombatBounds(position, radius, right, up, ref minimum, ref maximum);
        }
        Vector2 middle = (minimum + maximum) * .5f;
        Vector2 half = (maximum - minimum) * .5f;
        bool duel = mode == SystemCameraMode2A.CombatDuel;
        float lower = .21f, upper = .79f;
        if (duel) ResolveDuelViewport(out lower, out upper);
        float required = Mathf.Max(half.y / Mathf.Max(.1f, upper - lower),
            half.x / (.82f * Mathf.Max(.01f, targetCamera.aspect)));
        if (!duel)
        {
            // Preserve the established group-camera framing.
            required = Mathf.Max(half.y / .58f, half.x / (.68f * Mathf.Max(.01f, targetCamera.aspect)));
            required = Mathf.Max(required, cameraConfig != null ? cameraConfig.MinOrthographicSize : 1f);
        }
        else required = Mathf.Max(.01f, required);
        // Temporary framing may exceed ordinary map clamp. Do not write manual zoom preference.
        // In duel mode the bounds fill the actual visible height between the HUDs.
        // Set the fit immediately, so no distant/undersized frame is retained.
        targetCamera.orthographicSize = duel || required >= targetCamera.orthographicSize ? required :
            Mathf.Lerp(targetCamera.orthographicSize, required, 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
        float viewportCenter = (lower + upper) * .5f;
        Vector2 center = right * middle.x + up * (middle.y -
            (viewportCenter - .5f) * 2f * targetCamera.orthographicSize);
        targetCamera.transform.position = new Vector3(center.x, center.y, targetCamera.transform.position.z);
        float roll = Vector3.SignedAngle(_combatOriginalRotation * Vector3.up, targetCamera.transform.up, Vector3.forward);
        _combatNpcBinder.ApplyCombatCameraPresentation(_combatVisibleNpcIds, roll);
        if (duel) ApplyCombatMapVisualRoll(roll);
    }

    private void SetDuelHud(bool active)
    {
        if (_duelHudActive == active) return;
        _duelHudActive = active;
        if (active)
        {
            _duelWeaponHud = FindFirstObjectByType<SystemPlayerWeaponListHud2A>(FindObjectsInactive.Include);
            _duelThreatHud = FindFirstObjectByType<SystemPlayerThreatListHud2A>(FindObjectsInactive.Include);
            _duelInfoHud = FindFirstObjectByType<SystemSelectedTargetInfoHud2A>(FindObjectsInactive.Include);
            _duelTopHud = GameObject.Find("SafeAreaRoot_TopHud")?.transform.Find("PF_HudTopRoot") as RectTransform;
            _duelBottomHud = GameObject.Find("SafeAreaRoot_BottomHud")?.transform.Find("PF_SystemHudBottomRoot") as RectTransform;
        }
        if (_duelWeaponHud != null) _duelWeaponHud.SetDuelCollapsed(active);
        if (_duelThreatHud != null) _duelThreatHud.SetDuelCollapsed(active);
        if (_duelInfoHud != null) _duelInfoHud.SetDuelInfoSuppressed(active);
        if (active) Canvas.ForceUpdateCanvases();
        else
        {
            _duelWeaponHud = null; _duelThreatHud = null; _duelInfoHud = null;
            _duelTopHud = null; _duelBottomHud = null;
        }
    }

    private float GetHudEdgeViewport(RectTransform rect, bool upperHud, float fallback)
    {
        if (rect == null || targetCamera == null) return fallback;
        rect.GetWorldCorners(_duelHudCorners);
        var canvas = rect.GetComponentInParent<Canvas>();
        Camera uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera : null;
        float edge = upperHud ? float.PositiveInfinity : float.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            float y = RectTransformUtility.WorldToScreenPoint(uiCamera, _duelHudCorners[i]).y;
            edge = upperHud ? Mathf.Min(edge, y) : Mathf.Max(edge, y);
        }
        Rect pixels = targetCamera.pixelRect;
        if (pixels.height <= 0f) return fallback;
        return Mathf.Clamp01((edge - pixels.yMin) / pixels.height);
    }

    private void ResolveDuelViewport(out float lower, out float upper)
    {
        // Leave a narrow gutter for the ship silhouette and its combat indicators.
        const float gap = .015f;
        lower = GetHudEdgeViewport(_duelBottomHud, false, .13f) + gap;
        upper = GetHudEdgeViewport(_duelTopHud, true, .87f) - gap;
        if (upper - lower < .25f) { lower = .15f; upper = .85f; }
    }

    private void RememberCombatMapVisual(Transform visual)
    {
        if (visual != null && !_combatMapVisualRotations.ContainsKey(visual))
            _combatMapVisualRotations.Add(visual, visual.rotation);
    }

    private void ApplyCombatMapVisualRoll(float roll)
    {
        if (Time.unscaledTime >= _nextMapVisualRefresh || _combatMapVisualRotations.Count == 0)
        {
            _nextMapVisualRefresh = Time.unscaledTime + .5f;
            foreach (var planet in FindObjectsByType<PlanetNodeView2>(FindObjectsSortMode.None))
                RememberCombatMapVisual(planet.CombatCameraVisual);
            foreach (var station in FindObjectsByType<StationNodeView2A>(FindObjectsSortMode.None))
                RememberCombatMapVisual(station.transform);
            foreach (var exit in FindObjectsByType<SystemExitNodeView2A>(FindObjectsSortMode.None))
                RememberCombatMapVisual(exit.transform);
        }
        Quaternion delta = Quaternion.AngleAxis(roll, Vector3.forward);
        foreach (var pair in _combatMapVisualRotations)
            if (pair.Key != null) pair.Key.rotation = delta * pair.Value;
    }

    private void RestoreCombatMapVisuals()
    {
        foreach (var pair in _combatMapVisualRotations)
            if (pair.Key != null) pair.Key.rotation = pair.Value;
        _combatMapVisualRotations.Clear();
        _nextMapVisualRefresh = 0f;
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
            StopCombatFraming();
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
        _mapCameraController?.FlushZoomPreference();
        ActivateSystemCameraSafely();
    }

    private void OnGalaxyEntered(
        GalaxyEnteredEvent evt
    )
    {
        StopCombatFraming();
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
        StopCombatFraming();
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
