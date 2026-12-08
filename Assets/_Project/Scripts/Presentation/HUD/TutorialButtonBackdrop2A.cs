using UnityEngine;
using UnityEngine.UI;

internal sealed class TutorialButtonBackdrop2A
{
    private static Sprite _discSprite;
    private readonly Image _source;
    private readonly Image _disc;
    private readonly Image _icon;
    private readonly GameObject _root;

    public TutorialButtonBackdrop2A(Image source, float scale)
    {
        _source = source;
        var root = ResearchPanelUi2A.Rect(source.transform, "TutorialButtonBackdrop");
        root.SetAsFirstSibling();
        ResearchPanelUi2A.Stretch(root);
        root.localScale = new Vector3(scale, scale, 1f);
        _root = root.gameObject;

        _disc = ResearchPanelUi2A.Picture(root, "OrangeDisc", Color.white);
        _disc.sprite = GetDiscSprite();
        _disc.preserveAspect = true;
        _disc.rectTransform.anchorMin = new Vector2(-.02f, -.02f);
        _disc.rectTransform.anchorMax = new Vector2(1.02f, 1.02f);
        _disc.rectTransform.offsetMin = _disc.rectTransform.offsetMax = Vector2.zero;

        // Keep the icon above the disc even when the button sprite has an opaque background.
        _icon = ResearchPanelUi2A.Picture(root, "ButtonIcon", Color.white);
        ResearchPanelUi2A.Stretch(_icon.rectTransform);
        _root.SetActive(false);
    }

    public void SetVisible(bool visible) => _root.SetActive(visible);

    public void Refresh(Color color)
    {
        _disc.color = color;
        _icon.sprite = _source.overrideSprite ?? _source.sprite;
        _icon.preserveAspect = _source.preserveAspect;
        _icon.color = _source.color * _source.canvasRenderer.GetColor();
    }

    private static Sprite GetDiscSprite()
    {
        if (_discSprite != null) return _discSprite;

        const int size = 128;
        float radius = size * .5f - 1f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "TutorialDisc",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[size * size];
        Vector2 center = Vector2.one * (size - 1) * .5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float alpha = Mathf.Clamp01(radius + .5f - Vector2.Distance(new Vector2(x, y), center));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        texture.SetPixels32(pixels);
        _discSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * .5f, 100f, 0, SpriteMeshType.FullRect);
        texture.Apply(false, true);
        return _discSprite;
    }
}
