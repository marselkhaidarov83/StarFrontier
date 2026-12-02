using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Применяет GalaxyMapScreenMetrics2A.SafeArea к RectTransform HUD.
///
/// Компонент должен находиться на объекте,
/// который является прямым дочерним объектом
/// screen-space Canvas.
///
/// Adapter:
/// - не создаёт gameplay-сервисы;
/// - не хранит gameplay State;
/// - меняет только anchors/offsets RectTransform;
/// - повторно применяет Safe Area только при изменении
///   размера экрана или самой safe area.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class SystemHudSafeAreaAdapter2A :
    MonoBehaviour
{
    private static readonly Vector2 ReferenceResolution =
        new Vector2(1080f, 1920f);

    [Header("Application")]

    [SerializeField]
    private bool applyHorizontal = true;

    [SerializeField]
    private bool applyVertical = true;

    [SerializeField]
    private bool resetOffsetsAfterApply = true;

    [SerializeField]
    private bool fillTopUnsafeArea;

    [SerializeField]
    private bool fillBottomUnsafeArea;

    // The galaxy adapter retains its old full-screen placement for profiles
    // whose top HUD has not yet been reviewed.
    [UnityEngine.Serialization.FormerlySerializedAs("sf03Only")]
    [SerializeField] private bool reviewedTopProfilesOnly;
    [SerializeField] private Sprite sf03TallTopArtwork;
    [SerializeField] private Sprite sf04TallTopArtwork;
    [SerializeField] private bool reviewedBottomProfilesOnly;
    [SerializeField] private bool useGalaxyReferenceTypography;
    private readonly Dictionary<TMP_Text, Vector3> _galaxyFontSizes = new();
    [SerializeField] private Sprite sf15BottomArtwork;
    [SerializeField] private Sprite sf16BottomArtwork;
    private Image _originalTopArtwork;
    private Image _reviewedTopImage;
    private Color _originalTopColor;
    private bool _reviewedTopArtworkActive;

    private readonly RectTransform[] _insetCaps = new RectTransform[3];
    private RectTransform _leftCap;
    private RectTransform _rightCap;
    private static readonly Color CapBase = new Color(0.035f, 0.075f, 0.13f, 1f);
    private static readonly Color CapTrim = new Color(0.12f, 0.28f, 0.42f, 1f);

    [Header("Editor simulation")]

    [Tooltip(
        "Работает только в Unity Editor. " +
        "В Android build всегда используется GalaxyMapScreenMetrics2A.SafeArea.")]
    [SerializeField]
    private bool simulateSafeAreaInEditor;

    [Tooltip(
        "X = left, Y = bottom, Z = right, W = top. " +
        "Значения задаются в пикселях текущего Game View.")]
    [SerializeField]
    private Vector4 simulatedInsetsPixels =
        Vector4.zero;

    [Header("Diagnostics")]

    [SerializeField]
    private bool logChanges;

    [SerializeField]
    private Rect lastAppliedSafeAreaPixels;

    [SerializeField]
    private Vector2 lastAppliedAnchorMin;

    [SerializeField]
    private Vector2 lastAppliedAnchorMax;

    [SerializeField]
    private int lastScreenWidth;

    [SerializeField]
    private int lastScreenHeight;

    private RectTransform _rectTransform;

    private Rect _cachedSafeArea;

    private int _cachedScreenWidth = -1;

    private int _cachedScreenHeight = -1;

    private bool _hasApplied;

    private bool _isApplying;

    private void Awake()
    {
        CacheRectTransform();
    }

    private void OnEnable()
    {
        CacheRectTransform();
        ApplySafeArea(true);
    }

    private void Start()
    {
        ApplySafeArea(true);
    }

    private void Update()
    {
        double startedAt =
            Time.realtimeSinceStartupAsDouble;

        double applyMs = 0.0;

        try
        {
            double phaseStartedAt =
                Time.realtimeSinceStartupAsDouble;

            ApplySafeArea(false);

            applyMs =
                (Time.realtimeSinceStartupAsDouble - phaseStartedAt) * 1000.0;
        }
        finally
        {
            double elapsedMs =
                (Time.realtimeSinceStartupAsDouble - startedAt) * 1000.0;

            string details =
                "Name=" + name +
                " | HasApplied=" + _hasApplied +
                " | Screen=" + GalaxyMapScreenMetrics2A.Width + "x" + GalaxyMapScreenMetrics2A.Height +
                " | SafeArea=" + GalaxyMapScreenMetrics2A.SafeArea +
                " | ApplyMs=" + applyMs.ToString("F3");

            VisualUpdateAggregateLog.Record(
                "SystemHudSafeAreaAdapter2A.Update",
                elapsedMs,
                details);

            VisualUpdatePerfLog.LogIfSlow(
                "SystemHudSafeAreaAdapter2A.Update",
                startedAt,
                details);
        }
    }

    private void OnRectTransformDimensionsChange()
    {
        if (_isApplying ||
            !isActiveAndEnabled)
        {
            return;
        }

        ApplySafeArea(false);
    }

    private void OnValidate()
    {
        simulatedInsetsPixels =
            new Vector4(
                Mathf.Max(
                    0f,
                    simulatedInsetsPixels.x),
                Mathf.Max(
                    0f,
                    simulatedInsetsPixels.y),
                Mathf.Max(
                    0f,
                    simulatedInsetsPixels.z),
                Mathf.Max(
                    0f,
                    simulatedInsetsPixels.w));

        if (Application.isPlaying)
        {
            _hasApplied = false;
        }
    }

    [ContextMenu("Apply Safe Area Now")]
    public void ApplySafeAreaNow()
    {
        ApplySafeArea(true);
    }

    [ContextMenu("Validate Safe Area Setup")]
    public void ValidateSetup()
    {
        CacheRectTransform();

        if (transform.parent == null)
        {
            AppLog.Error(
                DebugLogChannel.SystemHud,
                "[2A-S03-03-T03] Safe Area root " +
                "does not have a parent.");

            return;
        }

        Canvas directParentCanvas =
            transform.parent.GetComponent<Canvas>();

        if (directParentCanvas == null)
        {
            AppLog.Error(
                DebugLogChannel.SystemHud,
                "[2A-S03-03-T03] Safe Area root must " +
                "be a direct child of a Canvas.");

            return;
        }

        CanvasScaler canvasScaler =
            directParentCanvas.GetComponent<CanvasScaler>();

        if (canvasScaler == null)
        {
            AppLog.Error(
                DebugLogChannel.SystemHud,
                "[2A-S03-03-T03] Parent Canvas does " +
                "not have CanvasScaler.");

            return;
        }

        bool scaleModeValid =
            canvasScaler.uiScaleMode ==
            CanvasScaler.ScaleMode
                .ScaleWithScreenSize;

        bool resolutionValid =
            Vector2.Distance(
                canvasScaler.referenceResolution,
                ReferenceResolution) < 0.01f;

        bool matchModeValid =
            canvasScaler.screenMatchMode ==
            CanvasScaler.ScreenMatchMode
                .MatchWidthOrHeight;

        if (!scaleModeValid ||
            !resolutionValid ||
            !matchModeValid)
        {
            AppLog.Error(
                DebugLogChannel.SystemHud,
                "[2A-S03-03-T03] CanvasScaler setup " +
                "does not match the required " +
                "1080x1920 Scale With Screen Size " +
                "configuration.");

            return;
        }

        AppLog.Info(
            DebugLogChannel.SystemHud,
            "[2A-S03-03-T03] Safe Area setup is valid " +
            "for " +
            gameObject.name +
            ".");
    }

    private void ApplySafeArea(
        bool force)
    {
        CacheRectTransform();

        int screenWidth =
            GalaxyMapScreenMetrics2A.Width;

        int screenHeight =
            GalaxyMapScreenMetrics2A.Height;

        if (_rectTransform == null ||
            screenWidth <= 0 ||
            screenHeight <= 0)
        {
            return;
        }

        Rect effectiveSafeArea =
            GetEffectiveSafeArea(
                screenWidth,
                screenHeight);

        bool screenChanged =
            screenWidth != _cachedScreenWidth ||
            screenHeight != _cachedScreenHeight;

        bool safeAreaChanged =
            !RectsApproximatelyEqual(
                effectiveSafeArea,
                _cachedSafeArea);

        if (!force &&
            _hasApplied &&
            !screenChanged &&
            !safeAreaChanged)
        {
            return;
        }

        float normalizedMinX =
            effectiveSafeArea.xMin /
            screenWidth;

        float normalizedMinY =
            effectiveSafeArea.yMin /
            screenHeight;

        float normalizedMaxX =
            effectiveSafeArea.xMax /
            screenWidth;

        float normalizedMaxY =
            effectiveSafeArea.yMax /
            screenHeight;

        int topProfile = GetReviewedTopProfile(effectiveSafeArea, screenWidth, screenHeight);
        int bottomProfile = GetReviewedBottomProfile(effectiveSafeArea, screenWidth, screenHeight);
        bool legacyFullScreen = (reviewedTopProfilesOnly && topProfile == 0) ||
            (reviewedBottomProfilesOnly && bottomProfile == 0);
        // Only the two opted-in GalaxyScene HUD adapters use responsive
        // geometry on previously unreviewed screens. Preserve reviewed profiles
        // and all non-galaxy HUD behavior exactly.
        if (useGalaxyReferenceTypography &&
            GalaxySectorVisualFitter2A.GetEffectivePanoramaProfile(effectiveSafeArea, screenWidth, screenHeight)
                == GalaxySectorVisualFitter2A.AdaptivePanoramaProfile)
            legacyFullScreen = false;
        if (legacyFullScreen)
        {
            normalizedMinX = normalizedMinY = 0f;
            normalizedMaxX = normalizedMaxY = 1f;
        }

        Vector2 anchorMin =
            new Vector2(
                applyHorizontal
                    ? normalizedMinX
                    : 0f,
                applyVertical
                    ? normalizedMinY
                    : 0f);

        Vector2 anchorMax =
            new Vector2(
                applyHorizontal
                    ? normalizedMaxX
                    : 1f,
                applyVertical
                    ? normalizedMaxY
                    : 1f);

        _isApplying = true;

        _rectTransform.anchorMin =
            anchorMin;

        _rectTransform.anchorMax =
            anchorMax;

        if (resetOffsetsAfterApply)
        {
            _rectTransform.offsetMin =
                Vector2.zero;

            _rectTransform.offsetMax =
                Vector2.zero;
        }

        Sprite topArtwork = topProfile == 3 || topProfile == 15 ? sf03TallTopArtwork :
            topProfile != 0 ? sf04TallTopArtwork : null;
        Sprite bottomArtwork = bottomProfile == 15 ? sf15BottomArtwork :
            bottomProfile == 16 ? sf16BottomArtwork : null;
        bool useBottomArtwork = bottomArtwork != null;
        bool tallArtwork = UpdateReviewedArtwork(useBottomArtwork ? bottomArtwork : topArtwork,
            useBottomArtwork, effectiveSafeArea, screenHeight);
        if (!tallArtwork && !legacyFullScreen)
            UpdateHudDecoration(effectiveSafeArea, screenWidth, screenHeight);
        else
            HideInsetCaps();

        if (useGalaxyReferenceTypography)
            ApplyGalaxyReferenceTypography(effectiveSafeArea, screenWidth, screenHeight);

        _isApplying = false;

        _cachedSafeArea =
            effectiveSafeArea;

        _cachedScreenWidth =
            screenWidth;

        _cachedScreenHeight =
            screenHeight;

        _hasApplied = true;

        lastAppliedSafeAreaPixels =
            effectiveSafeArea;

        lastAppliedAnchorMin =
            anchorMin;

        lastAppliedAnchorMax =
            anchorMax;

        lastScreenWidth =
            screenWidth;

        lastScreenHeight =
            screenHeight;

        if (logChanges)
        {
            AppLog.Info(
                DebugLogChannel.SystemHud,
                "[2A-S03-03-T03] Applied Safe Area " +
                effectiveSafeArea +
                " to " +
                gameObject.name +
                ".");
        }
    }

    // Keep the accepted SF07 TMP sizes, colors, alignment, wrapping and
    // auto-size behavior. On narrower/taller displays cap the font's pixel
    // size relative to screen width; on wider displays keep the original
    // row-height limit instead of enlarging text beyond its existing slot.
    // Only the two explicitly opted-in GalaxyScene adapters use this rule.
    private void ApplyGalaxyReferenceTypography(Rect area, int width, int height)
    {
        int profile = GalaxySectorVisualFitter2A.GetEffectivePanoramaProfile(area, width, height);
        float factor = profile == 0 || profile == 7 ? 1f :
            Mathf.Min(1f, Mathf.Sqrt((float)width / height / (1440f / 3120f)));
        var hud = transform.Find("PF_HudTopRoot") ?? transform.Find("PF_GalaxyHudBottomRoot");
        if (hud == null) return;
        foreach (var text in hud.GetComponentsInChildren<TMP_Text>(true))
        {
            // Transient popup header/body typography is not part of the HUD rows.
            if (text.name == "HeaderText" || text.name == "RowsText") continue;
            if (!_galaxyFontSizes.TryGetValue(text, out Vector3 original))
            {
                original = new Vector3(text.fontSize, text.fontSizeMin, text.fontSizeMax);
                _galaxyFontSizes.Add(text, original);
            }
            text.fontSizeMin = original.y * factor;
            text.fontSizeMax = original.z * factor;
            text.fontSize = original.x * factor;
        }
    }

    // Match the checked-in SF_03 profile by geometry, not by an arbitrary
    // notch size threshold. SF_01/SF_02 and all other profiles keep their paths.
    public static bool IsSf03Profile(Rect area, int width, int height)
    {
        return width == 1440 && height == 2960 &&
            Mathf.Abs(area.xMin) < 1f && Mathf.Abs(area.yMin) < 1f &&
            Mathf.Abs(area.width - 1440f) < 1f && Mathf.Abs(area.height - 2780f) < 1f;
    }

    public static bool IsSf04Profile(Rect area, int width, int height)
    {
        return width == 720 && height == 1640 &&
            Mathf.Abs(area.xMin) < 1f && Mathf.Abs(area.yMin) < 1f &&
            Mathf.Abs(area.width - 720f) < 1f && Mathf.Abs(area.height - 1590f) < 1f;
    }

    public static int GetReviewedTopProfile(Rect area, int width, int height)
    {
        if (IsSf03Profile(area, width, height)) return 3;
        if (IsSf04Profile(area, width, height)) return 4;
        if (MatchesProfile(area, width, height, 1080, 2400, 75, 0)) return 5;
        if (MatchesProfile(area, width, height, 1080, 2340, 75, 0)) return 6;
        if (MatchesProfile(area, width, height, 1440, 3120, 100, 0)) return 7;
        if (MatchesProfile(area, width, height, 1440, 3040, 110, 0)) return 8;
        if (MatchesProfile(area, width, height, 968, 2376, 70, 0)) return 10;
        if (MatchesProfile(area, width, height, 1080, 2400, 72, 0)) return 14;
        if (MatchesProfile(area, width, height, 1080, 2400, 144, 72)) return 15;
        return 0;
    }

    public static int GetReviewedBottomProfile(Rect area, int width, int height)
    {
        if (MatchesProfile(area, width, height, 1080, 2400, 144, 72)) return 15;
        if (MatchesProfile(area, width, height, 1080, 2400, 0, 120)) return 16;
        return 0;
    }

    public static int GetReviewedLayoutProfile(Rect area, int width, int height)
    {
        int top = GetReviewedTopProfile(area, width, height);
        return top != 0 ? top : GetReviewedBottomProfile(area, width, height);
    }

    private static bool MatchesProfile(Rect area, int width, int height,
        int profileWidth, int profileHeight, int topInset, int bottomInset)
    {
        return width == profileWidth && height == profileHeight &&
            Mathf.Abs(area.xMin) < 1f && Mathf.Abs(area.width - profileWidth) < 1f &&
            Mathf.Abs(area.yMin - bottomInset) < 1f &&
            Mathf.Abs(area.yMax - (profileHeight - topInset)) < 1f;
    }

    private bool UpdateReviewedArtwork(Sprite sprite, bool bottom, Rect area, int screenHeight)
    {
        bool show = sprite != null;
        if (!show)
        {
            if (_reviewedTopArtworkActive && _originalTopArtwork != null)
                _originalTopArtwork.color = _originalTopColor;
            if (_reviewedTopImage != null)
                _reviewedTopImage.gameObject.SetActive(false);
            _reviewedTopArtworkActive = false;
            return false;
        }

        var hud = bottom
            ? (transform.Find("PF_SystemHudBottomRoot") ?? transform.Find("PF_GalaxyHudBottomRoot")) as RectTransform
            : transform.Find("PF_HudTopRoot") as RectTransform;
        if (hud == null) return false;
        if (_originalTopArtwork == null)
        {
            var background = bottom ? hud : hud.Find("BackgroundImage");
            if (background == null || !background.TryGetComponent(out _originalTopArtwork))
                return false;
            _originalTopColor = _originalTopArtwork.color;
        }
        if (_reviewedTopImage == null)
        {
            var artwork = new GameObject("ReviewedProfile_TallHudArtwork", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image));
            artwork.layer = gameObject.layer;
            var rt = artwork.GetComponent<RectTransform>();
            rt.SetParent(_rectTransform, false);
            rt.SetAsFirstSibling();
            _reviewedTopImage = artwork.GetComponent<Image>();
            _reviewedTopImage.material = _originalTopArtwork.material;
            _reviewedTopImage.color = _originalTopColor;
            _reviewedTopImage.raycastTarget = false;
            _reviewedTopImage.preserveAspect = false;
        }

        _reviewedTopImage.sprite = sprite;
        // Keep the safe HUD content rectangle and its hit targets unchanged.
        // Only the decorative image extends to the physical screen edge.
        var rect = _reviewedTopImage.rectTransform;
        if (bottom)
        {
            rect.anchorMin = new Vector2(0f, -area.yMin / Mathf.Max(1f, area.height));
            rect.anchorMax = new Vector2(1f, 0f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = new Vector2(0f, hud.rect.height);
        }
        else
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f + (screenHeight - area.yMax) / Mathf.Max(1f, area.height));
            rect.offsetMin = new Vector2(0f, -hud.rect.height);
            rect.offsetMax = Vector2.zero;
        }
        _reviewedTopImage.gameObject.SetActive(true);
        var color = _originalTopColor;
        color.a = 0f;
        _originalTopArtwork.color = color;
        _reviewedTopArtworkActive = true;
        return true;
    }

    private void HideInsetCaps()
    {
        foreach (var cap in _insetCaps)
            if (cap != null) cap.gameObject.SetActive(false);
        if (_leftCap != null) _leftCap.gameObject.SetActive(false);
        if (_rightCap != null) _rightCap.gameObject.SetActive(false);
    }

    // Three independent decorative caps. Only their flat center stretches;
    // the original HUD sprite and all of its children are never resized.
    private void UpdateHudDecoration(Rect safeArea, int screenWidth, int screenHeight)
    {
        if (!fillTopUnsafeArea && !fillBottomUnsafeArea) return;
        if (_insetCaps[0] == null)
        {
            string edge = fillTopUnsafeArea ? "Top" : "Bottom";
            _insetCaps[0] = CreateCap(edge + "UnsafeAreaBackdropCompact", 0);
            _insetCaps[1] = CreateCap(edge + "UnsafeAreaBackdropMedium", 1);
            _insetCaps[2] = CreateCap(edge + "UnsafeAreaBackdropExtended", 2);
            _leftCap = CreateDecoration(edge + "LeftInset", _rectTransform, CapBase);
            _rightCap = CreateDecoration(edge + "RightInset", _rectTransform, CapBase);
            _leftCap.SetAsFirstSibling();
            _rightCap.SetAsFirstSibling();
        }
        float safeHeight = Mathf.Max(1f, safeArea.height);
        float safeWidth = Mathf.Max(1f, safeArea.width);
        float pixels = applyVertical ? (fillTopUnsafeArea
            ? screenHeight - safeArea.yMax : safeArea.yMin) : 0f;
        float left = applyHorizontal ? safeArea.xMin / safeWidth : 0f;
        float right = applyHorizontal ? (screenWidth - safeArea.xMax) / safeWidth : 0f;
        float fraction = pixels / safeHeight;
        // Thresholds are fractions of the physical screen, independent of DPI.
        float ratio = pixels / Mathf.Max(1f, screenHeight);
        int variant = ratio <= 0.035f ? 0 : ratio <= 0.075f ? 1 : 2;
        for (int i = 0; i < _insetCaps.Length; i++)
        {
            var cap = _insetCaps[i];
            bool show = pixels > 0.5f && i == variant;
            cap.gameObject.SetActive(show);
            if (!show) continue;
            cap.anchorMin = new Vector2(-left, fillTopUnsafeArea ? 1f : -fraction);
            cap.anchorMax = new Vector2(1f + right, fillTopUnsafeArea ? 1f + fraction : 0f);
            cap.offsetMin = cap.offsetMax = Vector2.zero;
        }

        // Side caps cover only the vertical HUD band, not the gameplay viewport.
        Transform hud = transform.Find(fillTopUnsafeArea ? "PF_HudTopRoot" : "PF_SystemHudBottomRoot");
        float hudHeight = hud is RectTransform hudRect ? hudRect.rect.height : 0f;
        LayoutSideCap(_leftCap, -left, 0f, hudHeight, left > 0f);
        LayoutSideCap(_rightCap, 1f, 1f + right, hudHeight, right > 0f);
    }

    private RectTransform CreateCap(string capName, int variant)
    {
        var cap = CreateDecoration(capName, _rectTransform, CapBase);
        cap.SetAsFirstSibling();
        bool top = fillTopUnsafeArea;
        // Fixed-height trim is anchored to the outer edge; no HUD frame is stretched.
        AddCapLine(cap, "OuterTrim", top, 0f, 3f, CapTrim);
        if (variant >= 1)
            AddCapLine(cap, "InnerTrim", top, 7f, 2f, new Color(0.08f, 0.18f, 0.28f, 1f));
        if (variant >= 2)
        {
            AddCapLine(cap, "PanelSeam", top, 16f, 2f, CapTrim);
            var center = CreateDecoration("CenterPanel", cap, new Color(0.045f, 0.095f, 0.16f, 1f));
            center.anchorMin = new Vector2(0.14f, 0.25f);
            center.anchorMax = new Vector2(0.86f, 0.75f);
            center.offsetMin = center.offsetMax = Vector2.zero;
            center.SetAsFirstSibling();
        }
        return cap;
    }

    private void AddCapLine(RectTransform parent, string lineName, bool top,
        float inset, float thickness, Color color)
    {
        var line = CreateDecoration(lineName, parent, color);
        float edge = top ? 1f : 0f;
        line.anchorMin = new Vector2(0f, edge);
        line.anchorMax = new Vector2(1f, edge);
        line.pivot = new Vector2(0.5f, edge);
        line.sizeDelta = new Vector2(0f, thickness);
        line.anchoredPosition = new Vector2(0f, top ? -inset : inset);
    }

    private RectTransform CreateDecoration(string decorationName, Transform parent, Color color)
    {
        var go = new GameObject(decorationName, typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image));
        go.layer = gameObject.layer;
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return rect;
    }

    private void LayoutSideCap(RectTransform cap, float minX, float maxX,
        float height, bool visible)
    {
        float edge = fillTopUnsafeArea ? 1f : 0f;
        cap.anchorMin = new Vector2(minX, edge);
        cap.anchorMax = new Vector2(maxX, edge);
        cap.pivot = new Vector2(0.5f, edge);
        cap.anchoredPosition = Vector2.zero;
        cap.sizeDelta = new Vector2(0f, height);
        cap.gameObject.SetActive(visible && height > 0f);
    }

    private Rect GetEffectiveSafeArea(
        int screenWidth,
        int screenHeight)
    {
        Rect safeArea =
            GalaxyMapScreenMetrics2A.SafeArea;

#if UNITY_EDITOR
        if (simulateSafeAreaInEditor)
        {
            float left =
                simulatedInsetsPixels.x;

            float bottom =
                simulatedInsetsPixels.y;

            float right =
                simulatedInsetsPixels.z;

            float top =
                simulatedInsetsPixels.w;

            float width =
                Mathf.Max(
                    1f,
                    screenWidth -
                    left -
                    right);

            float height =
                Mathf.Max(
                    1f,
                    screenHeight -
                    bottom -
                    top);

            safeArea =
                new Rect(
                    left,
                    bottom,
                    width,
                    height);
        }
#endif

        float xMin =
            Mathf.Clamp(
                safeArea.xMin,
                0f,
                screenWidth);

        float yMin =
            Mathf.Clamp(
                safeArea.yMin,
                0f,
                screenHeight);

        float xMax =
            Mathf.Clamp(
                safeArea.xMax,
                xMin,
                screenWidth);

        float yMax =
            Mathf.Clamp(
                safeArea.yMax,
                yMin,
                screenHeight);

        return Rect.MinMaxRect(
            xMin,
            yMin,
            xMax,
            yMax);
    }

    private void CacheRectTransform()
    {
        if (_rectTransform == null)
        {
            _rectTransform =
                GetComponent<RectTransform>();
        }
    }

    private static bool RectsApproximatelyEqual(
        Rect first,
        Rect second)
    {
        return
            Mathf.Abs(
                first.x -
                second.x) < 0.01f &&
            Mathf.Abs(
                first.y -
                second.y) < 0.01f &&
            Mathf.Abs(
                first.width -
                second.width) < 0.01f &&
            Mathf.Abs(
                first.height -
                second.height) < 0.01f;
    }
}