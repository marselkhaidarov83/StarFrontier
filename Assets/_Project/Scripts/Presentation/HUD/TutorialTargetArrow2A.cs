using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class TutorialTargetArrow2A
{
    private static readonly Color Highlight = new(.99f, .84f, .34f);
    private static readonly Color Border = new(.04f, .06f, .10f);
    private const float ArrowLength = 100f;
    private const float LabelHeight = 58f;
    private const float Gap = 12f;
    private readonly RectTransform _root;
    private readonly RectTransform _arrow;
    private readonly RectTransform _labelPanel;
    private readonly TMP_Text _label;
    private readonly GameObject _frame;
    private Selectable _target;
    private RectTransform _targetRect;
    private RectTransform _viewport;
    private RectTransform _labelAbove;
    private RectTransform _labelBelow;
    private Vector2 _direction;
    private float _horizontalOffset;
    private bool _fitLabelBesideTarget;
    private float _preferredLabelWidth;

    public TutorialTargetArrow2A(RectTransform parent, TMP_Text template, bool clickToSelect = false)
    {
        _root = ResearchPanelUi2A.Rect(parent, "TutorialHint");
        ResearchPanelUi2A.Stretch(_root);
        _arrow = CreateArrow(_root, ArrowLength);
        _labelPanel = ResearchPanelUi2A.Picture(_root, "LabelBackground", new Color(.05f, .14f, .23f)).rectTransform;
        var labelBackground = _labelPanel.GetComponent<Image>();
        MissionPanelStyle2A.Frame(labelBackground, new Color(.50f, .88f, 1f));
        if (clickToSelect)
        {
            labelBackground.raycastTarget = true;
            var button = _labelPanel.gameObject.AddComponent<Button>();
            button.targetGraphic = labelBackground;
            button.onClick.AddListener(() =>
            {
                if (_target is Button action && action.isActiveAndEnabled && action.IsInteractable())
                    action.onClick.Invoke();
            });
        }
        _label = ResearchPanelUi2A.Text(_labelPanel, template, "Label", string.Empty);
        _label.fontStyle = FontStyles.Bold;
        _label.alignment = TextAlignmentOptions.Center;
        _label.textWrappingMode = TextWrappingModes.NoWrap;
        ResearchPanelUi2A.Stretch(_label.rectTransform);
        _label.margin = new Vector4(12f, 2f, 12f, 2f);
        _frame = CreateFrame(parent);
        _frame.SetActive(false);
        _root.gameObject.SetActive(false);
    }

    public bool PointTo(Selectable target, RectTransform layer, RectTransform viewport, string label, Vector2 direction,
        float horizontalOffset = 0f, bool fitLabelBesideTarget = false, RectTransform labelAbove = null)
    {
        _target = target;
        return PointToRect(target != null ? (RectTransform)target.transform : null, layer, viewport, label, direction,
            horizontalOffset, fitLabelBesideTarget, labelAbove);
    }

    public bool PointToRect(RectTransform target, RectTransform layer, RectTransform viewport, string label, Vector2 direction,
        float horizontalOffset = 0f, bool fitLabelBesideTarget = false, RectTransform labelAbove = null,
        RectTransform labelBelow = null)
    {
        _labelAbove = labelAbove;
        _labelBelow = labelBelow;
        if (_targetRect == target) return false;
        _targetRect = target;
        _viewport = viewport;
        _direction = direction;
        _horizontalOffset = horizontalOffset;
        _fitLabelBesideTarget = fitLabelBesideTarget;
        _frame.SetActive(target != null);
        if (target != null)
        {
            _frame.transform.SetParent(target, false);
            _frame.transform.SetAsLastSibling();
            ResearchPanelUi2A.Stretch((RectTransform)_frame.transform);
            _root.SetParent(layer, false);
            _root.SetAsLastSibling();
            ResearchPanelUi2A.Stretch(_root);
            _label.SetText(label);
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            _preferredLabelWidth = _label.GetPreferredValues(label).x + 30f;
            _labelPanel.sizeDelta = Vector2.zero;
        }
        else _frame.transform.SetParent(_root, false);
        RefreshPosition();
        return true;
    }

    public void RefreshPosition()
    {
        if (_targetRect == null || !_targetRect.gameObject.activeInHierarchy)
        {
            _root.gameObject.SetActive(false);
            return;
        }

        var target = _targetRect;
        Vector2 min = _root.InverseTransformPoint(target.TransformPoint(target.rect.min));
        Vector2 max = _root.InverseTransformPoint(target.TransformPoint(target.rect.max));
        var bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        if (_viewport != null)
        {
            Vector2 viewportMin = _root.InverseTransformPoint(_viewport.TransformPoint(_viewport.rect.min));
            Vector2 viewportMax = _root.InverseTransformPoint(_viewport.TransformPoint(_viewport.rect.max));
            bounds = Rect.MinMaxRect(Mathf.Max(bounds.xMin, viewportMin.x), Mathf.Max(bounds.yMin, viewportMin.y),
                Mathf.Min(bounds.xMax, viewportMax.x), Mathf.Min(bounds.yMax, viewportMax.y));
            if (bounds.width <= 0f || bounds.height <= 0f)
            {
                _root.gameObject.SetActive(false);
                return;
            }
        }

        var area = _root.rect;
        float availableLabelWidth = _fitLabelBesideTarget && _direction == Vector2.right
            ? bounds.xMin - area.xMin - ArrowLength - 3f * Gap
            : area.width - 2f * Gap;
        float labelWidth = Mathf.Min(_preferredLabelWidth, Mathf.Max(30f, availableLabelWidth));
        if (!Mathf.Approximately(_labelPanel.sizeDelta.x, labelWidth))
        {
            bool wrap = labelWidth < _preferredLabelWidth;
            _label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            float labelHeight = wrap
                ? Mathf.Max(LabelHeight, _label.GetPreferredValues(_label.text, labelWidth - 24f, Mathf.Infinity).y + 10f)
                : LabelHeight;
            _labelPanel.sizeDelta = new Vector2(labelWidth, labelHeight);
        }
        Vector2 halfLabel = _labelPanel.sizeDelta * .5f;
        Vector2 direction = _direction;
        if (direction == Vector2.left && _labelBelow == null && bounds.xMax + ArrowLength + 3f * Gap + 2f * halfLabel.x > area.xMax)
            direction = Vector2.down;
        var targetEdge = bounds.center - Vector2.Scale(direction, bounds.size) * .5f;
        targetEdge.x += bounds.width * _horizontalOffset;
        _arrow.localPosition = targetEdge - direction * (Gap + ArrowLength * .5f);
        _arrow.localEulerAngles = new Vector3(0f, 0f, Vector2.SignedAngle(Vector2.right, direction));

        var labelCenter = targetEdge - direction * (2f * Gap + ArrowLength +
            Vector2.Dot(halfLabel, new Vector2(Mathf.Abs(direction.x), Mathf.Abs(direction.y))));
        if (_labelAbove != null && _labelAbove.gameObject.activeInHierarchy)
        {
            float labelFloor = _root.InverseTransformPoint(_labelAbove.TransformPoint(_labelAbove.rect.max)).y;
            labelCenter.y = Mathf.Max(labelCenter.y, labelFloor + Gap + halfLabel.y);
        }
        if (_labelBelow != null && _labelBelow.gameObject.activeInHierarchy)
        {
            Vector2 bottom = _root.InverseTransformPoint(_labelBelow.TransformPoint(
                new Vector2(_labelBelow.rect.center.x, _labelBelow.rect.yMin)));
            labelCenter = bottom - Vector2.up * (Gap + halfLabel.y);
        }
        labelCenter.x = Mathf.Clamp(labelCenter.x, area.xMin + halfLabel.x + Gap, area.xMax - halfLabel.x - Gap);
        labelCenter.y = Mathf.Clamp(labelCenter.y, area.yMin + halfLabel.y + Gap, area.yMax - halfLabel.y - Gap);
        _labelPanel.localPosition = labelCenter;
        _root.gameObject.SetActive(true);
    }

    public bool ContainsLabel(Vector2 point, Camera camera) => _root.gameObject.activeInHierarchy &&
        RectTransformUtility.RectangleContainsScreenPoint(_labelPanel, point, camera);

    private static GameObject CreateFrame(Transform parent)
    {
        var frame = ResearchPanelUi2A.Rect(parent, "TutorialFrame");
        ResearchPanelUi2A.Stretch(frame);
        CreateEdge(frame, "Top", Vector2.up, Vector2.one, new Vector2(0f, 7f));
        CreateEdge(frame, "Bottom", Vector2.zero, Vector2.right, new Vector2(0f, 7f));
        CreateEdge(frame, "Left", Vector2.zero, Vector2.up, new Vector2(7f, 0f));
        CreateEdge(frame, "Right", Vector2.right, Vector2.one, new Vector2(7f, 0f));
        return frame.gameObject;
    }

    internal static RectTransform CreateArrow(Transform parent, float length)
    {
        const float referenceLength = 146f;
        const float thickness = 12f;
        var color = new Color(.76f, .96f, 1f);
        var arrow = ResearchPanelUi2A.Rect(parent, "Arrow");
        arrow.sizeDelta = new Vector2(referenceLength, 42f);
        arrow.localScale = Vector3.one * (length / referenceLength);
        var stem = ResearchPanelUi2A.Picture(arrow, "Stem", color);
        ResearchPanelUi2A.Place(stem.rectTransform, 0f, 15f, referenceLength - 5f, thickness);
        var top = ResearchPanelUi2A.Picture(arrow, "Top", color);
        ResearchPanelUi2A.Place(top.rectTransform, referenceLength - 27f, -7f, 34f, thickness);
        top.rectTransform.localEulerAngles = new Vector3(0f, 0f, -45f);
        var bottom = ResearchPanelUi2A.Picture(arrow, "Bottom", color);
        ResearchPanelUi2A.Place(bottom.rectTransform, referenceLength - 35f, 41f, 34f, thickness);
        bottom.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
        return arrow;
    }

    private static void CreateEdge(RectTransform frame, string name, Vector2 min, Vector2 max, Vector2 size)
    {
        var edge = CreateStroke(frame, name, min, Vector2.zero, size);
        edge.anchorMax = max;
        edge.sizeDelta = size;
    }

    private static RectTransform CreateStroke(Transform parent, string name, Vector2 anchor, Vector2 offset, Vector2 size)
    {
        var image = ResearchPanelUi2A.Picture(parent, name, Highlight);
        var outline = image.gameObject.AddComponent<Outline>();
        outline.effectColor = Border;
        outline.effectDistance = new Vector2(3f, 3f);
        var rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = anchor;
        rect.anchoredPosition = offset;
        rect.sizeDelta = size;
        return rect;
    }
}
