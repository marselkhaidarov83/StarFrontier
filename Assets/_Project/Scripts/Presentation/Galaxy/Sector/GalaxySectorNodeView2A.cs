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
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!_panoramaEnabled || sectorImage == null || !sectorImage.gameObject.activeInHierarchy)
            return;
        if (eventData.button != PointerEventData.InputButton.Left) return;
        float threshold = EventSystem.current != null ? EventSystem.current.pixelDragThreshold : 10f;
        if ((eventData.position - eventData.pressPosition).sqrMagnitude > threshold * threshold)
            return;
        bool show = !_showOpenedPanorama;
        if (transform.parent == null) return;
        foreach (var node in transform.parent.GetComponentsInChildren<GalaxySectorNodeView2A>(true))
        {
            if (!node._panoramaEnabled) continue;
            node._showOpenedPanorama = show;
            node.RefreshPanoramaVisibility();
        }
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