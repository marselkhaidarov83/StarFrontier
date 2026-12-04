using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class TutorialButtonHint2A
{
    private const float PulseDuration = .8f;
    private const int PulseCount = 2;
    private static readonly Color Accent = new(.50f, .88f, 1f);

    private readonly Outline _outline;
    private readonly GameObject _hint;
    private float _startedAt;

    public TutorialButtonHint2A(Button button, TMP_Text template, string text, bool aboveButton = false)
    {
        _outline = button.gameObject.AddComponent<Outline>();
        _outline.effectDistance = new Vector2(8f, 8f);
        _outline.enabled = false;

        var hint = ResearchPanelUi2A.Rect(button.transform, "TutorialHint");
        hint.anchorMin = hint.anchorMax = aboveButton ? Vector2.one : new Vector2(0f, .5f);
        hint.pivot = aboveButton ? Vector2.right : new Vector2(1f, .5f);
        hint.anchoredPosition = aboveButton ? new Vector2(0f, 12f) : new Vector2(-12f, 0f);
        hint.sizeDelta = aboveButton ? new Vector2(325f, 195f) : new Vector2(334f, 58f);

        float labelWidth = aboveButton ? 218f : 276f;
        float labelHeight = aboveButton ? 74f : 58f;
        var border = ResearchPanelUi2A.Picture(hint, "LabelBorder", Accent);
        ResearchPanelUi2A.Place(border.rectTransform, 0f, 0f, labelWidth, labelHeight);
        var background = ResearchPanelUi2A.Picture(hint, "LabelBackground", new Color(.05f, .14f, .23f));
        ResearchPanelUi2A.Place(background.rectTransform, 2f, 2f, labelWidth - 4f, labelHeight - 4f);
        var label = ResearchPanelUi2A.Text(hint, template, "Label", text);
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontStyle = FontStyles.Bold;
        if (aboveButton)
        {
            label.fontSizeMin = 40f;
            label.fontSize = label.fontSizeMax = 52f;
        }
        ResearchPanelUi2A.Place(label.rectTransform, 12f, 2f, labelWidth - 24f, labelHeight - 4f);

        var arrow = ResearchPanelUi2A.Rect(hint, "Arrow");
        arrow.anchorMin = arrow.anchorMax = Vector2.up;
        arrow.pivot = new Vector2(.5f, .5f);
        arrow.anchoredPosition = aboveButton ? new Vector2(248f, -122f) : new Vector2(309f, -29f);
        float arrowLength = aboveButton ? 146f : 42f;
        float thickness = aboveButton ? 12f : 4f;
        arrow.sizeDelta = new Vector2(arrowLength, 42f);
        if (aboveButton) arrow.localEulerAngles = new Vector3(0f, 0f, -51f);
        var color = aboveButton ? new Color(.76f, .96f, 1f) : Accent;
        var stem = ResearchPanelUi2A.Picture(arrow, "Stem", color);
        ResearchPanelUi2A.Place(stem.rectTransform, 0f, 21f - thickness * .5f, arrowLength - 5f, thickness);
        var top = ResearchPanelUi2A.Picture(arrow, "Top", color);
        ResearchPanelUi2A.Place(top.rectTransform, arrowLength - (aboveButton ? 27f : 14f),
            aboveButton ? -7f : 9f, aboveButton ? 34f : 17f, thickness);
        top.rectTransform.localEulerAngles = new Vector3(0f, 0f, -45f);
        var bottom = ResearchPanelUi2A.Picture(arrow, "Bottom", color);
        ResearchPanelUi2A.Place(bottom.rectTransform, arrowLength - (aboveButton ? 35f : 15f),
            aboveButton ? 41f : 30f, aboveButton ? 34f : 17f, thickness);
        bottom.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);

        _hint = hint.gameObject;
        _hint.SetActive(false);
    }

    public void SetVisible(bool visible)
    {
        if (_hint.activeSelf != visible)
        {
            _hint.SetActive(visible);
            _outline.enabled = visible;
            _startedAt = Time.unscaledTime;
        }
        if (!visible) return;

        float elapsed = Time.unscaledTime - _startedAt;
        float pulse = elapsed < PulseDuration * PulseCount
            ? Mathf.Sin(Mathf.PI * Mathf.Repeat(elapsed / PulseDuration, 1f))
            : 0f;
        var color = new Color(Accent.r, Accent.g, Accent.b, .64f + .36f * pulse);
        if (_outline.effectColor != color)
            _outline.effectColor = color;
    }
}
