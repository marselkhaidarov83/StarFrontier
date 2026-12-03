using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MarketCardView2A : MonoBehaviour
{
    private const float CardBandHeight = 60f;
    private const float TitleBandHeight = 90f;
    private const float GoodsPriceRowHeight = 54f;
    private const float ImageHorizontalPadding = 12f;
    private const float ImageVerticalPadding = 8f;

    private Image _background, _icon, _sizeBadge, _header, _footer;
    private TMP_Text _name, _quantity, _price, _size, _placeholder;
    private EquipmentCardIndicators2A _indicators;
    private bool _equipment, _hasCondition, _showPrice;
    private bool HasFooter => _equipment || _hasCondition;
    private MarketCardData2A _item;
    private bool _selected;
    private Vector2 _lastSize;
    public void Build(TMP_Text template, Action<string> select, Action<MarketCardData2A> showInfo,
        bool showPrice = true, Func<string, bool> canShowInfo = null)
    {
        _showPrice = showPrice;
        _background = gameObject.AddComponent<Image>(); _background.color = MissionPanelStyle2A.CardBackground;
        MissionPanelStyle2A.Frame(_background, MissionPanelStyle2A.CardAccent);
        var button = gameObject.AddComponent<Button>(); button.targetGraphic = _background;
        button.onClick.AddListener(() =>
        {
            if (_item == null) return;
            if (canShowInfo?.Invoke(_item.Key) ?? _selected) showInfo?.Invoke(_item);
            else select?.Invoke(_item.Key);
        });
        _header = ResearchPanelUi2A.Picture(transform, "CardHeader", new Color(
            MissionPanelStyle2A.CardBackground.r * .6f, MissionPanelStyle2A.CardBackground.g * .6f,
            MissionPanelStyle2A.CardBackground.b * .6f, .98f));
        _icon = ResearchPanelUi2A.Picture(transform, "ItemImage", Color.white);
        _icon.preserveAspect = true;
        ResearchPanelUi2A.Stretch(_icon.rectTransform);
        _icon.transform.SetAsFirstSibling();
        _placeholder = ResearchPanelUi2A.Text(transform, template, "Placeholder", ""); _placeholder.alignment = TextAlignmentOptions.Center;
        _placeholder.color = MissionPanelStyle2A.DisabledAccent;
        _name = ResearchPanelUi2A.Text(transform, template, "Name", ""); _name.alignment = TextAlignmentOptions.Center;
        _name.maxVisibleLines = 2; _name.overflowMode = TextOverflowModes.Ellipsis;
        _quantity = ResearchPanelUi2A.Text(transform, template, "Quantity", "");
        _quantity.alignment = TextAlignmentOptions.Right;
        _footer = ResearchPanelUi2A.Picture(transform, "CardFooter", _header.color);
        _price = ResearchPanelUi2A.Text(_footer.transform, template, "UnitPrice", "");
        _sizeBadge = ResearchPanelUi2A.Picture(transform, "CargoSizeBadge", MissionPanelStyle2A.Workspace);
        _size = ResearchPanelUi2A.Text(_sizeBadge.transform, template, "CargoSize", "");
        ResearchPanelUi2A.Stretch(_size.rectTransform); _size.alignment = TextAlignmentOptions.Center;
        _size.textWrappingMode = TextWrappingModes.NoWrap;
        foreach (var text in new[] { _name, _quantity, _price, _size, _placeholder })
        { text.fontSize = 30; text.fontSizeMax = 30; text.fontSizeMin = 26; }
        _name.fontSize = 34; _name.fontSizeMax = 34;
        _indicators = new EquipmentCardIndicators2A(transform);
        gameObject.AddComponent<LayoutElement>().preferredHeight = 300;
    }
    public void Bind(MarketCardData2A item, bool selected)
    {
        _item = item;
        _selected = selected;
        _equipment = item.Equipment || item.Component;
        _hasCondition = item.MaximumDurability > 0;
        _indicators.Bind(_equipment ? item.Level : 0, item.CurrentDurability, _equipment ? item.MaximumDurability : 0);
        GetComponent<LayoutElement>().preferredHeight = HasFooter ? 380 : 300;
        float bottomBandHeight = HasFooter ? CardBandHeight : GoodsPriceRowHeight;
        _icon.rectTransform.offsetMin = new Vector2(ImageHorizontalPadding, bottomBandHeight + _indicators.BottomInset + ImageVerticalPadding);
        _icon.rectTransform.offsetMax = new Vector2(-ImageHorizontalPadding, -TitleBandHeight - _indicators.TopInset - ImageVerticalPadding);
        _indicators.PlaceStars(bottomBandHeight);
        _footer.gameObject.SetActive(HasFooter && _showPrice);
        _price.transform.SetParent(HasFooter ? _footer.transform : transform, false);
        _price.gameObject.SetActive(_showPrice);
        _price.alignment = HasFooter ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
        _icon.sprite = item.Icon; _icon.enabled = item.Icon != null;
        _placeholder.gameObject.SetActive(item.Icon == null);
        _placeholder.SetText(item.Icon == null ? (_equipment ? "ОБОРУДОВАНИЕ" : "ТОВАР") : "");
        _name.SetText(item.Title);
        _name.color = Color.white;
        _quantity.gameObject.SetActive(!_equipment);
        _quantity.SetText(_equipment ? "" : item.Quantity + " ед.");
        if (_showPrice)
            _price.SetText(item.Locked ? "Задание" : item.Price > 0 ? item.Price.ToString("N0") + " кр." : "—");
        _sizeBadge.gameObject.SetActive(!item.Hull);
        _size.SetText(item.Hull ? string.Empty : item.CargoSize.ToString());
        _background.color = item.Level > 0
            ? Color.Lerp(MissionPanelStyle2A.CardBackground, item.LevelColor, selected ? .38f : .22f)
            : selected ? MissionPanelStyle2A.ActionBackground : MissionPanelStyle2A.CardBackground;
        _header.color = item.Level > 0
            ? Color.Lerp(MissionPanelStyle2A.CardBackground, item.LevelColor, .16f)
            : Color.Lerp(MissionPanelStyle2A.CardBackground, Color.black, .4f);
        _footer.color = _header.color;
        _background.GetComponent<Outline>().effectColor = selected ? Color.white : MissionPanelStyle2A.CardAccent;
        _icon.color = item.Quantity > 0 && !item.Locked ? Color.white : new Color(1, 1, 1, .35f);
        _quantity.color = item.Quantity > 0 && !item.Locked ? Color.white : MissionPanelStyle2A.DisabledAccent;
        Layout();
    }
    private void LateUpdate()
    { if (_background != null && ((RectTransform)transform).rect.size != _lastSize) Layout(); }
    private void Layout()
    {
        var root = (RectTransform)transform; _lastSize = root.rect.size;
        float w = root.rect.width, h = root.rect.height; if (w <= 0 || h <= 0) return;
        float titleTop = _indicators.TopInset;
        ResearchPanelUi2A.Place(_header.rectTransform, 0, 0, w, TitleBandHeight + titleTop);
        float badge = Mathf.Min(58f, w * .2f);
        float titleMargin = 8;
        ResearchPanelUi2A.Place(_name.rectTransform, titleMargin, titleTop + 3, w - 2 * titleMargin, TitleBandHeight - 6);
        float bodyCenter = h * .5f;
        ResearchPanelUi2A.Place(_placeholder.rectTransform, 12, bodyCenter - 24, w - 24, 48);
        float quantityWidth = Mathf.Max(0, (w - 32) * .36f);
        float quantityX = w - quantityWidth - 12;
        float badgeRight = _equipment ? w - 8 : quantityX - 4;
        float bottomBandHeight = HasFooter ? CardBandHeight : GoodsPriceRowHeight;
        ResearchPanelUi2A.Place(_sizeBadge.rectTransform, badgeRight - badge, h - (bottomBandHeight + 48f) / 2f, badge, 48);
        ResearchPanelUi2A.Place(_quantity.rectTransform, quantityX, h - bottomBandHeight, quantityWidth, 44);
        ResearchPanelUi2A.Place(_footer.rectTransform, 0, h - CardBandHeight, w, CardBandHeight);
        if (HasFooter) ResearchPanelUi2A.Place(_price.rectTransform, 8, 4, _item.Hull ? w - 16 : w - badge - 20, 52);
        else ResearchPanelUi2A.Place(_price.rectTransform, 12, h - GoodsPriceRowHeight, badgeRight - badge - 16, 44);
    }
}
