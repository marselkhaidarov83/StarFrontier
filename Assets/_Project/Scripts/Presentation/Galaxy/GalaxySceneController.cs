using UnityEngine;

/// <summary>
/// Инициализирует карту галактики и синхронизирует
/// её выбор с назначением на системной карте.
/// </summary>
public class GalaxySceneController : CustomMonoBehaviour
{
    [Header("Screen Controllers")]
    [SerializeField]
    private MetaHudController metaHudController;

    [SerializeField]
    private GalaxyMapSystemBuilder galaxyMapSystemBuilder;

    [SerializeField]
    private GalaxyMapSectorBuilder galaxyMapSectorBuilder;

    [SerializeField]
    private GalaxyMapRoutesBuilder2A
        galaxyMapRoutesBuilder2A;

    [SerializeField]
    private GalaxyMapBackgroundClickHandler
        galaxyMapBackgroundClickHandler;

    [SerializeField]
    private GalaxySystemInfoPanel2A
        galaxySystemInfoPanel2A;

    [Header("Screen Roots")]
    [SerializeField]
    private GameObject galaxyMapScreenRoot2;

    private SimpleEventBus eventBus;
    private bool isInitialized;
    private bool isSubscribed;
    private StartingPathService _path;
    private Canvas _tutorialCanvas;
    private RectTransform _tutorialSystemTarget;
    private TutorialTargetArrow2A _tutorialSystemHint;
    private StarSystemNodeView2A _tutorialSystemNode;

    private void Start()
    {
        Initialize();
    }

    private void OnDestroy()
    {
        UnsubscribeFromEvents();
    }

    private void Initialize()
    {
        if (isInitialized)
            return;

        if (Bootstrapper.Instance == null)
        {
            AppLog.Error(DebugLogChannel.GalaxyMap,
                typeof(GalaxySceneController),
                "Bootstrapper.Instance is null.");

            return;
        }

        if (Bootstrapper.Instance.ServiceRegistry == null)
        {
            AppLog.Error(DebugLogChannel.GalaxyMap,
                typeof(GalaxySceneController),
                "ServiceRegistry is null.");

            return;
        }

        eventBus =
            Bootstrapper.Instance.ServiceRegistry
                .Get<SimpleEventBus>();

        /*
         * Сначала запускаем все элементы карты.
         */
        metaHudController?.Initialize();
        galaxyMapSectorBuilder?.Initialize();
        galaxyMapSystemBuilder?.Initialize();
        galaxyMapRoutesBuilder2A?.Initialize();
        galaxyMapBackgroundClickHandler?.Initialize();

        /*
         * Панель должна подписаться на
         * GalaxyMapSystemSelectedEvent раньше,
         * чем будет восстановлен выбор.
         */
        galaxySystemInfoPanel2A?.Initialize();

        Bootstrapper.Instance.ServiceRegistry.TryGet(out _path);
        _tutorialCanvas = galaxyMapScreenRoot2?.GetComponentInParent<Canvas>(true)?.rootCanvas ??
            FindFirstObjectByType<Canvas>();
        if (_tutorialCanvas != null)
        {
            StartingPathStoryView.Create(_tutorialCanvas.gameObject, _path, null, null);
            PlayerRecoveryView.Create(_tutorialCanvas.gameObject, fromGalaxy: true);
        }

        SubscribeToEvents();

        isInitialized = true;

        /*
         * Покрывает первый запуск, если GalaxyEnteredEvent
         * был опубликован раньше Start этого компонента.
         */
        RefreshGalaxySelection();

        LogCustom(
            "All galaxy systems initialized."
        );
    }

    private void SubscribeToEvents()
    {
        if (isSubscribed)
            return;

        if (eventBus == null)
            return;

        eventBus.Subscribe<GalaxyEnteredEvent>(
            OnGalaxyEntered
        );
        eventBus.Subscribe<SectorUnlockedEvent>(OnSectorUnlocked);
        eventBus.Subscribe<SectorLockedEvent>(OnSectorLocked);

        isSubscribed = true;
    }

    private void UnsubscribeFromEvents()
    {
        if (!isSubscribed)
            return;

        if (eventBus == null)
            return;

        eventBus.Unsubscribe<GalaxyEnteredEvent>(
            OnGalaxyEntered
        );
        eventBus.Unsubscribe<SectorUnlockedEvent>(OnSectorUnlocked);
        eventBus.Unsubscribe<SectorLockedEvent>(OnSectorLocked);

        isSubscribed = false;
    }

    private void OnGalaxyEntered(
        GalaxyEnteredEvent eventData
    )
    {
        RefreshGalaxySelection();
    }

    private void OnSectorUnlocked(SectorUnlockedEvent evt) => galaxyMapSectorBuilder?.Rebuild();
    private void OnSectorLocked(SectorLockedEvent evt) => galaxyMapSectorBuilder?.Rebuild();

    private void RefreshGalaxySelection()
    {
        /*
         * Сначала очищаем старый визуальный выбор.
         * Это важно, если до этого была выбрана планета,
         * свободная точка или другое системное назначение.
         */
        galaxySystemInfoPanel2A?.Hide();
        galaxyMapSystemBuilder?.ClearSelectedSystem();
        galaxyMapSystemBuilder?.Refresh();

        bool restored = galaxyMapSystemBuilder != null &&
            ((_path != null && galaxyMapSystemBuilder.RestoreTutorialTradeSelection(_path)) ||
                galaxyMapSystemBuilder.RestoreSelectionFromSystemTravel());

        LogCustom(
            "[GalaxySceneController] " +
            "Galaxy destination restored = " +
            restored
        );
    }

    private void LateUpdate()
    {
        string targetId = _path?.GuidedGalaxySystemId;
        bool show = !string.IsNullOrEmpty(targetId) && galaxySystemInfoPanel2A?.SelectedSystemId != targetId;
        if (show && _tutorialSystemNode == null)
            _tutorialSystemNode = galaxyMapSystemBuilder?.FindTutorialSystem(targetId);
        var camera = Camera.main;
        if (!show || _tutorialSystemNode == null || _tutorialCanvas == null || camera == null)
        {
            _tutorialSystemHint?.PointToRect(null, null, null, null, Vector2.zero);
            return;
        }

        var layer = (RectTransform)_tutorialCanvas.transform;
        if (_tutorialSystemTarget == null)
        {
            _tutorialSystemTarget = ResearchPanelUi2A.Rect(layer, "TutorialTradeSystemTarget");
            _tutorialSystemTarget.sizeDelta = new Vector2(90f, 90f);
            _tutorialSystemHint = new TutorialTargetArrow2A(layer, layer.GetComponentInChildren<TMPro.TMP_Text>(true));
        }

        Vector3 screenPoint = camera.WorldToScreenPoint(_tutorialSystemNode.transform.position);
        Camera canvasCamera = _tutorialCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _tutorialCanvas.worldCamera;
        if (screenPoint.z <= 0f || !RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screenPoint, canvasCamera, out var point) ||
            !layer.rect.Contains(point))
        {
            _tutorialSystemHint.PointToRect(null, null, null, null, Vector2.zero);
            return;
        }

        _tutorialSystemTarget.localPosition = point;
        _tutorialSystemHint.PointToRect(_tutorialSystemTarget, layer, layer, "Выберите систему", Vector2.down);
        _tutorialSystemHint.RefreshPosition();
    }
}
