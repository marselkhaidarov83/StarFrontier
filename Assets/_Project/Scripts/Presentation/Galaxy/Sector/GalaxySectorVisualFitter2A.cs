using System.Collections.Generic;
using UnityEngine;
using TMPro;

public sealed class GalaxySectorVisualFitter2A : MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField] private Camera mapCamera;
    [SerializeField] private Transform sectorNodesRoot;
    [SerializeField] private RectTransform topHudRoot;

    [Header("Заполнение по ширине")]
    [SerializeField] private bool fillScreenWidth = true;

    [Tooltip("Небольшой дополнительный выход картинки за края экрана.")]
    [SerializeField] private float horizontalOverlap = 0.02f;

    [Header("Заполнение сверху")]
    [SerializeField] private bool extendTopSectorToHud = true;

    [Tooltip("Небольшой заход верхней картинки под интерфейс.")]
    [SerializeField] private float topOverlap = 0.02f;

    private readonly Dictionary<SpriteRenderer, BaseVisualState> _baseStates = new();
    private readonly Dictionary<Transform, Vector3> _baseTitleLocalPositions = new();

    // SF07 retains the approved pre-cut sprites. Other supported profiles
    // use ten equal, contiguous regions of a shared original texture.
    private Texture2D _panoramaMaster;
    private readonly Dictionary<Vector2Int, Sprite[]> _panoramaBands = new();

    // Not another device profile: any valid portrait/landscape safe area
    // not matching a reviewed profile uses the responsive path.
    internal const int AdaptivePanoramaProfile = -1;

    internal static int GetEffectivePanoramaProfile(Rect area, int width, int height)
    {
        int reviewed = GetPanoramaProfile(area, width, height);
        if (reviewed != 0) return reviewed;
        return width > 1 && height > 1 && area.width > 1f && area.height > 1f &&
            area.xMin >= 0f && area.yMin >= 0f &&
            area.xMax <= width + 1f && area.yMax <= height + 1f
            ? AdaptivePanoramaProfile : 0;
    }

    public static int GetPanoramaProfile(Rect area, int width, int height)
    {
        if (Matches(area, width, height, 1440, 2560, 0, 0)) return 1;
        if (Matches(area, width, height, 1440, 2960, 0, 0)) return 2;
        if (Matches(area, width, height, 1440, 2960, 180, 0)) return 3;
        if (Matches(area, width, height, 720, 1640, 50, 0)) return 4;
        if (Matches(area, width, height, 1080, 2400, 75, 0)) return 5;
        if (Matches(area, width, height, 1080, 2340, 75, 0)) return 6;
        if (Matches(area, width, height, 1440, 3120, 100, 0)) return 7;
        if (Matches(area, width, height, 1440, 3040, 110, 0)) return 8;
        if (Matches(area, width, height, 1644, 3840, 0, 0)) return 9;
        if (Matches(area, width, height, 968, 2376, 70, 0)) return 10;
        if (Matches(area, width, height, 1856, 2160, 0, 0)) return 11;
        if (Matches(area, width, height, 1440, 2200, 0, 0)) return 12;
        if (Matches(area, width, height, 1080, 2400, 0, 0)) return 13;
        if (Matches(area, width, height, 1080, 2400, 72, 0)) return 14;
        if (Matches(area, width, height, 1080, 2400, 144, 72)) return 15;
        if (Matches(area, width, height, 1080, 2400, 0, 120)) return 16;
        return 0;
    }

    private static bool Matches(Rect area, int width, int height,
        int profileWidth, int profileHeight, int topInset, int bottomInset)
    {
        return width == profileWidth && height == profileHeight &&
            Mathf.Abs(area.xMin) < 1f && Mathf.Abs(area.width - profileWidth) < 1f &&
            Mathf.Abs(area.yMin - bottomInset) < 1f &&
            Mathf.Abs(area.yMax - (profileHeight - topInset)) < 1f;
    }

    private Sprite[] GetPanoramaBands(int profile, Rect area)
    {
        if (profile == 7)
        {
            var approved = new Sprite[10];
            for (int i = 0; i < approved.Length; i++)
            {
                approved[i] = Resources.Load<Sprite>($"SF07GalaxyPanorama/sector_{i + 1:00}");
                if (approved[i] == null) return null;
            }
            return approved;
        }

        if (_panoramaMaster == null)
            _panoramaMaster = Resources.Load<Texture2D>("GalaxyPanorama/master");
        if (_panoramaMaster == null) return null;

        // Cover the actual map viewport with a centered crop. Round the
        // source height down to a multiple of ten, so every sprite uses
        // exactly the same number of rows and adjacent bands share an edge.
        float aspect = area.width / area.height;
        int availableHeight = Mathf.Min(_panoramaMaster.height,
            Mathf.FloorToInt(_panoramaMaster.width / aspect));
        int height = availableHeight / 10 * 10;
        int width = Mathf.Min(_panoramaMaster.width, Mathf.RoundToInt(height * aspect));
        if (height < 10 || width < 1) return null;

        var key = new Vector2Int(width, height);
        if (_panoramaBands.TryGetValue(key, out var cached)) return cached;

        int left = (_panoramaMaster.width - width) / 2;
        int bottom = (_panoramaMaster.height - height) / 2;
        int bandHeight = height / 10;
        var bands = new Sprite[10];
        for (int i = 0; i < bands.Length; i++)
        {
            // Sprite.Create uses bottom-left texture coordinates, matching sector order.
            bands[i] = Sprite.Create(_panoramaMaster,
                new Rect(left, bottom + i * bandHeight, width, bandHeight),
                new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, Vector4.zero, false);
            bands[i].name = $"GalaxyPanorama_{width}x{height}_sector_{i + 1:00}";
        }
        _panoramaBands.Add(key, bands);
        return bands;
    }

    private void OnDestroy()
    {
        foreach (var bands in _panoramaBands.Values)
            foreach (var sprite in bands)
                if (sprite != null) Destroy(sprite);
        _panoramaBands.Clear();
    }

    private struct BaseVisualState
    {
        public Vector3 LocalPosition;
        public Vector3 LocalScale;

        public BaseVisualState(
            Vector3 localPosition,
            Vector3 localScale)
        {
            LocalPosition = localPosition;
            LocalScale = localScale;
        }
    }

    public void FitNow()
    {
        if (mapCamera == null)
        {
            AppLog.Error(DebugLogChannel.GalaxyMap,
                typeof(GalaxySectorVisualFitter2A),
                "Map Camera не назначена.");

            return;
        }

        if (sectorNodesRoot == null)
        {
            AppLog.Error(DebugLogChannel.GalaxyMap,
                typeof(GalaxySectorVisualFitter2A),
                "Sector Nodes Root не назначен.");

            return;
        }

        // Title plates are also SpriteRenderers. Fit only the actual sector artwork.
        var views = sectorNodesRoot.GetComponentsInChildren<GalaxySectorNodeView2A>(true);
        var images = new List<SpriteRenderer>(views.Length);
        foreach (var view in views)
        {
            if (view.SectorImageRenderer != null)
                images.Add(view.SectorImageRenderer);
        }
        SpriteRenderer[] sectorImages = images.ToArray();
        if (sectorImages.Length == 0) return;

        CacheBaseStates(sectorImages);
        RestoreBaseStates(sectorImages);

        if (TryFitPanorama()) return;
        GetComponent<GalaxyMapSystemBuilder>()?.RestoreOriginalSystemPositions();
        foreach (var node in sectorNodesRoot.GetComponentsInChildren<GalaxySectorNodeView2A>(true))
            node.ConfigurePanorama(null);

        if (fillScreenWidth)
            FillSectorImagesByScreenWidth(sectorImages);

        if (extendTopSectorToHud)
            ExtendTopSectorImage(sectorImages);
    }

    // Never apply partial artwork. Invalid geometry or missing resources retain the old visuals.
    private bool TryFitPanorama()
    {
        int profile = GetEffectivePanoramaProfile(GalaxyMapScreenMetrics2A.SafeArea, GalaxyMapScreenMetrics2A.Width, GalaxyMapScreenMetrics2A.Height);
        if (profile == 0) return false;
        var viewFitter = GetComponent<GalaxyMapViewFitter>();
        if (viewFitter == null) return false;
        var nodes = sectorNodesRoot.GetComponentsInChildren<GalaxySectorNodeView2A>(true);
        if (nodes.Length != 10) return false;
        var ordered = new GalaxySectorNodeView2A[10];
        foreach (var node in nodes)
        {
            int index = node.PanoramaOrder - 1;
            if (index < 0 || index >= 10 || ordered[index] != null) return false;
            ordered[index] = node;
            if (node.SectorImageRenderer == null) return false;
        }
        Rect area = viewFitter.GetUsableScreenRectForSectorArtwork();
        if (area.width < 2f || area.height < 10f) return false;
        Rect artworkArea = viewFitter.GetPanoramaArtworkRect(area);
        var sprites = GetPanoramaBands(profile, area);
        if (sprites == null || sprites.Length != 10) return false;
        float z = Mathf.Abs(mapCamera.transform.position.z - sectorNodesRoot.position.z);
        Vector3 bottom = GalaxyMapScreenMetrics2A.ScreenToWorldPoint(mapCamera, new Vector3(area.xMin, area.yMin, z));
        Vector3 top = GalaxyMapScreenMetrics2A.ScreenToWorldPoint(mapCamera, new Vector3(area.xMax, area.yMax, z));
        Vector3 artworkBottom = GalaxyMapScreenMetrics2A.ScreenToWorldPoint(mapCamera,
            new Vector3(artworkArea.xMin, artworkArea.yMin, z));
        Vector3 artworkTop = GalaxyMapScreenMetrics2A.ScreenToWorldPoint(mapCamera,
            new Vector3(artworkArea.xMax, artworkArea.yMax, z));
        float width = top.x - bottom.x;
        float bandHeight = (top.y - bottom.y) / 10f;
        if (width <= 0f || bandHeight <= 0f) return false;
        for (int i = 0; i < 10; i++)
        {
            var node = ordered[i];
            node.ConfigurePanorama(sprites[i]);
            var renderer = node.SectorImageRenderer;
            Vector3 scale = renderer.transform.localScale;
            float worldWidth = GetSpriteWorldWidth(renderer);
            float worldHeight = GetSpriteWorldHeight(renderer);
            if (worldWidth <= 0f || worldHeight <= 0f) continue;
            scale.x *= width / worldWidth;
            float nominalBottom = bottom.y + i * bandHeight;
            float nominalTop = bottom.y + (i + 1) * bandHeight;
            float bandBottom = i == 0 ? artworkBottom.y : nominalBottom;
            float bandTop = i == 9 ? artworkTop.y : nominalTop;
            scale.y *= (bandTop-bandBottom) / worldHeight;
            renderer.transform.localScale = scale;
            Vector3 pos = renderer.transform.position;
            pos.x = (bottom.x + top.x) * 0.5f;
            pos.y = (bandBottom+bandTop)*0.5f;
            renderer.transform.position = pos;
            // Bleed is decorative only. Keep the label in its nominal slot.
            pos.y = (nominalBottom+nominalTop)*0.5f;
            node.PositionPanoramaTitle(pos);
        }
        var systems = GetComponent<GalaxyMapSystemBuilder>();
        if (systems != null)
        {
            var sectors = new SectorConfig[10];
            for (int i = 0; i < sectors.Length; i++) sectors[i] = ordered[i].PanoramaConfig;
            systems.ApplySectorVerticalPositions(sectors, bottom.y, top.y,
                viewFitter.GetPanoramaSystemScale(profile, top.y - bottom.y),
                profile, bottom.x, top.x);
        }
        return true;
    }

    private void CacheBaseStates(SpriteRenderer[] sectorImages)
    {
        foreach (SpriteRenderer sectorImage in sectorImages)
        {
            if (sectorImage == null)
                continue;

            if (!_baseStates.ContainsKey(sectorImage))
            {
                _baseStates.Add(
                    sectorImage,
                    new BaseVisualState(
                        sectorImage.transform.localPosition,
                        sectorImage.transform.localScale
                    )
                );
            }

            TMP_Text sectorTitle = FindSectorTitle(sectorImage);

            if (sectorTitle != null &&
                !_baseTitleLocalPositions.ContainsKey(sectorTitle.transform))
            {
                _baseTitleLocalPositions.Add(
                    sectorTitle.transform,
                    sectorTitle.transform.localPosition
                );
            }
        }
    }

    private void RestoreBaseStates(SpriteRenderer[] sectorImages)
    {
        foreach (SpriteRenderer sectorImage in sectorImages)
        {
            if (sectorImage == null)
                continue;

            if (_baseStates.TryGetValue(
                    sectorImage,
                    out BaseVisualState baseState))
            {
                sectorImage.transform.localPosition =
                    baseState.LocalPosition;

                sectorImage.transform.localScale =
                    baseState.LocalScale;
            }

            TMP_Text sectorTitle = FindSectorTitle(sectorImage);

            if (sectorTitle != null &&
                _baseTitleLocalPositions.TryGetValue(
                    sectorTitle.transform,
                    out Vector3 baseTitlePosition))
            {
                sectorTitle.transform.localPosition =
                    baseTitlePosition;
            }
        }
    }

    private TMP_Text FindSectorTitle(SpriteRenderer sectorImage)
    {
        if (sectorImage == null)
            return null;

        Transform sectorRoot = sectorImage.transform.parent;

        if (sectorRoot == null)
            return null;

        return sectorRoot.GetComponentInChildren<TMP_Text>(true);
    }

    private void CenterSectorTitle(SpriteRenderer sectorImage)
    {
        TMP_Text sectorTitle = FindSectorTitle(sectorImage);

        if (sectorTitle == null)
            return;

        Vector3 titlePosition = sectorTitle.transform.position;
        Vector3 imageCenter = sectorImage.bounds.center;

        titlePosition.x = imageCenter.x;
        titlePosition.y = imageCenter.y;

        // Z оставляем исходным, чтобы не сломать порядок отображения.
        sectorTitle.transform.position = titlePosition;
    }

    private void FillSectorImagesByScreenWidth(
        SpriteRenderer[] sectorImages)
    {
        float mapPlaneZ = sectorNodesRoot.position.z;
        float cameraDistance = Mathf.Abs(
            mapCamera.transform.position.z - mapPlaneZ
        );

        Vector3 leftWorldPoint =
            GalaxyMapScreenMetrics2A.ScreenToWorldPoint(mapCamera, 
                new Vector3(
                    0f,
                    GalaxyMapScreenMetrics2A.Height * 0.5f,
                    cameraDistance
                )
            );

        Vector3 rightWorldPoint =
            GalaxyMapScreenMetrics2A.ScreenToWorldPoint(mapCamera, 
                new Vector3(
                    GalaxyMapScreenMetrics2A.Width,
                    GalaxyMapScreenMetrics2A.Height * 0.5f,
                    cameraDistance
                )
            );

        float targetWorldWidth =
            rightWorldPoint.x -
            leftWorldPoint.x +
            horizontalOverlap * 2f;

        foreach (SpriteRenderer sectorImage in sectorImages)
        {
            if (sectorImage == null || sectorImage.sprite == null)
                continue;

            float currentWorldWidth =
                GetSpriteWorldWidth(sectorImage);

            if (currentWorldWidth <= 0.001f)
                continue;

            float widthMultiplier =
                targetWorldWidth / currentWorldWidth;

            Vector3 localScale =
                sectorImage.transform.localScale;

            localScale.x *= widthMultiplier;

            sectorImage.transform.localScale = localScale;
        }
    }

    private void ExtendTopSectorImage(
        SpriteRenderer[] sectorImages)
    {
        if (topHudRoot == null)
            return;

        SpriteRenderer topSectorImage =
            FindTopVisibleSectorImage(sectorImages);

        if (topSectorImage == null ||
            topSectorImage.sprite == null)
        {
            return;
        }

        float hudBottomScreenY =
            GetTopHudBottomScreenY();

        float mapPlaneZ =
            topSectorImage.transform.position.z;

        float cameraDistance = Mathf.Abs(
            mapCamera.transform.position.z - mapPlaneZ
        );

        Vector3 hudBottomWorldPoint =
            GalaxyMapScreenMetrics2A.ScreenToWorldPoint(mapCamera, 
                new Vector3(
                    GalaxyMapScreenMetrics2A.Width * 0.5f,
                    hudBottomScreenY,
                    cameraDistance
                )
            );

        float targetTopWorldY =
            hudBottomWorldPoint.y + topOverlap;

        float currentTopWorldY =
            topSectorImage.bounds.max.y;

        float requiredExtension =
            targetTopWorldY - currentTopWorldY;

        // На эталонном разрешении картинку не уменьшаем.
        if (requiredExtension <= 0f)
            return;

        float currentWorldHeight =
            GetSpriteWorldHeight(topSectorImage);

        if (currentWorldHeight <= 0.001f)
            return;

        float targetWorldHeight =
            currentWorldHeight + requiredExtension;

        float heightMultiplier =
            targetWorldHeight / currentWorldHeight;

        Vector3 localScale =
            topSectorImage.transform.localScale;

        localScale.y *= heightMultiplier;

        topSectorImage.transform.localScale = localScale;

        // Увеличиваем только вверх:
        // нижний край картинки остаётся на старом месте.
        Vector3 worldPosition =
            topSectorImage.transform.position;

        worldPosition.y += requiredExtension * 0.5f;

        topSectorImage.transform.position = worldPosition;

        CenterSectorTitle(topSectorImage);
    }

    private SpriteRenderer FindTopVisibleSectorImage(
        SpriteRenderer[] sectorImages)
    {
        SpriteRenderer result = null;
        float highestPoint = float.MinValue;

        foreach (SpriteRenderer sectorImage in sectorImages)
        {
            if (sectorImage == null)
                continue;

            if (!sectorImage.enabled)
                continue;

            if (!sectorImage.gameObject.activeInHierarchy)
                continue;

            float topPoint = sectorImage.bounds.max.y;

            if (topPoint <= highestPoint)
                continue;

            highestPoint = topPoint;
            result = sectorImage;
        }

        return result;
    }

    private float GetTopHudBottomScreenY()
    {
        Vector3[] corners = new Vector3[4];
        topHudRoot.GetWorldCorners(corners);

        Canvas canvas =
            topHudRoot.GetComponentInParent<Canvas>();

        Camera canvasCamera = null;

        if (canvas != null &&
            canvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            canvasCamera = canvas.worldCamera;
        }

        float bottomY = float.MaxValue;

        foreach (Vector3 corner in corners)
        {
            Vector2 screenPoint =
                GalaxyMapScreenMetrics2A.WorldToScreenPoint(
                    canvasCamera,
                    corner
                );

            bottomY = Mathf.Min(
                bottomY,
                screenPoint.y
            );
        }

        return bottomY;
    }

    private float GetSpriteWorldWidth(
        SpriteRenderer spriteRenderer)
    {
        if (spriteRenderer == null ||
            spriteRenderer.sprite == null)
        {
            return 0f;
        }

        return spriteRenderer.sprite.bounds.size.x *
               Mathf.Abs(
                   spriteRenderer.transform.lossyScale.x
               );
    }

    private float GetSpriteWorldHeight(
        SpriteRenderer spriteRenderer)
    {
        if (spriteRenderer == null ||
            spriteRenderer.sprite == null)
        {
            return 0f;
        }

        return spriteRenderer.sprite.bounds.size.y *
               Mathf.Abs(
                   spriteRenderer.transform.lossyScale.y
               );
    }
}
