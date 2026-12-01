using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class GalaxySectorNodeView2A : CustomMonoBehaviour, IPointerClickHandler
{
    [Header("Элементы")]
    [SerializeField] private SpriteRenderer sectorImage;
    [SerializeField] private TMP_Text sectorTitle;

    [Header("Слой отображения")]
    [SerializeField] private string sortingLayerName = "Default";

    [Header("Порядок отображения")]
    [SerializeField] private int closedImageOrder = 100;
    [SerializeField] private int closedTitleOrder = 101;
    [SerializeField] private int openedTitleOrder = -50;

    [Header("Прозрачность названия")]
    [SerializeField] private float openedTitleAlpha = 0.15f;
    [SerializeField] private float closedTitleAlpha = 0.9f;

    private SectorConfig _sectorConfig;
    private bool _isUnlocked;
    private bool _panoramaEnabled;
    private bool _showOpenedPanorama;
    private BoxCollider2D _panoramaCollider;
    private SpriteRenderer _panoramaTitlePlate;
    private static Sprite _titlePlateSprite;
    public SpriteRenderer SectorImageRenderer => sectorImage;
    public bool PanoramaEnabled => _panoramaEnabled;
    public int PanoramaOrder => _sectorConfig != null ? _sectorConfig.Order : 0;

    public void ConfigurePanorama(Sprite sprite)
    {
        if (sectorImage == null || _sectorConfig == null) return;
        if (sprite == null)
        {
            if (!_panoramaEnabled) return;
            _panoramaEnabled = false;
            _showOpenedPanorama = false;
            if (_panoramaCollider != null) _panoramaCollider.enabled = false;
            sectorImage.color = Color.white;
            if (_panoramaTitlePlate != null)
                _panoramaTitlePlate.gameObject.SetActive(false);
            ApplyImage(_sectorConfig, _isUnlocked);
            ApplyTitle(_sectorConfig, _isUnlocked);
            return;
        }

        _panoramaEnabled = true;
        sectorImage.sprite = sprite;
        if (_panoramaCollider == null)
        {
            _panoramaCollider = sectorImage.gameObject.AddComponent<BoxCollider2D>();
            _panoramaCollider.isTrigger = true;
        }
        _panoramaCollider.size = sprite.bounds.size;
        _panoramaCollider.offset = sprite.bounds.center;
        RefreshPanoramaVisibility();
    }

    private void RefreshPanoramaVisibility()
    {
        bool visible = !_isUnlocked || _showOpenedPanorama;
        sectorImage.color = new Color(1f, 1f, 1f, _isUnlocked ? 0.35f : 1f);
        sectorImage.sortingLayerName = sortingLayerName;
        sectorImage.sortingOrder = _isUnlocked ? -90 : closedImageOrder;
        sectorImage.gameObject.SetActive(visible);
        if (_panoramaCollider != null) _panoramaCollider.enabled = visible;
        RefreshPanoramaTitle(visible);
    }

    private void RefreshPanoramaTitle(bool visible)
    {
        if (sectorTitle == null) return;
        sectorTitle.gameObject.SetActive(visible);
        if (!visible) return;

        Color titleColor = _sectorConfig.SectorTitleColor;
        titleColor.a = closedTitleAlpha;
        sectorTitle.color = titleColor;
        // Open-sector labels remain below system icons and their labels (20+).
        // Closed labels and their plates stay above the opaque sector artwork.
        int titleOrder = _isUnlocked ? 15 : Mathf.Max(closedTitleOrder, closedImageOrder + 2);
        var titleRenderer = sectorTitle.GetComponent<Renderer>();
        if (titleRenderer != null)
        {
            titleRenderer.sortingLayerName = sortingLayerName;
            titleRenderer.sortingOrder = titleOrder;
        }

        if (_panoramaTitlePlate == null)
        {
            var plate = new GameObject("SectorTitlePlate");
            plate.transform.SetParent(sectorTitle.transform, false);
            _panoramaTitlePlate = plate.AddComponent<SpriteRenderer>();
            _panoramaTitlePlate.sprite = GetTitlePlateSprite();
            _panoramaTitlePlate.sharedMaterial = sectorImage.sharedMaterial;
        }
        _panoramaTitlePlate.gameObject.SetActive(true);
        _panoramaTitlePlate.sortingLayerName = sortingLayerName;
        _panoramaTitlePlate.sortingOrder = titleOrder - 1;
        sectorTitle.ForceMeshUpdate(true, true);
        Bounds bounds = sectorTitle.textBounds;
        if (bounds.size.x <= 0f || bounds.size.y <= 0f)
        {
            _panoramaTitlePlate.gameObject.SetActive(false);
            return;
        }
        float height = bounds.size.y * 1.65f;
        float width = bounds.size.x + height * 1.15f;
        Vector3 spriteSize = _panoramaTitlePlate.sprite.bounds.size;
        _panoramaTitlePlate.transform.localScale =
            new Vector3(width / spriteSize.x, height / spriteSize.y, 1f);
        _panoramaTitlePlate.transform.localPosition =
            new Vector3(bounds.center.x, bounds.center.y, 0f);
    }

    private static Sprite GetTitlePlateSprite()
    {
        if (_titlePlateSprite != null) return _titlePlateSprite;
        const int width = 256;
        const int height = 64;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.name = "SF07_SectorTitlePlate_Texture";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float dx = Mathf.Min(x, width - 1 - x);
                float dy = Mathf.Min(y, height - 1 - y);
                float edge = Mathf.Min(Mathf.Min(dx, dy), (dx + dy - 14f) * 0.7071068f);
                if (edge < 0f) continue;
                float coverage = Mathf.Clamp01(edge);
                Color32 color = edge < 2.4f
                    ? new Color32(81, 183, 231, 210)
                    : new Color32(5, 15, 33, 224);
                color.a = (byte)Mathf.RoundToInt(color.a * coverage);
                pixels[y * width + x] = color;
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        _titlePlateSprite = Sprite.Create(texture, new Rect(0, 0, width, height),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.zero, false);
        _titlePlateSprite.name = "SF07_SectorTitlePlate";
        return _titlePlateSprite;
    }

    public void PositionPanoramaTitle(Vector3 center)
    {
        if (sectorTitle == null) return;
        Vector3 position = sectorTitle.transform.position;
        position.x = center.x;
        position.y = center.y;
        sectorTitle.transform.position = position;
    }

    public static bool TryTogglePanorama(Transform root)
    {
        if (root == null) return false;
        var nodes = root.GetComponentsInChildren<GalaxySectorNodeView2A>(true);
        bool show = false;
        bool found = false;
        foreach (var node in nodes)
        {
            if (!node._panoramaEnabled || !node.isActiveAndEnabled) continue;
            show = !node._showOpenedPanorama;
            found = true;
            break;
        }
        if (!found) return false;
        foreach (var node in nodes)
        {
            if (!node._panoramaEnabled || !node.isActiveAndEnabled) continue;
            node._showOpenedPanorama = show;
            node.RefreshPanoramaVisibility();
        }
        return true;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!_panoramaEnabled || sectorImage == null || !sectorImage.gameObject.activeInHierarchy)
            return;
        if (eventData.button != PointerEventData.InputButton.Left) return;
        float threshold = EventSystem.current != null ? EventSystem.current.pixelDragThreshold : 10f;
        if ((eventData.position - eventData.pressPosition).sqrMagnitude > threshold * threshold)
            return;
        TryTogglePanorama(transform.parent);
    }

    public void Initialize(SectorConfig config, bool isUnlocked)
    {
        if (config == null)
            return;

        _sectorConfig = config;
        _isUnlocked = isUnlocked;

        transform.position = new Vector3(
            config.MapPosition.x,
            config.MapPosition.y,
            0f
        );

        // LogCustom("transform.localScale = " + transform.localScale);

        ApplyImage(config, isUnlocked);
        ApplyTitle(config, isUnlocked);
    }

    private void ApplyImage(SectorConfig config, bool isUnlocked)
    {
        if (sectorImage == null)
            return;

        sectorImage.sprite = config.SectorPreviewImage;
        sectorImage.gameObject.SetActive(!isUnlocked);

        sectorImage.sortingLayerName = sortingLayerName;
        sectorImage.sortingOrder = closedImageOrder;
    }

    private void ApplyTitle(SectorConfig config, bool isUnlocked)
    {
        if (sectorTitle == null)
            return;

        sectorTitle.gameObject.SetActive(!isUnlocked);
        sectorTitle.text = config.Description;

        RectTransform titleRect = sectorTitle.rectTransform;
        titleRect.localPosition = Vector3.zero;

        Color titleColor = config.SectorTitleColor;
        titleColor.a = isUnlocked ? openedTitleAlpha : closedTitleAlpha;
        sectorTitle.color = titleColor;

        Renderer titleRenderer = sectorTitle.GetComponent<Renderer>();

        if (titleRenderer != null)
        {
            titleRenderer.sortingLayerName = sortingLayerName;
            titleRenderer.sortingOrder = isUnlocked
                ? openedTitleOrder
                : closedTitleOrder;
        }
    }
}