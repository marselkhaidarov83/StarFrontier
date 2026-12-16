using UnityEngine;
using UnityEngine.EventSystems;

public sealed class EnemySystemMapEntity : CustomMonoBehaviour, IPointerClickHandler
{
    [Header("Runtime Binding")]
    [SerializeField] private string runtimeEnemyId;

    [Header("View")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private string sortingLayerName = "SystemShipFX";
    [SerializeField] private int sortingOrder = 210;

    private SimpleEventBus _simpleEventBus;
    private ISystemEnemyService _enemyService;
    private IGameSessionService _gameSessionService;
    private IConfigService _configService;
    private EnemySystemMovementController _movementController;

    private bool _isBound;

    public string RuntimeEnemyId => runtimeEnemyId;
    public bool IsBound => _isBound;

    private void Awake()
    {
        _simpleEventBus = Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();
        _enemyService = Bootstrapper.Instance.ServiceRegistry.Get<ISystemEnemyService>();
        _gameSessionService = Bootstrapper.Instance.ServiceRegistry.Get<IGameSessionService>();
        Bootstrapper.Instance
            .ServiceRegistry
            .TryGet<IConfigService>(
                out _configService);

        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        _movementController = GetComponent<EnemySystemMovementController>();
    }

    private void Update()
    {
        double startedAt =
            Time.realtimeSinceStartupAsDouble;

        double tryGetEnemyMs = 0.0;
        double applyTransformMs = 0.0;

        bool enemyFound = false;
        bool enemyAlive = false;

        try
        {
            if (!_isBound ||
                _enemyService == null ||
                string.IsNullOrWhiteSpace(runtimeEnemyId))
            {
                return;
            }

            double phaseStartedAt =
                Time.realtimeSinceStartupAsDouble;

            enemyFound =
                _enemyService.TryGetEnemy(
                    runtimeEnemyId,
                    out SystemEnemyRuntimeState enemy);

            tryGetEnemyMs =
                (Time.realtimeSinceStartupAsDouble - phaseStartedAt) * 1000.0;

            if (!enemyFound)
                return;

            if (enemy == null || !enemy.IsAlive)
                return;

            enemyAlive = true;

            phaseStartedAt =
                Time.realtimeSinceStartupAsDouble;

            ApplyRuntimeTransform(enemy);

            applyTransformMs =
                (Time.realtimeSinceStartupAsDouble - phaseStartedAt) * 1000.0;
        }
        finally
        {
            double elapsedMs =
                (Time.realtimeSinceStartupAsDouble - startedAt) * 1000.0;

            string details =
                "Name=" + name +
                " | RuntimeEnemyId=" + runtimeEnemyId +
                " | IsBound=" + _isBound +
                " | EnemyFound=" + enemyFound +
                " | EnemyAlive=" + enemyAlive +
                " | TryGetEnemyMs=" + tryGetEnemyMs.ToString("F3") +
                " | ApplyTransformMs=" + applyTransformMs.ToString("F3");

            VisualUpdateAggregateLog.Record(
                "EnemySystemMapEntity.Update",
                elapsedMs,
                details);

            VisualUpdatePerfLog.LogIfSlow(
                "EnemySystemMapEntity.Update",
                startedAt,
                details);
        }
    }

    private void OnEnable()
    {
        if (_simpleEventBus == null)
            _simpleEventBus = Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();

        _simpleEventBus.Subscribe<SystemEnemyDestroyedEvent>(OnEnemyDestroyed);
    }

    private void OnDisable()
    {
        if (_simpleEventBus == null)
            return;

        _simpleEventBus.Unsubscribe<SystemEnemyDestroyedEvent>(OnEnemyDestroyed);
    }

    private void OnEnemyDestroyed(SystemEnemyDestroyedEvent eventData)
    {
        if (!_isBound)
            return;

        if (eventData.RuntimeEnemyId != runtimeEnemyId)
            return;

        DestroyView();
    }

    public void Bind(SystemEnemyRuntimeState runtimeEnemy)
    {
        if (runtimeEnemy == null)
        {
            AppLog.Error(DebugLogChannel.CombatPresentation,
                typeof(EnemySystemMapEntity),
                "Cannot bind null runtime enemy.");
            return;
        }

        runtimeEnemyId = runtimeEnemy.RuntimeEnemyId;
        _isBound = true;

        if (spriteRenderer != null)
        {
            if (runtimeEnemy.EnemyConfig != null)
            {
                spriteRenderer.sprite = runtimeEnemy.HullConfig?.Icon;

                if (_configService != null &&
                    _configService.GameVisualConfig != null)
                {
                    float worldSize =
                        _configService
                            .GameVisualConfig
                            .GetEnemyWorldSize(
                                runtimeEnemy.EnemyConfig, runtimeEnemy.InstalledHull);

                    if (worldSize > 0f)
                    {
                        SpriteRendererSizeUtility.SetWorldSize(
                            spriteRenderer,
                            worldSize);
                    }
                }
            }

            spriteRenderer.sortingLayerName = sortingLayerName;
            spriteRenderer.sortingOrder = sortingOrder;
            spriteRenderer.enabled = true;
        }

        ApplyRuntimeTransform(runtimeEnemy);
    }

    private void ApplyRuntimeTransform(SystemEnemyRuntimeState enemy)
    {
        if (enemy == null)
            return;

        Vector3 position = enemy.Position;
        position.z = transform.position.z;
        transform.position = position;

        if (spriteRenderer == null)
            return;

        Vector3 direction = enemy.FacingDirection;
        direction.z = 0f;

        if (direction.sqrMagnitude <= 0.0001f)
            return;

        float angle =
            Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        spriteRenderer.transform.localRotation =
            Quaternion.Euler(
                0f,
                0f,
                angle - 90f);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        _simpleEventBus?.Publish(
            new SystemObjectsPanelCloseRequestedEvent2A());

        if (!_isBound)
        {
            AppLog.Warning(DebugLogChannel.CombatPresentation,
                typeof(EnemySystemMapEntity),
                "Click ignored: enemy is not bound.");
            return;
        }

        if (!_enemyService.TryGetEnemy(runtimeEnemyId, out var enemy) || enemy == null || !enemy.IsAlive)
            return;

        var player = _gameSessionService?.State?.Player;
        if (!PlayerRadarRules.Detects(player, _configService, enemy.Position))
        {
            _simpleEventBus?.Publish(new SystemMapPointClickedEvent(SystemMapClickArea2.GetMapClickPosition(eventData)));
            if (PlayerRadarRules.Range(player, _configService) > 0f)
                _simpleEventBus?.Publish(new SystemSelectedTargetInfoPanelRequestedEvent2A(
                    runtimeEnemyId, SystemGameplayTargetType.Enemy, nameOnly: true));
            return;
        }

        _simpleEventBus?.Publish(
            new SystemSelectedTargetInfoPanelRequestedEvent2A(
                runtimeEnemyId,
                SystemGameplayTargetType.Enemy));

        if (Bootstrapper.Instance != null &&
            Bootstrapper.Instance.ServiceRegistry != null &&
            Bootstrapper.Instance.ServiceRegistry.TryGet<ISystemTravelService>(
                out ISystemTravelService travelService))
        {
            travelService.SetNpcDestination(runtimeEnemyId);
        }
    }

    public void ApplyDamage(int damage, bool fromPlayer)
    {
        if (!_isBound)
        {
            AppLog.Warning(DebugLogChannel.CombatPresentation,
                typeof(EnemySystemMapEntity),
                "Cannot apply damage: enemy view is not bound.");
            return;
        }

        _enemyService.ApplyDamage(runtimeEnemyId, damage, fromPlayer);
    }

    [ContextMenu("Debug Damage 10 By Player")]
    private void DebugDamageByPlayer()
    {
        ApplyDamage(10, true);
    }

    [ContextMenu("Debug Kill By Player")]
    private void DebugKillByPlayer()
    {
        ApplyDamage(9999, true);
        DestroyView();
    }

    [ContextMenu("Debug Kill By Ally")]
    private void DebugKillByAlly()
    {
        ApplyDamage(9999, false);
        DestroyView();
    }

    private void DestroyView()
    {
        if (gameObject != null)
            Destroy(gameObject);
    }
}
