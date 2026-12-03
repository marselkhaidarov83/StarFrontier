using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class EquipmentInfoWindow2A
{
    private readonly RectTransform _screen;
    private RectTransform _infoWindow, _infoHeading;
    private Image _infoOverlay, _infoPicture, _infoDurabilityTrack, _infoDurabilityFill;
    private ScrollRect _infoScroll;
    private TMP_Text _infoTitle, _infoText, _infoDurability, _infoTradeLabel;
    private Button _infoClose, _infoTrade;
    private string _infoKey;
    public string ItemKey => _infoKey;
    public bool IsOpen => _infoOverlay != null && _infoOverlay.gameObject.activeSelf;

    public EquipmentInfoWindow2A(RectTransform screen, TMP_Text template, Action trade = null)
    {
        _screen = screen;
        var rootCanvas = screen.GetComponentInParent<Canvas>()?.rootCanvas;
        var host = rootCanvas != null ? (RectTransform)rootCanvas.transform : screen;
        _infoOverlay = ResearchPanelUi2A.Picture(host, "EquipmentModal", new Color(0, 0, 0, .75f));
        ResearchPanelUi2A.Stretch(_infoOverlay.rectTransform);
        _infoOverlay.raycastTarget = true;
        var canvas = _infoOverlay.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        if (rootCanvas != null) canvas.sortingLayerID = rootCanvas.sortingLayerID;
        canvas.sortingOrder = 100;
        _infoOverlay.gameObject.AddComponent<GraphicRaycaster>();

        var backdrop = ResearchPanelUi2A.Picture(_infoOverlay.transform, "CloseBackdrop", Color.clear);
        ResearchPanelUi2A.Stretch(backdrop.rectTransform);
        backdrop.raycastTarget = true;
        var closeBackdrop = backdrop.gameObject.AddComponent<Button>();
        closeBackdrop.transition = Selectable.Transition.None;
        closeBackdrop.navigation = new Navigation { mode = Navigation.Mode.None };
        closeBackdrop.onClick.AddListener(Close);

        var window = ResearchPanelUi2A.Picture(_infoOverlay.transform, "EquipmentWindow", MissionPanelStyle2A.CardBackground);
        MissionPanelStyle2A.Frame(window, MissionPanelStyle2A.CardAccent);
        _infoWindow = window.rectTransform;
        window.raycastTarget = true;
        var heading = ResearchPanelUi2A.Picture(_infoWindow, "Heading", MissionPanelStyle2A.CardBackground);
        MissionPanelStyle2A.Frame(heading, MissionPanelStyle2A.CardAccent);
        _infoHeading = heading.rectTransform;
        _infoTitle = ResearchPanelUi2A.Text(_infoHeading, template, "Title", string.Empty);
        _infoTitle.alignment = TextAlignmentOptions.Center;
        _infoTitle.textWrappingMode = TextWrappingModes.Normal;
        _infoClose = ResearchPanelUi2A.Button(_infoWindow, template, "Close", "×", out _);
        _infoClose.navigation = new Navigation { mode = Navigation.Mode.None };
        _infoClose.onClick.AddListener(Close);

        _infoScroll = ResearchPanelUi2A.Scroll(_infoWindow, "EquipmentDetails", false, out var content);
        content.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(16, 16, 12, 12);
        _infoPicture = ResearchPanelUi2A.Picture(content, "Image", Color.white);
        _infoPicture.preserveAspect = true;
        _infoPicture.gameObject.AddComponent<LayoutElement>().preferredHeight = 280;
        _infoText = ResearchPanelUi2A.Text(content, template, "EquipmentInfo", string.Empty);
        _infoText.gameObject.AddComponent<LayoutElement>();
        _infoText.alignment = TextAlignmentOptions.Center;
        _infoText.enableAutoSizing = false;
        _infoText.textWrappingMode = TextWrappingModes.Normal;
        _infoText.overflowMode = TextOverflowModes.Overflow;

        _infoDurabilityTrack = ResearchPanelUi2A.Picture(_infoWindow, "DurabilityTrack", MissionPanelStyle2A.Workspace);
        MissionPanelStyle2A.Frame(_infoDurabilityTrack, MissionPanelStyle2A.CardAccent);
        _infoDurabilityFill = ResearchPanelUi2A.Picture(_infoDurabilityTrack.transform, "Fill", MissionPanelStyle2A.ActionBackground);
        _infoDurability = ResearchPanelUi2A.Text(_infoDurabilityTrack.transform, template, "Durability", string.Empty);
        ResearchPanelUi2A.Stretch(_infoDurability.rectTransform);
        _infoDurability.alignment = TextAlignmentOptions.Center;
        if (trade != null)
        {
            _infoTrade = ResearchPanelUi2A.Button(_infoWindow, template, "Trade", string.Empty, out _infoTradeLabel);
            _infoTrade.onClick.AddListener(() => { if (IsOpen && _infoTrade.interactable) trade(); });
        }
        Close();
    }

    public void Open(MarketCardData2A item)
    {
        _infoKey = item.Key;
        Bind(item);
        _infoOverlay.gameObject.SetActive(true);
        _infoOverlay.transform.SetAsLastSibling();
        Layout();
        _infoScroll.StopMovement();
        _infoScroll.verticalNormalizedPosition = 1;
        UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(_infoClose.gameObject);
    }

    public void Bind(MarketCardData2A item)
    {
        _infoTitle.SetText(item.Title);
        _infoPicture.sprite = item.Icon;
        _infoPicture.gameObject.SetActive(item.Icon != null);
        _infoText.SetText(item.Info);
        _infoText.gameObject.SetActive(!string.IsNullOrWhiteSpace(item.Info));
        bool showDurability = item.MaximumDurability > 0;
        _infoDurabilityTrack.gameObject.SetActive(showDurability);
        _infoDurability.SetText($"Прочность: {item.CurrentDurability} / {item.MaximumDurability}");
        var fill = _infoDurabilityFill.rectTransform;
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(showDurability ? Mathf.Clamp01((float)item.CurrentDurability / item.MaximumDurability) : 0, 1);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
    }

    public void Close()
    {
        if (_infoOverlay == null) return;
        _infoKey = null;
        _infoOverlay.gameObject.SetActive(false);
        var events = UnityEngine.EventSystems.EventSystem.current;
        if (events != null && events.currentSelectedGameObject != null &&
            events.currentSelectedGameObject.transform.IsChildOf(_infoOverlay.transform))
            events.SetSelectedGameObject(null);
    }

    public void Dispose()
    {
        if (_infoOverlay != null && _infoOverlay.transform.parent != _screen)
            UnityEngine.Object.Destroy(_infoOverlay.gameObject);
    }

    public void SetTrade(string label, bool available)
    {
        if (_infoTrade == null) return;
        _infoTradeLabel.SetText(label);
        _infoTrade.interactable = available;
        MissionPanelStyle2A.Action(_infoTrade, available);
    }

    public void Layout()
    {
        const float header = 64;
        const float inset = 16;
        const float barHeight = 46;
        float buttonHeight = _infoTrade != null ? 64 : 0;
        var overlay = _infoOverlay.rectTransform.rect;
        float width = overlay.width * .94f;
        float maxHeight = overlay.height * .9f;
        if (width <= 0 || maxHeight <= 0) return;
        float barSpace = _infoDurabilityTrack.gameObject.activeSelf ? barHeight + 12 : 0;
        float footer = inset * 2 + buttonHeight + barSpace;
        var content = _infoScroll.content;
        var textHeight = _infoText.GetPreferredValues(_infoText.text, Mathf.Max(1, width - 2 * inset), 0).y;
        _infoText.GetComponent<LayoutElement>().preferredHeight = Mathf.Ceil(textHeight) + 8;
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        float body = Mathf.Min(LayoutUtility.GetPreferredHeight(content), Mathf.Max(0, maxHeight - header - footer));
        float height = header + body + footer;
        ResearchPanelUi2A.Place(_infoWindow, (overlay.width - width) / 2, (overlay.height - height) / 2, width, height);
        ResearchPanelUi2A.Place(_infoHeading, 0, 0, width, header);
        ResearchPanelUi2A.Place(_infoTitle.rectTransform, 74, 0, width - 148, header);
        ResearchPanelUi2A.Place((RectTransform)_infoClose.transform, width - 68, 10, 56, 48);
        ResearchPanelUi2A.Place((RectTransform)_infoScroll.transform, 0, header, width, body);
        ResearchPanelUi2A.Place(_infoDurabilityTrack.rectTransform, inset, header + body, width - 2 * inset, barHeight);
        if (_infoTrade != null)
            ResearchPanelUi2A.Place((RectTransform)_infoTrade.transform, inset, header + body + barSpace + inset,
                width - 2 * inset, buttonHeight);
    }
}
