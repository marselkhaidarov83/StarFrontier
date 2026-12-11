using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class TutorialButtonHint2A
{
    private const float PulseDuration = .8f;
    private const int PulseCount = 2;
    private static readonly Color Accent = new(.50f, .88f, 1f);
    private static readonly Color BackdropColor = new(1f, .28f, .11f);

    private readonly Outline _outline;
    private readonly GameObject _hint;
    private readonly TutorialButtonBackdrop2A _backdrop;
    private readonly TMP_Text _label;
    private float _startedAt;

    public TutorialButtonHint2A(Button button, TMP_Text template, string text,
        bool aboveButton = false, bool roundBackdrop = false, float backdropScale = 1f, float sideLabelWidth = 276f, bool labelOnRight = false)
    {
        if (roundBackdrop && button.targetGraphic is Image image)
        {
            _backdrop = new TutorialButtonBackdrop2A(image, backdropScale);
        }
        else
        {
            _outline = button.gameObject.AddComponent<Outline>();
            _outline.effectDistance = new Vector2(8f, 8f);
            _outline.enabled = false;
        }

        var hint = ResearchPanelUi2A.Rect(button.transform, "TutorialHint");
        hint.anchorMin = hint.anchorMax = aboveButton ? Vector2.one : new Vector2(0f, .5f);
        hint.pivot = aboveButton ? Vector2.right : new Vector2(1f, .5f);
        hint.anchoredPosition = aboveButton ? new Vector2(0f, 12f) : new Vector2(-12f, 0f);
        hint.sizeDelta = aboveButton ? new Vector2(325f, 195f) : new Vector2(sideLabelWidth + 88f, 58f);

        float labelWidth = aboveButton ? 218f : sideLabelWidth;
        float labelHeight = aboveButton ? 74f : 58f;
        var border = ResearchPanelUi2A.Picture(hint, "LabelBorder", Accent);
        ResearchPanelUi2A.Place(border.rectTransform, 0f, 0f, labelWidth, labelHeight);
        var background = ResearchPanelUi2A.Picture(hint, "LabelBackground", new Color(.05f, .14f, .23f));
        ResearchPanelUi2A.Place(background.rectTransform, 2f, 2f, labelWidth - 4f, labelHeight - 4f);
        var label = ResearchPanelUi2A.Text(hint, template, "Label", text);
        _label = label;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontStyle = FontStyles.Bold;
        if (aboveButton)
        {
            label.fontSizeMin = 40f;
            label.fontSize = label.fontSizeMax = 52f;
        }
        ResearchPanelUi2A.Place(label.rectTransform, 12f, 2f, labelWidth - 24f, labelHeight - 4f);

        var arrow = TutorialTargetArrow2A.CreateArrow(hint, aboveButton ? 146f : 72f);
        arrow.anchorMin = arrow.anchorMax = Vector2.up;
        arrow.pivot = new Vector2(.5f, .5f);
        arrow.anchoredPosition = aboveButton ? new Vector2(248f, -122f) : new Vector2(labelWidth + 48f, -29f);
        if (aboveButton) arrow.localEulerAngles = new Vector3(0f, 0f, -51f);

        if (labelOnRight && !aboveButton)
        {
            hint.anchorMin = hint.anchorMax = new Vector2(1f, .5f);
            hint.pivot = new Vector2(0f, .5f);
            hint.anchoredPosition = new Vector2(12f, 0f);
            border.rectTransform.anchoredPosition += Vector2.right * 88f;
            background.rectTransform.anchoredPosition += Vector2.right * 88f;
            label.rectTransform.anchoredPosition += Vector2.right * 88f;
            arrow.anchoredPosition = new Vector2(40f, -29f);
            arrow.localEulerAngles = new Vector3(0f, 0f, 180f);
        }
        _hint = hint.gameObject;
        _hint.SetActive(false);
    }

    public void SetVisible(bool visible, string text = null)
    {
        if (visible && text != null && _label.text != text) _label.SetText(text);
        if (_hint.activeSelf != visible)
        {
            _hint.SetActive(visible);
            _backdrop?.SetVisible(visible);
            if (_outline != null) _outline.enabled = visible;
            _startedAt = Time.unscaledTime;
        }
        if (!visible) return;

        float elapsed = Time.unscaledTime - _startedAt;
        float pulse = elapsed < PulseDuration * PulseCount
            ? Mathf.Sin(Mathf.PI * Mathf.Repeat(elapsed / PulseDuration, 1f))
            : 0f;
        _backdrop?.Refresh(Color.Lerp(BackdropColor, new Color(1f, .52f, .18f), .5f * pulse));
        if (_outline != null)
            _outline.effectColor = new Color(Accent.r, Accent.g, Accent.b, .64f + .36f * pulse);
    }
}
