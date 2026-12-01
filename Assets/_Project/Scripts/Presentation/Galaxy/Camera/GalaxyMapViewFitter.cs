using System.Collections;
using TMPro;
using UnityEngine;

[DefaultExecutionOrder(100)]
public sealed class GalaxyMapViewFitter : MonoBehaviour
{
    [Header("Камера")]
    [SerializeField] private Camera mapCamera;

    [Header("Содержимое карты")]
    [SerializeField] private Transform[] contentRoots;

    [Header("Интерфейс")]
    [SerializeField] private RectTransform topHudRoot;
    [SerializeField] private RectTransform bottomHudRoot;

    [Header("Фон")]
    [SerializeField] private SpriteRenderer mapBackground;

    [Header("Запасные границы карты")]
    [SerializeField] private Vector2 fallbackContentCenter =
        new Vector2(0f, -0.25f);

    [SerializeField] private Vector2 fallbackContentSize =
        new Vector2(10.8f, 15.7f);

    [Header("Отступ вокруг содержимого")]
    [SerializeField] private float contentPadding = 0.3f;

    [Header("Безопасная область")]
    [SerializeField] private bool useSafeArea = true;

    [Header("Автоматическое обновление")]
    [SerializeField] private bool fitOnEnable = true;
    [SerializeField] private bool recalculateOnResolutionChange = true;

    private Coroutine _fitCoroutine;
    private int _lastScreenWidth;
    private int _lastScreenHeight;
    private int _lastReviewedLayoutProfile;
    private int _lastPanoramaProfile;
    private Rect _lastSafeArea;
    private Rect _lastUsableArea;
    private float _lastCameraAspect;

    public float FitOrthographicSize { get; private set; }
    public Bounds ContentBounds { get; private set; }

    private void Awake()
    {
        if (mapCamera == null)
            mapCamera = GetComponent<Camera>();
    }

    private void OnEnable()
    {
        if (fitOnEnable)
            RequestFit();
    }

    private void LateUpdate()
    {
        if (!recalculateOnResolutionChange || mapCamera == null)
            return;

        Rect safeArea = GalaxyMapScreenMetrics2A.SafeArea;
        int layoutProfile = SystemHudSafeAreaAdapter2A.GetReviewedLayoutProfile(safeArea, GalaxyMapScreenMetrics2A.Width, GalaxyMapScreenMetrics2A.Height);
        int panoramaProfile = GalaxySectorVisualFitter2A.GetPanoramaProfile(safeArea, GalaxyMapScreenMetrics2A.Width, GalaxyMapScreenMetrics2A.Height);
        if (_lastScreenWidth == GalaxyMapScreenMetrics2A.Width &&
            _lastScreenHeight == GalaxyMapScreenMetrics2A.Height && _lastReviewedLayoutProfile == layoutProfile &&
            _lastPanoramaProfile == panoramaProfile && _lastSafeArea == safeArea &&
            Mathf.Abs(_lastCameraAspect - mapCamera.aspect) < 0.0001f &&
            (panoramaProfile == 0 || Approximately(_lastUsableArea, CalculateUsableScreenRect())))
        {
            return;
        }

        RequestFit();
    }

    public void RequestFit()
    {
        if (!isActiveAndEnabled)
            return;

        if (_fitCoroutine != null)
            StopCoroutine(_fitCoroutine);

        _fitCoroutine = StartCoroutine(FitAtEndOfFrame());
    }

    private IEnumerator FitAtEndOfFrame()
    {
        // Ждём, пока создадутся системы, сектора, маршруты
        // и TextMeshPro построит геометрию текстов.
        yield return new WaitForEndOfFrame();

        int previousLayoutProfile = _lastReviewedLayoutProfile;
        int previousPanoramaProfile = _lastPanoramaProfile;
        FitNow();
        // Full-screen profiles (including SF01/02/09/11/12/13) may all
        // return zero from the HUD-specific matcher. Refit their artwork too.
        if (previousLayoutProfile != _lastReviewedLayoutProfile ||
            previousPanoramaProfile != 0 || _lastPanoramaProfile != 0)
            GetComponent<GalaxySectorVisualFitter2A>()?.FitNow();

        _fitCoroutine = null;
    }

    public float FitNow()
    {
        if (mapCamera == null)
        {
            AppLog.Error(DebugLogChannel.GalaxyMap,
                typeof(GalaxyMapViewFitter),
                "Камера не назначена.");

            return 0f;
        }

        if (!mapCamera.orthographic)
        {
            AppLog.Error(DebugLogChannel.GalaxyMap,
                typeof(GalaxyMapViewFitter),
                "Камера должна быть ортографической.");

            return 0f;
        }

        // Fit against the legacy content envelope, never recursively fit against
        // the previously projected SF07 nodes or curved routes.
        GetComponent<GalaxyMapSystemBuilder>()?.RestoreLegacyMapLayout();
        Canvas.ForceUpdateCanvases();
        ForceTextMeshUpdate();

        ContentBounds = CalculateContentBounds();

        Rect usableScreenRect = CalculateUsableScreenRect();

        float usableWidthFraction =
            usableScreenRect.width / GalaxyMapScreenMetrics2A.Width;

        float usableHeightFraction =
            usableScreenRect.height / GalaxyMapScreenMetrics2A.Height;

        usableWidthFraction = Mathf.Clamp01(usableWidthFraction);
        usableHeightFraction = Mathf.Clamp01(usableHeightFraction);

        if (usableWidthFraction <= 0f ||
            usableHeightFraction <= 0f)
        {
            AppLog.Error(DebugLogChannel.GalaxyMap,
                typeof(GalaxyMapViewFitter),
                "Некорректная рабочая область экрана.");

            return 0f;
        }

        float requiredWidth =
            ContentBounds.size.x + contentPadding * 2f;

        float requiredHeight =
            ContentBounds.size.y + contentPadding * 2f;

        float sizeRequiredByWidth =
            requiredWidth /
            (2f * mapCamera.aspect * usableWidthFraction);

        float sizeRequiredByHeight =
            requiredHeight /
            (2f * usableHeightFraction);

        FitOrthographicSize = Mathf.Max(
            sizeRequiredByWidth,
            sizeRequiredByHeight
        );

        mapCamera.orthographicSize = FitOrthographicSize;

        PositionCameraForUsableArea(usableScreenRect);
        // The camera controller previously clamped this fitted center to zero,
        // invalidating the artwork projection after a profile change.
        var controller = mapCamera.GetComponent<MapCameraController2A>();
        if (controller != null)
        {
            bool panorama = GalaxySectorVisualFitter2A.GetPanoramaProfile(
                GalaxyMapScreenMetrics2A.SafeArea, GalaxyMapScreenMetrics2A.Width,
                GalaxyMapScreenMetrics2A.Height) != 0;
            controller.SetGalaxyOverviewFit(FitOrthographicSize, mapCamera.transform.position, panorama);
        }
        FitBackgroundToCamera();
        _lastUsableArea = usableScreenRect;
        _lastCameraAspect = mapCamera.aspect;

        _lastScreenWidth = GalaxyMapScreenMetrics2A.Width;
        _lastScreenHeight = GalaxyMapScreenMetrics2A.Height;
        _lastSafeArea = GalaxyMapScreenMetrics2A.SafeArea;
        _lastReviewedLayoutProfile = SystemHudSafeAreaAdapter2A.GetReviewedLayoutProfile(_lastSafeArea, GalaxyMapScreenMetrics2A.Width, GalaxyMapScreenMetrics2A.Height);
        _lastPanoramaProfile = GalaxySectorVisualFitter2A.GetPanoramaProfile(_lastSafeArea, GalaxyMapScreenMetrics2A.Width, GalaxyMapScreenMetrics2A.Height);

        return FitOrthographicSize;
    }

    private bool IsSf07Layout() => GalaxySectorVisualFitter2A.GetPanoramaProfile(
        GalaxyMapScreenMetrics2A.SafeArea, GalaxyMapScreenMetrics2A.Width,
        GalaxyMapScreenMetrics2A.Height) == 7;

    private Bounds CalculateContentBounds()
    {
        bool sf07 = IsSf07Layout();
        Bounds result = new Bounds(
            new Vector3(
                fallbackContentCenter.x,
                fallbackContentCenter.y,
                0f
            ),
            new Vector3(
                fallbackContentSize.x,
                fallbackContentSize.y,
                0.1f
            )
        );

        if (contentRoots == null)
            return result;

        foreach (Transform contentRoot in contentRoots)
        {
            if (contentRoot == null)
                continue;

            Renderer[] renderers =
                contentRoot.GetComponentsInChildren<Renderer>(true);

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null)
                    continue;

                if (mapBackground != null &&
                    renderer == mapBackground)
                {
                    continue;
                }

                if (sf07 && renderer.TryGetComponent<TMP_Text>(out var label) &&
                    string.IsNullOrWhiteSpace(label.text)) continue;
                Bounds rendererBounds = renderer.bounds;

                if (rendererBounds.size.sqrMagnitude <= 0.0001f)
                    continue;

                result.Encapsulate(rendererBounds);
            }
        }

        return result;
    }

    private void ForceTextMeshUpdate()
    {
        bool sf07 = IsSf07Layout();
        if (contentRoots == null)
            return;

        foreach (Transform contentRoot in contentRoots)
        {
            if (contentRoot == null)
                continue;

            TMP_Text[] texts =
                contentRoot.GetComponentsInChildren<TMP_Text>(true);

            foreach (TMP_Text text in texts)
            {
                if (text == null || (sf07 && string.IsNullOrWhiteSpace(text.text)))
                    continue;

                text.ForceMeshUpdate(
                    ignoreActiveState: true,
                    forceTextReparsing: true
                );
            }
        }
    }

    public Rect GetUsableScreenRectForSectorArtwork() => CalculateUsableScreenRect();

    // Reference the actual bottom HUD text, not its raw Inspector font size:
    // world TMP and UI TMP use different units and CanvasScaler changes pixels.
    internal TMP_Text GetSf07HudFontReference()
    {
        if (bottomHudRoot == null) return null;
        foreach (var label in bottomHudRoot.GetComponentsInChildren<TMP_Text>(true))
            if (label.name == "PlanetsText") return label;
        return null;
    }

    internal float GetSf07HudFontPixels()
    {
        var label = GetSf07HudFontReference();
        if (label == null) return 0f;
        Canvas canvas = label.GetComponentInParent<Canvas>();
        RectTransform root = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;
        if (root == null || root.rect.height <= 0f) return 0f;
        label.ForceMeshUpdate(true, false);
        float units = root.InverseTransformVector(label.transform.TransformVector(Vector3.up)).magnitude;
        return label.fontSize * units * GalaxyMapScreenMetrics2A.Height / root.rect.height;
    }

    private static bool Approximately(Rect a, Rect b) =>
        Mathf.Abs(a.xMin-b.xMin)<0.25f && Mathf.Abs(a.xMax-b.xMax)<0.25f &&
        Mathf.Abs(a.yMin-b.yMin)<0.25f && Mathf.Abs(a.yMax-b.yMax)<0.25f;

    // Reserve the HUD content rectangles for titles, but let the two outer
    // artwork bands extend behind the decorative, partly transparent frames.
    // No extra gap or overlap is introduced at the nine internal seams.
    internal Rect GetPanoramaArtworkRect(Rect content)
    {
        Rect result = content;
        if (topHudRoot != null && topHudRoot.gameObject.activeInHierarchy)
        {
            GetScreenVerticalBounds(topHudRoot, out float bottom, out float top);
            result.yMax = Mathf.Min(GalaxyMapScreenMetrics2A.Height,
                Mathf.Max(result.yMax, bottom + (top-bottom)*0.20f));
        }
        if (bottomHudRoot != null && bottomHudRoot.gameObject.activeInHierarchy)
        {
            GetScreenVerticalBounds(bottomHudRoot, out float bottom, out float top);
            result.yMin = Mathf.Max(0f, Mathf.Min(result.yMin, top - (top-bottom)*0.20f));
        }
        return result;
    }

    private Rect CalculateUsableScreenRect()
    {
        Rect result = useSafeArea
            ? GalaxyMapScreenMetrics2A.SafeArea
            : new Rect(0f, 0f, GalaxyMapScreenMetrics2A.Width, GalaxyMapScreenMetrics2A.Height);

        if (topHudRoot != null && topHudRoot.gameObject.activeInHierarchy)
        {
            GetScreenVerticalBounds(
                topHudRoot,
                out float topHudBottom,
                out _
            );

            result.yMax = Mathf.Min(
                result.yMax,
                topHudBottom
            );
        }

        if (bottomHudRoot != null && bottomHudRoot.gameObject.activeInHierarchy)
        {
            GetScreenVerticalBounds(
                bottomHudRoot,
                out _,
                out float bottomHudTop
            );

            result.yMin = Mathf.Max(
                result.yMin,
                bottomHudTop
            );
        }

        if (result.width <= 1f || result.height <= 1f)
        {
            AppLog.Warning(DebugLogChannel.GalaxyMap,
                typeof(GalaxyMapViewFitter),
                "Не удалось определить рабочую область. " +
                "Используется весь экран.");

            return new Rect(
                0f,
                0f,
                GalaxyMapScreenMetrics2A.Width,
                GalaxyMapScreenMetrics2A.Height
            );
        }

        return result;
    }

    private void GetScreenVerticalBounds(
        RectTransform rectTransform,
        out float minY,
        out float maxY)
    {
        Vector3[] worldCorners = new Vector3[4];
        rectTransform.GetWorldCorners(worldCorners);

        // A screen-space Canvas is a two-dimensional layout coordinate
        // system. Projecting its world corners with the moving map camera
        // can use stale camera-relative geometry (notably RenderTexture and
        // Device Simulator). Normalize in the root Canvas rect instead.
        Canvas canvas = rectTransform.GetComponentInParent<Canvas>();
        Canvas root = canvas != null ? canvas.rootCanvas : null;
        RectTransform canvasRect = root != null ? root.transform as RectTransform : null;
        if (canvasRect != null && root.renderMode != RenderMode.WorldSpace &&
            canvasRect.rect.height > 0.001f)
        {
            Rect layout = canvasRect.rect;
            minY = float.MaxValue;
            maxY = float.MinValue;
            foreach (Vector3 corner in worldCorners)
            {
                float localY = canvasRect.InverseTransformPoint(corner).y;
                float y = (localY - layout.yMin) / layout.height * GalaxyMapScreenMetrics2A.Height;
                minY = Mathf.Min(minY, y);
                maxY = Mathf.Max(maxY, y);
            }
            return;
        }

        Camera canvasCamera = GetCanvasCamera(rectTransform);

        minY = float.MaxValue;
        maxY = float.MinValue;

        foreach (Vector3 corner in worldCorners)
        {
            Vector2 screenPoint =
                GalaxyMapScreenMetrics2A.WorldToScreenPoint(
                    canvasCamera,
                    corner
                );

            minY = Mathf.Min(minY, screenPoint.y);
            maxY = Mathf.Max(maxY, screenPoint.y);
        }
    }

    private Camera GetCanvasCamera(RectTransform rectTransform)
    {
        Canvas canvas = rectTransform.GetComponentInParent<Canvas>();

        if (canvas == null)
            return null;

        if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            return null;

        return canvas.worldCamera;
    }

    private void PositionCameraForUsableArea(Rect usableScreenRect)
    {
        float normalizedCenterX =
            usableScreenRect.center.x / GalaxyMapScreenMetrics2A.Width;

        float normalizedCenterY =
            usableScreenRect.center.y / GalaxyMapScreenMetrics2A.Height;

        float normalizedOffsetX =
            normalizedCenterX - 0.5f;

        float normalizedOffsetY =
            normalizedCenterY - 0.5f;

        float worldOffsetX =
            normalizedOffsetX *
            FitOrthographicSize *
            2f *
            mapCamera.aspect;

        float worldOffsetY =
            normalizedOffsetY *
            FitOrthographicSize *
            2f;

        Vector3 cameraPosition = mapCamera.transform.position;

        cameraPosition.x =
            ContentBounds.center.x - worldOffsetX;

        cameraPosition.y =
            ContentBounds.center.y - worldOffsetY;

        mapCamera.transform.position = cameraPosition;
    }

    private void FitBackgroundToCamera()
    {
        if (mapBackground == null ||
            mapBackground.sprite == null)
        {
            return;
        }

        float visibleHeight =
            mapCamera.orthographicSize * 2f;

        float visibleWidth =
            visibleHeight * mapCamera.aspect;

        Vector2 spriteSize =
            mapBackground.sprite.bounds.size;

        if (spriteSize.x <= 0f || spriteSize.y <= 0f)
            return;

        float scaleByWidth =
            visibleWidth / spriteSize.x;

        float scaleByHeight =
            visibleHeight / spriteSize.y;

        // Аналог режима Cover:
        // фон заполняет экран без пустых полос,
        // но может немного обрезаться.
        float requiredScale = Mathf.Max(
            scaleByWidth,
            scaleByHeight
        );

        Vector3 localScale =
            mapBackground.transform.localScale;

        localScale.x = requiredScale;
        localScale.y = requiredScale;

        mapBackground.transform.localScale = localScale;

        Vector3 backgroundPosition =
            mapBackground.transform.position;

        backgroundPosition.x =
            mapCamera.transform.position.x;

        backgroundPosition.y =
            mapCamera.transform.position.y;

        mapBackground.transform.position = backgroundPosition;
    }
}