using UnityEngine;
using UnityEngine.UI;

internal sealed class EquipmentCardIndicators2A
{
    private readonly Image _track, _fill;
    private readonly EquipmentLevelStars2A _stars;
    private readonly float _starAreaHeight;

    public float TopInset => _track.gameObject.activeSelf ? 18f : 0f;
    public float BottomInset => _stars.gameObject.activeSelf ? _starAreaHeight + 6f : 0f;

    public EquipmentCardIndicators2A(Transform parent, float starAreaHeight = EquipmentLevelStars2A.RowAreaHeight)
    {
        _starAreaHeight = starAreaHeight;
        _track = ResearchPanelUi2A.Picture(parent, "DurabilityTrack", MissionPanelStyle2A.Workspace);
        var trackRect = _track.rectTransform;
        trackRect.anchorMin = Vector2.up;
        trackRect.anchorMax = Vector2.one;
        trackRect.offsetMin = new Vector2(8, -14);
        trackRect.offsetMax = new Vector2(-8, -5);
        _fill = ResearchPanelUi2A.Picture(trackRect, "Fill", Color.white);
        var fillRect = _fill.rectTransform;
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.up;
        fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;

        _stars = EquipmentLevelStars2A.Create(parent);
        var stars = _stars.rectTransform;
        stars.anchorMin = Vector2.zero;
        stars.anchorMax = Vector2.right;
        PlaceStars(0);
        Bind(0, 0, 0);
    }

    public void Bind(int level, int current, int maximum)
    {
        _stars.SetLevel(level, _starAreaHeight / 2f);
        BindDurability(_track, _fill, current, maximum);
    }

    internal static void BindDurability(Image track, Image fill, int current, int maximum)
    {
        track.gameObject.SetActive(maximum > 0);
        if (maximum <= 0) return;

        float fraction = Mathf.Clamp01((float)current / maximum);
        var fillRect = fill.rectTransform;
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = new Vector2(fraction, 1);
        fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
        fill.color = fraction < .2f ? new Color32(239, 81, 77, 255) :
            fraction <= .8f ? new Color32(244, 197, 62, 255) : new Color32(76, 207, 124, 255);
        track.color = Color.Lerp(MissionPanelStyle2A.Workspace, fill.color, .25f);
    }

    public void PlaceStars(float bottom)
    {
        _stars.rectTransform.offsetMin = new Vector2(8, bottom + 3f);
        _stars.rectTransform.offsetMax = new Vector2(-8, bottom + 3f + _starAreaHeight);
    }
}

[RequireComponent(typeof(CanvasRenderer))]
public sealed class EquipmentLevelStars2A : MaskableGraphic
{
    internal const float RowAreaHeight = 36f;
    internal const float LargeRowAreaHeight = 60f;
    private const int StarsPerRow = 5;
    private int _level;
    private float _maximumStep = RowAreaHeight / 2f;

    internal static EquipmentLevelStars2A Create(Transform parent)
    {
        var stars = ResearchPanelUi2A.Rect(parent, "LevelStars").gameObject.AddComponent<EquipmentLevelStars2A>();
        stars.color = new Color32(255, 207, 89, 255);
        stars.raycastTarget = false;
        return stars;
    }

    protected override void OnEnable()
    {
        // Cover cards already created before the dependency was declared.
        if (GetComponent<CanvasRenderer>() == null) gameObject.AddComponent<CanvasRenderer>();
        base.OnEnable();
    }

    internal void SetLevel(int level, float maximumStep = RowAreaHeight / 2f)
    {
        int count = Mathf.Clamp(level, 0, 2 * StarsPerRow);
        gameObject.SetActive(count > 0);
        if (count == _level && maximumStep == _maximumStep) return;
        _level = count;
        _maximumStep = maximumStep;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (_level == 0) return;
        Rect bounds = rectTransform.rect;
        int rows = _level > StarsPerRow ? 2 : 1;
        float step = Mathf.Min(bounds.width / StarsPerRow, bounds.height / 2f, _maximumStep);
        if (step <= 0) return;

        for (int row = 0; row < rows; row++)
        {
            int count = Mathf.Min(StarsPerRow, _level - row * StarsPerRow);
            float y = bounds.center.y + ((rows - 1) * .5f - row) * step;
            for (int star = 0; star < count; star++)
            {
                float x = bounds.center.x + (star - (count - 1) * .5f) * step;
                AddStar(mesh, new Vector2(x, y), step * .46f);
            }
        }
    }

    private void AddStar(VertexHelper mesh, Vector2 center, float radius)
    {
        const int corners = 10;
        int start = mesh.currentVertCount;
        mesh.AddVert(center, color, Vector2.zero);
        for (int i = 0; i < corners; i++)
        {
            float angle = Mathf.PI * (.5f - i / 5f);
            float length = i % 2 == 0 ? radius : radius * .44f;
            mesh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * length, color, Vector2.zero);
            mesh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % corners);
        }
    }
}
