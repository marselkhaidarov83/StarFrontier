using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class EquipmentInfoWindow2A
{
    private readonly RectTransform _screen;
    private RectTransform _infoWindow, _infoHeading;
    private readonly RectTransform _itemPreview;
    private readonly LayoutElement _previewLayout;
    private HullSlotPreview2A _hullSlots;
    private Image _infoOverlay, _infoPicture, _infoDurabilityTrack, _infoDurabilityFill;
    private EquipmentLevelStars2A _infoStars;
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
        StationPanelStyle2A.StylePopupBody(_infoTitle);
        _infoTitle.fontSizeMin = 32;
        _infoTitle.fontSize = _infoTitle.fontSizeMax = 54;
        _infoTitle.alignment = TextAlignmentOptions.Center;
        _infoClose = ResearchPanelUi2A.Button(_infoWindow, template, "Close", "×", out _);
        _infoClose.navigation = new Navigation { mode = Navigation.Mode.None };
        _infoClose.onClick.AddListener(Close);

        _infoScroll = ResearchPanelUi2A.Scroll(_infoWindow, "EquipmentDetails", false, out var content);
        content.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(16, 16, 12, 12);
        _itemPreview = ResearchPanelUi2A.Rect(content, "ItemPreview");
        _previewLayout = _itemPreview.gameObject.AddComponent<LayoutElement>();
        _infoPicture = ResearchPanelUi2A.Picture(_itemPreview, "Image", Color.white);
        _infoPicture.preserveAspect = true;
        _infoStars = EquipmentLevelStars2A.Create(_itemPreview);
        _infoText = ResearchPanelUi2A.Text(content, template, "EquipmentInfo", string.Empty);
        _infoText.gameObject.AddComponent<LayoutElement>();
        StationPanelStyle2A.StylePopupBody(_infoText, fitText: false);
        _infoText.overflowMode = TextOverflowModes.Overflow;

        _infoDurabilityTrack = ResearchPanelUi2A.Picture(_infoWindow, "DurabilityTrack", MissionPanelStyle2A.Workspace);
        MissionPanelStyle2A.Frame(_infoDurabilityTrack, MissionPanelStyle2A.CardAccent);
        _infoDurabilityFill = ResearchPanelUi2A.Picture(_infoDurabilityTrack.transform, "Fill", Color.white);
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
        var hull = item.HullConfig;
        var hullType = hull?.Hull?.Role switch
        {
            AllyRole2A.Ranger => "рейнджерский",
            AllyRole2A.Military => "военный",
            AllyRole2A.Trader => "торговый",
            AllyRole2A.Science => "научный",
            AllyRole2A.Medic => "медицинский",
            _ => null
        };
        _infoTitle.SetText(hullType == null ? item.Title : $"{item.Title} ({hullType})");
        _infoPicture.sprite = item.Icon;
        _infoPicture.gameObject.SetActive(item.Icon != null);
        _infoStars.SetLevel(item.Level, EquipmentLevelStars2A.LargeRowAreaHeight / 2f);
        if (hull != null)
        {
            _hullSlots ??= new HullSlotPreview2A(_itemPreview, _infoText);
            _hullSlots.Bind(hull);
        }
        else if (_hullSlots != null)
        {
            _hullSlots.Root.gameObject.SetActive(false);
        }
        _itemPreview.gameObject.SetActive(item.Icon != null || _infoStars.gameObject.activeSelf || hull != null);
        _infoText.SetText(item.Info);
        _infoText.gameObject.SetActive(!string.IsNullOrWhiteSpace(item.Info));
        _infoDurability.SetText($"Прочность: {item.CurrentDurability} / {item.MaximumDurability}");
        EquipmentCardIndicators2A.BindDurability(_infoDurabilityTrack, _infoDurabilityFill,
            item.CurrentDurability, item.MaximumDurability);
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
        const float inset = 16;
        const float barHeight = 46;
        float buttonHeight = _infoTrade != null ? 64 : 0;
        var overlay = _infoOverlay.rectTransform.rect;
        float width = overlay.width * .94f;
        float maxHeight = overlay.height * .9f;
        if (width <= 0 || maxHeight <= 0) return;
        bool showSlots = _hullSlots != null && _hullSlots.Root.gameObject.activeSelf;
        float header = showSlots ? 124 : 72;
        float barSpace = _infoDurabilityTrack.gameObject.activeSelf ? barHeight + 12 : 0;
        float footer = inset * 2 + buttonHeight + barSpace;
        var content = _infoScroll.content;
        LayoutPreview(Mathf.Max(0, width - 2 * inset), showSlots);
        var textHeight = _infoText.GetPreferredValues(_infoText.text, Mathf.Max(1, width - 2 * inset), 0).y;
        _infoText.GetComponent<LayoutElement>().preferredHeight = Mathf.Ceil(textHeight) + 8;
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        float body = Mathf.Min(LayoutUtility.GetPreferredHeight(content), Mathf.Max(0, maxHeight - header - footer));
        float height = header + body + footer;
        ResearchPanelUi2A.Place(_infoWindow, (overlay.width - width) / 2, (overlay.height - height) / 2, width, height);
        ResearchPanelUi2A.Place(_infoHeading, 0, 0, width, header);
        ResearchPanelUi2A.Place(_infoTitle.rectTransform, 74, 0, width - 148, header);
        ResearchPanelUi2A.Place((RectTransform)_infoClose.transform, width - 68, (header - 48) / 2, 56, 48);
        ResearchPanelUi2A.Place((RectTransform)_infoScroll.transform, 0, header, width, body);
        ResearchPanelUi2A.Place(_infoDurabilityTrack.rectTransform, inset, header + body, width - 2 * inset, barHeight);
        if (_infoTrade != null)
            ResearchPanelUi2A.Place((RectTransform)_infoTrade.transform, inset, header + body + barSpace + inset,
                width - 2 * inset, buttonHeight);
    }

    private void LayoutPreview(float width, bool showSlots)
    {
        float slotWidth = showSlots ? width * .54f : 0;
        float imageWidth = showSlots ? Mathf.Max(0, width - slotWidth - 16) : width;
        bool showPicture = _infoPicture.gameObject.activeSelf;
        float starsHeight = _infoStars.gameObject.activeSelf ? EquipmentLevelStars2A.LargeRowAreaHeight : 0;
        float gap = showPicture && starsHeight > 0 ? (showSlots ? 4 : 14) : 0;
        float imageHeight = showPicture ? (showSlots ? HullSlotPreview2A.Height - starsHeight - gap : 280) : 0;
        float starsTop = showSlots ? HullSlotPreview2A.Height - starsHeight : imageHeight + gap;
        var picture = _infoPicture.rectTransform;
        ResearchPanelUi2A.Place(picture, 0, 0, imageWidth, imageHeight);
        if (!showSlots)
        {
            // Image.preserveAspect uses the pivot to align the sprite inside its rectangle.
            picture.pivot = new Vector2(.5f, 1f);
            picture.anchoredPosition = new Vector2(imageWidth * .5f, 0f);
        }
        ResearchPanelUi2A.Place(_infoStars.rectTransform, 0, starsTop, imageWidth, starsHeight);
        if (showSlots) _hullSlots.Layout(width - slotWidth, slotWidth);
        _previewLayout.preferredHeight = Mathf.Max(starsTop + starsHeight, showSlots ? HullSlotPreview2A.Height : 0);
    }
}

internal sealed class HullSlotPreview2A
{
    private const float RowHeight = 44;
    private const float HeadingHeight = 50;
    private const float LegendHeight = 36;
    private const float WeaponsTop = HeadingHeight + ShipLoadoutRules.ComponentSlots * RowHeight;
    private const float LegendTop = WeaponsTop + RowHeight;
    internal const float Height = LegendTop + LegendHeight + 4;
    private static readonly Color32 UnavailableColor = new Color32(255, 166, 68, 255);

    private readonly TMP_Text _heading, _weapons, _legend;
    private readonly TMP_Text[] _moduleNames = new TMP_Text[ShipLoadoutRules.ComponentSlots];

    internal RectTransform Root { get; }

    internal HullSlotPreview2A(Transform parent, TMP_Text template)
    {
        var panel = ResearchPanelUi2A.Picture(parent, "HullSlots", MissionPanelStyle2A.Workspace);
        MissionPanelStyle2A.Frame(panel, MissionPanelStyle2A.CardAccent);
        Root = panel.rectTransform;
        _heading = Label(template, "SlotsHeading", "Слоты корпуса");
        for (int i = 0; i < _moduleNames.Length; i++)
            _moduleNames[i] = Label(template, "ModuleLabel" + i,
                HangarScreenController.SlotName(ShipLoadoutRules.FirstComponentSlot + i));
        _weapons = Label(template, "WeaponsLabel", string.Empty);
        _legend = Label(template, "AvailabilityLegend",
            $"Доступен    <color=#{ColorUtility.ToHtmlStringRGB(UnavailableColor)}>Недоступен</color>");
        _legend.fontSize = _legend.fontSizeMax = 30;
    }

    internal void Bind(HullConfig hull)
    {
        Root.gameObject.SetActive(true);
        for (int i = 0; i < _moduleNames.Length; i++)
            SetAvailability(_moduleNames[i], ShipLoadoutRules.Supports(hull.Hull, (ShipComponentSlot)i, hull));
        int weapons = ShipLoadoutRules.AvailableWeapons(hull.Hull, hull);
        _weapons.SetText($"Оружие: {weapons} из {ShipLoadoutRules.WeaponSlots}");
        SetAvailability(_weapons, weapons > 0);
    }

    internal void Layout(float x, float width)
    {
        const float inset = 10;
        ResearchPanelUi2A.Place(Root, x, 0, width, Height);
        ResearchPanelUi2A.Place(_heading.rectTransform, inset, 4, width - 2 * inset, HeadingHeight - 4);
        for (int i = 0; i < _moduleNames.Length; i++)
            ResearchPanelUi2A.Place(_moduleNames[i].rectTransform, inset, HeadingHeight + i * RowHeight,
                width - 2 * inset, RowHeight);
        ResearchPanelUi2A.Place(_weapons.rectTransform, inset, WeaponsTop, width - 2 * inset, RowHeight);
        ResearchPanelUi2A.Place(_legend.rectTransform, inset, LegendTop, width - 2 * inset, LegendHeight);
    }

    private TMP_Text Label(TMP_Text template, string name, string value)
    {
        var label = ResearchPanelUi2A.Text(Root, template, name, value);
        StationPanelStyle2A.StylePopupBody(label);
        label.fontSizeMin = 22;
        label.fontSize = label.fontSizeMax = 38;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        return label;
    }

    private static void SetAvailability(TMP_Text label, bool available) =>
        label.color = available ? Color.white : (Color)UnavailableColor;
}
