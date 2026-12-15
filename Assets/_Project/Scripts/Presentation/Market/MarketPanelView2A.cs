using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Shared, pooled market layout for landed planets and stations. No data work in Update.</summary>
public sealed class MarketPanelView2A : MonoBehaviour
{
    private RectTransform _screen, _work, _left, _right, _groups, _categoryContent, _leftContent, _rightContent;
    private ScrollRect _kinds, _categories, _marketScroll, _ownedScroll;
    private RectTransform _kindContent;
    private GridLayoutGroup _grid;
    private TMP_Text _template, _buyInfo, _sellInfo, _ownedEmpty, _marketEmpty, _storageLabel, _transferLabel;
    private readonly List<Button> _kindButtons = new List<Button>(), _categoryButtons = new List<Button>();
    private readonly List<TMP_Text> _categoryLabels = new List<TMP_Text>();
    private readonly List<string> _categoryKeys = new List<string>();
    private readonly List<MarketCardView2A> _marketCards = new List<MarketCardView2A>(), _ownedCards = new List<MarketCardView2A>();
    private Button _cargo, _storage, _buy, _sell, _transfer, _minus, _plus, _maximum, _saleMinus, _salePlus, _saleMaximum, _minimum, _saleMinimum;
    private RectTransform _quantityPicker, _purchaseRow, _saleRow, _salePicker;
    private TMP_Text _quantityLabel, _buyLabel, _saleQuantityLabel, _sellLabel;
    private Action<string> _category, _leftSelect, _rightSelect;
    private Vector2 _lastSize;
    private Sprite _lastHero;
    private bool _equipmentVisible;
    private EquipmentInfoWindow2A _equipmentInfo;
    private TutorialTargetArrow2A _tutorialPurchaseHint;
    private bool _infoOwned;
    public Image Header { get; private set; }
    public bool IsReady => _screen != null && Header != null && _buy != null && _sell != null;
    public int MarketCardPoolCount => _marketCards.Count;
    public int OwnedCardPoolCount => _ownedCards.Count;

    private RectTransform _upgradeCaption;

    public void ShowUpgradeCaption(bool visible)
    {
        if (visible && _upgradeCaption == null)
        {
            _upgradeCaption = ResearchPanelUi2A.Popup(Header.transform, "UpgradeHint").rectTransform;
            _upgradeCaption.anchorMin = new Vector2(.08f, 1f);
            _upgradeCaption.anchorMax = new Vector2(.84f, 1f);
            _upgradeCaption.offsetMin = new Vector2(0f, -100f);
            _upgradeCaption.offsetMax = new Vector2(0f, -18f);
            var label = ResearchPanelUi2A.Text(_upgradeCaption, _template, "Label", "Купите оружие получше");
            ResearchPanelUi2A.Stretch(label.rectTransform);
            StationPanelStyle2A.StylePopupBody(label, fitText: false);
            label.margin = new Vector4(16f, 10f, 16f, 0f);
        }
        if (_upgradeCaption != null) _upgradeCaption.gameObject.SetActive(visible);
    }

    public void RefreshUpgradeFilter(MarketKindFilter2A kind)
    {
        var target = kind == MarketKindFilter2A.Weapons ? null : _kindButtons[(int)MarketKindFilter2A.Weapons];
        _tutorialPurchaseHint ??= new TutorialTargetArrow2A(_screen, _template);
        _tutorialPurchaseHint.PointTo(target, _screen, _kinds.viewport, "Выберите оружие", Vector2.down);
        if (target == null) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(_kindContent);
        _kinds.StopMovement();
        _kinds.horizontalNormalizedPosition = 1f;
        _tutorialPurchaseHint.RefreshPosition();
    }

    public void RefreshTutorialPurchase(bool active, MarketKindFilter2A kind, string foodId,
        IReadOnlyList<MarketCardData2A> offers, string selectedId, bool choosingQuantity)
    {
        Button target = null;
        RectTransform viewport = null;
        string label = null;
        if (active && kind != MarketKindFilter2A.Goods)
        {
            target = _kindButtons[(int)MarketKindFilter2A.Goods];
            viewport = _kinds.viewport;
            label = "Отфильтруйте товары";
        }
        else if (active && selectedId != foodId)
        {
            for (int i = 0; i < offers.Count; i++)
            {
                if (offers[i].Id != foodId) continue;
                target = _marketCards[i].GetComponent<Button>();
                viewport = _marketScroll.viewport;
                label = "Выберите продовольствие";
                break;
            }
        }
        else if (active && choosingQuantity)
        {
            target = _plus;
            label = "Выберите кол-во товара, но не больше, чем есть места в трюме";
        }
        else if (active && _buy.interactable)
        {
            target = _buy;
            label = "Купите товары";
        }

        if (target != null) _tutorialPurchaseHint ??= new TutorialTargetArrow2A(_screen, _template);
        _tutorialPurchaseHint?.PointTo(target, _screen, viewport, label, Vector2.down,
            horizontalOffset: target == _buy ? .26f : 0f);
        _tutorialPurchaseHint?.RefreshPosition();
    }

    public void RefreshTutorialSale(MarketKindFilter2A kind, string foodId, List<MarketCardData2A> owned,
        string selectedId, bool warehouse, bool categoryFiltered)
    {
        Button target;
        RectTransform viewport = null;
        string label;
        if (warehouse)
        {
            target = _cargo;
            label = "Откройте трюм";
        }
        else if (kind != MarketKindFilter2A.Goods)
        {
            target = _kindButtons[(int)MarketKindFilter2A.Goods];
            viewport = _kinds.viewport;
            label = "Выберите товары";
        }
        else if (selectedId != foodId)
        {
            int index = owned.FindIndex(item => item.Id == foodId);
            target = index >= 0 ? _ownedCards[index].GetComponent<Button>() : null;
            viewport = _ownedScroll.viewport;
            label = "Выберите продовольствие";
            if (target == null && categoryFiltered && _categoryButtons.Count > 0)
            {
                target = _categoryButtons[0];
                viewport = _categories.viewport;
                label = "Покажите все товары";
            }
        }
        else
        {
            target = _sell.interactable ? _sell : null;
            label = "Продайте продовольствие";
        }
        if (target != null) _tutorialPurchaseHint ??= new TutorialTargetArrow2A(_screen, _template);
        _tutorialPurchaseHint?.PointTo(target, _screen, viewport, label, Vector2.down,
            labelAbove: target == _sell ? _salePicker : null);
        _tutorialPurchaseHint?.RefreshPosition();
    }

    public void Build(TMP_Text template, Action<MarketKindFilter2A> kind, Action<string> category,
        Action<bool> storage, Action<string> leftSelect, Action<string> rightSelect, Action buy, Action sell, Action transfer, Action<int> quantityChanged = null, Action purchaseMax = null, Action<int> saleQuantityChanged = null, Action saleMax = null, Action purchaseMin = null, Action saleMin = null)
    {
        if (_screen != null) return;
        _template = template; _category = category; _leftSelect = leftSelect; _rightSelect = rightSelect;
        foreach (Transform child in transform) child.gameObject.SetActive(false);
        if (transform.parent is RectTransform) ResearchPanelUi2A.Stretch((RectTransform)transform);
        transform.SetAsFirstSibling();
        _screen = ResearchPanelUi2A.Rect(transform, "SharedMarketLayout"); ResearchPanelUi2A.Stretch(_screen);
        Header = ResearchPanelUi2A.Picture(_screen, "MarketIllustration", Color.white); Header.preserveAspect = true;
        _work = ResearchPanelUi2A.Picture(_screen, "MarketWorkspace", MissionPanelStyle2A.Workspace).rectTransform;
        _work.GetComponent<Image>().raycastTarget = true;
        _left = Panel(_work, "MarketInventory"); _right = Panel(_work, "PersonalInventory");
        _kinds = ResearchPanelUi2A.Scroll(_left, "KindFilters", true, out _kindContent);
        string[] labels = { "Товары", "Корпуса", "Оружие", "Модули", "Все" };
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i; var button = ResearchPanelUi2A.Button(_kindContent, template, "Kind_" + i, labels[i], out var kindLabel);
            kindLabel.textWrappingMode = TextWrappingModes.NoWrap;
            kindLabel.margin = new Vector4(8, 2, 8, 2);
            var kindSize = button.gameObject.AddComponent<LayoutElement>();
            kindSize.minHeight = 64; kindSize.preferredHeight = 64;
            kindSize.preferredWidth = Mathf.Max(170, kindLabel.GetPreferredValues(labels[i]).x * 1.2f + 36f);
            button.onClick.AddListener(() => kind((MarketKindFilter2A)index)); _kindButtons.Add(button);
        }
        // Change only visual order; the indexed list remains aligned with MarketKindFilter2A.
        _kindButtons[(int)MarketKindFilter2A.All].transform.SetAsFirstSibling();
        _categories = ResearchPanelUi2A.Scroll(_left, "CategoryFilters", true, out _categoryContent);
        _groups = (RectTransform)_categories.transform;
        _marketScroll = GridScroll(_left, out _leftContent);
        _grid = _leftContent.gameObject.AddComponent<GridLayoutGroup>(); _grid.spacing = new Vector2(14, 14);
        _grid.padding = new RectOffset(4, 4, 4, 12); _grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        _ownedScroll = ResearchPanelUi2A.Scroll(_right, "OwnedItems", false, out _rightContent);
        _cargo = ResearchPanelUi2A.Button(_right, template, "CargoTab", "Трюм", out _);
        _storage = ResearchPanelUi2A.Button(_right, template, "StorageTab", "Планета", out _storageLabel);
        _cargo.onClick.AddListener(() => storage(false)); _storage.onClick.AddListener(() => storage(true));
        _purchaseRow = ResearchPanelUi2A.Rect(_left, "PurchaseRow");
        _saleRow = ResearchPanelUi2A.Rect(_right, "SaleRow");
        _buyInfo = ResearchPanelUi2A.Text(_purchaseRow, template, "PurchaseSelection", "Выберите товар на рынке");
        _sellInfo = ResearchPanelUi2A.Text(_saleRow, template, "SaleSelection", string.Empty);
        _quantityPicker = CreateQuantityPicker(_purchaseRow, "PurchaseQuantity", quantityChanged, purchaseMax, purchaseMin,
            out _minus, out _plus, out _maximum, out _minimum, out _quantityLabel);
        _salePicker = CreateQuantityPicker(_saleRow, "SaleQuantity", saleQuantityChanged, saleMax, saleMin,
            out _saleMinus, out _salePlus, out _saleMaximum, out _saleMinimum, out _saleQuantityLabel);
        _buy = ResearchPanelUi2A.Button(_left, template, "Buy", "Купить за 0 кр", out _buyLabel); _buy.onClick.AddListener(() => buy());
        _sell = ResearchPanelUi2A.Button(_right, template, "Sell", "Продать за 0 кр", out _sellLabel); _sell.onClick.AddListener(() => sell());
        _transfer = ResearchPanelUi2A.Button(_right, template, "Transfer", "На склад", out _transferLabel); _transfer.onClick.AddListener(() => transfer());
        _marketEmpty = ResearchPanelUi2A.Text(_left, template, "MarketEmpty", "Нет предложений этого типа");
        _ownedEmpty = ResearchPanelUi2A.Text(_right, template, "OwnedEmpty", "Здесь пока пусто");
        foreach (var text in new[] { _buyInfo, _sellInfo, _marketEmpty, _ownedEmpty })
        { text.fontSize = 30; text.fontSizeMax = 30; text.fontSizeMin = 26; }
        _equipmentInfo = new EquipmentInfoWindow2A(_screen, template, () =>
        {
            var action = _infoOwned ? _sell : _buy;
            if (action.interactable) action.onClick.Invoke();
        });
        Layout();
    }
    private static ScrollRect GridScroll(Transform parent, out RectTransform content)
    {
        var host = ResearchPanelUi2A.Rect(parent, "AvailableItems");
        host.gameObject.AddComponent<Image>().color = Color.clear;
        var scroll = host.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        var viewport = ResearchPanelUi2A.Rect(host, "Viewport"); ResearchPanelUi2A.Stretch(viewport);
        viewport.gameObject.AddComponent<Image>().color = Color.clear; viewport.gameObject.AddComponent<RectMask2D>();
        content = ResearchPanelUi2A.Rect(viewport, "Content"); content.anchorMin = Vector2.up; content.anchorMax = Vector2.one;
        content.pivot = Vector2.up; content.offsetMin = content.offsetMax = Vector2.zero;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport; scroll.content = content; return scroll;
    }
    private static RectTransform Panel(Transform parent, string name)
    {
        var image = ResearchPanelUi2A.Picture(parent, name, MissionPanelStyle2A.CardBackground);
        MissionPanelStyle2A.Frame(image, MissionPanelStyle2A.CardAccent); return image.rectTransform;
    }
    public void ResetCategoryScroll()
    { if (_categories != null) { _categories.StopMovement(); _categories.horizontalNormalizedPosition = 0; } }
    public void ResetScrolls()
    {
        if (_marketScroll != null) { _marketScroll.StopMovement(); _marketScroll.verticalNormalizedPosition = 1; }
        if (_ownedScroll != null) { _ownedScroll.StopMovement(); _ownedScroll.verticalNormalizedPosition = 1; }
    }
    public void SetHeader(Sprite sprite)
    { Header.sprite = sprite; Header.enabled = sprite != null; Layout(); }
    public void SetFilters(MarketKindFilter2A kind, IReadOnlyList<KeyValuePair<string, string>> categories, string selected, bool warehouse, bool station)
    {
        for (int i = 0; i < _kindButtons.Count; i++) Highlight(_kindButtons[i], i == (int)kind);
        Highlight(_cargo, !warehouse); Highlight(_storage, warehouse); _storageLabel.SetText(station ? "Станция" : "Планета");
        _transferLabel.SetText(warehouse ? "В трюм" : "На склад");
        while (_categoryButtons.Count < categories.Count)
        {
            int index = _categoryButtons.Count;
            var button = ResearchPanelUi2A.Button(_categoryContent, _template, "Category_" + index, "", out var label);
            var size = button.gameObject.AddComponent<LayoutElement>(); size.minHeight = 64; size.preferredHeight = 64;
            button.onClick.AddListener(() => { if (index < _categoryKeys.Count) _category(_categoryKeys[index]); });
            _categoryButtons.Add(button); _categoryLabels.Add(label);
        }
        _categoryKeys.Clear();
        for (int i = 0; i < _categoryButtons.Count; i++)
        {
            bool visible = i < categories.Count; _categoryButtons[i].gameObject.SetActive(visible); if (!visible) continue;
            _categoryKeys.Add(categories[i].Key); _categoryLabels[i].SetText(categories[i].Value);
            _categoryLabels[i].textWrappingMode = TextWrappingModes.NoWrap;
            _categoryButtons[i].GetComponent<LayoutElement>().preferredWidth = Mathf.Max(170, _categoryLabels[i].GetPreferredValues(categories[i].Value).x + 48);
            Highlight(_categoryButtons[i], categories[i].Key == selected);
        }
    }
    private static void Highlight(Button button, bool selected)
    {
        button.GetComponent<Image>().color = selected ? MissionPanelStyle2A.ActionBackground : MissionPanelStyle2A.CardBackground;
        button.GetComponent<Outline>().effectColor = selected ? Color.white : MissionPanelStyle2A.CardAccent;
    }
    public void SetCards(IReadOnlyList<MarketCardData2A> market, IReadOnlyList<MarketCardData2A> owned, string selectedLeft, string selectedRight)
    {
        _equipmentVisible = false;
        foreach (var item in market) if (item.Equipment || item.MaximumDurability > 0) { _equipmentVisible = true; break; }
        Fill(_marketCards, _leftContent, market, selectedLeft, _leftSelect);
        Fill(_ownedCards, _rightContent, owned, selectedRight, _rightSelect);
        if (_equipmentInfo.ItemKey != null)
        {
            var item = FindCard(_infoOwned ? owned : market, _equipmentInfo.ItemKey);
            if (item == null || _equipmentInfo.ItemKey != (_infoOwned ? selectedRight : selectedLeft)) _equipmentInfo.Close();
            else _equipmentInfo.Bind(item);
        }
        _marketEmpty.gameObject.SetActive(market.Count == 0); _ownedEmpty.gameObject.SetActive(owned.Count == 0);
        Layout();
    }
    private void Fill(List<MarketCardView2A> pool, RectTransform parent, IReadOnlyList<MarketCardData2A> items, string selected, Action<string> select)
    {
        while (pool.Count < items.Count)
        {
            var rect = ResearchPanelUi2A.Rect(parent, "MarketCard_" + pool.Count);
            var view = rect.gameObject.AddComponent<MarketCardView2A>(); view.Build(_template, select, item => OpenInfo(item, pool == _ownedCards)); pool.Add(view);
        }
        for (int i = 0; i < pool.Count; i++)
        { pool[i].gameObject.SetActive(i < items.Count); if (i < items.Count) pool[i].Bind(items[i], items[i].Key == selected); }
    }
    private static MarketCardData2A FindCard(IReadOnlyList<MarketCardData2A> cards, string key)
    {
        foreach (var card in cards)
            if (card.Key == key) return card;
        return null;
    }

    private void OpenInfo(MarketCardData2A item, bool owned)
    {
        _infoOwned = owned;
        UpdateInfoTrade();
        _equipmentInfo.Open(item);
    }

    private void OnDisable() => _equipmentInfo?.Close();
    private void OnDestroy() => _equipmentInfo?.Dispose();

    private void UpdateInfoTrade()
    {
        var action = _infoOwned ? _sell : _buy;
        _equipmentInfo.SetTrade((_infoOwned ? _sellLabel : _buyLabel).text, action.interactable);
    }

    public void SetActions(string buyInfo, string sellInfo, bool canBuy, bool canSell, bool canTransfer)
    {
        bool showSaleInfo = !_salePicker.gameObject.activeSelf && !string.IsNullOrEmpty(sellInfo);
        bool saleInfoVisibilityChanged = _sellInfo.gameObject.activeSelf != showSaleInfo;
        _buyInfo.SetText(buyInfo); _sellInfo.SetText(sellInfo);
        _buyInfo.gameObject.SetActive(!_quantityPicker.gameObject.activeSelf && !string.IsNullOrEmpty(buyInfo));
        _sellInfo.gameObject.SetActive(showSaleInfo);
        SetButton(_buy, canBuy); SetButton(_sell, canSell); SetButton(_transfer, canTransfer);
        if (_equipmentInfo.ItemKey != null) UpdateInfoTrade();
        if (saleInfoVisibilityChanged) Layout();
    }
    private RectTransform CreateQuantityPicker(Transform parent, string name, Action<int> change, Action maximum, Action minimum,
        out Button minus, out Button plus, out Button max, out Button min, out TMP_Text label)
    {
        var root = ResearchPanelUi2A.Rect(parent, name);
        minus = ResearchPanelUi2A.Button(root, _template, "Minus", "−", out var minusLabel);
        plus = ResearchPanelUi2A.Button(root, _template, "Plus", "+", out var plusLabel);
        max = ResearchPanelUi2A.Button(root, _template, "Max", "Макс", out var maxLabel);
        min = ResearchPanelUi2A.Button(root, _template, "Min", "Мин", out var minLabel);
        foreach (var text in new[] { minusLabel, plusLabel, maxLabel, minLabel })
        {
            text.fontSize = text.fontSizeMax = 32f;
            text.fontSizeMin = 26f;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.margin = new Vector4(2, 1, 2, 1);
        }
        label = ResearchPanelUi2A.Text(root, _template, "Quantity", "0");
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = label.fontSizeMax = 34f; label.fontSizeMin = 26f;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        minus.onClick.AddListener(() => change?.Invoke(-1));
        plus.onClick.AddListener(() => change?.Invoke(1));
        max.onClick.AddListener(() => maximum?.Invoke());
        min.onClick.AddListener(() => minimum?.Invoke());
        root.gameObject.SetActive(false); return root;
    }
    private static void SetQuantity(RectTransform picker, TMP_Text label, Button minus, Button plus, Button max, Button min,
        bool goods, int quantity, int maximum)
    {
        picker.gameObject.SetActive(goods);
        label.SetText(Mathf.Max(1, quantity).ToString());
        SetButton(minus, goods && quantity > 1);
        SetButton(plus, goods && quantity < maximum);
        SetButton(max, goods && maximum > 0 && quantity < maximum);
        SetButton(min, goods && maximum > 0 && quantity > 1);
    }
    public void SetPurchase(bool goods, int quantity, int maximum, long totalPrice, string blockReason = null)
    {
        SetQuantity(_quantityPicker, _quantityLabel, _minus, _plus, _maximum, _minimum, goods, quantity, maximum);
        _buyLabel.SetText(blockReason ?? ("Купить за " + totalPrice.ToString("N0") + " кр")); Layout();
    }
    public void SetSale(bool goods, int quantity, int maximum, long totalPrice)
    {
        SetQuantity(_salePicker, _saleQuantityLabel, _saleMinus, _salePlus, _saleMaximum, _saleMinimum, goods, quantity, maximum);
        _sellLabel.SetText("Продать за " + totalPrice.ToString("N0") + " кр"); Layout();
    }
    private static float QuantityRowHeight(float width)
        => width - 28f >= 430f ? 72f : 132f;

    private static void LayoutQuantity(RectTransform row, RectTransform picker, TMP_Text info, float width, float y)
    {
        bool visible = picker.gameObject.activeSelf;
        float rowWidth = Mathf.Min(560f, Mathf.Max(0f, width - 28f));
        float rowHeight = QuantityRowHeight(width);
        ResearchPanelUi2A.Place(row, (width - rowWidth) / 2f, y, rowWidth, rowHeight);
        ResearchPanelUi2A.Place(picker, 0, 0, rowWidth, rowHeight);

        if (rowHeight == 72f)
        {
            const float gap = 8f;
            float usable = Mathf.Max(0, rowWidth - 4f * gap);
            float edge = usable * .23f, step = usable * .13f, number = usable * .28f;
            float x = 0f;
            ResearchPanelUi2A.Place((RectTransform)picker.Find("Min"), x, 4, edge, 64); x += edge + gap;
            ResearchPanelUi2A.Place((RectTransform)picker.Find("Minus"), x, 4, step, 64); x += step + gap;
            ResearchPanelUi2A.Place((RectTransform)picker.Find("Quantity"), x, 0, number, 72); x += number + gap;
            ResearchPanelUi2A.Place((RectTransform)picker.Find("Plus"), x, 4, step, 64); x += step + gap;
            ResearchPanelUi2A.Place((RectTransform)picker.Find("Max"), x, 4, edge, 64);
        }
        else
        {
            // The narrow inventory column needs two rows to keep all five controls readable.
            const float gap = 8f;
            float step = Mathf.Max(0f, rowWidth * .23f);
            float number = Mathf.Max(0f, rowWidth - 2f * step - 2f * gap);
            float edge = Mathf.Max(0f, (rowWidth - gap) / 2f);
            ResearchPanelUi2A.Place((RectTransform)picker.Find("Minus"), 0, 0, step, 60);
            ResearchPanelUi2A.Place((RectTransform)picker.Find("Quantity"), step + gap, 0, number, 60);
            ResearchPanelUi2A.Place((RectTransform)picker.Find("Plus"), rowWidth - step, 0, step, 60);
            ResearchPanelUi2A.Place((RectTransform)picker.Find("Min"), 0, 68, edge, 64);
            ResearchPanelUi2A.Place((RectTransform)picker.Find("Max"), edge + gap, 68, edge, 64);
        }

        info.gameObject.SetActive(!visible && !string.IsNullOrEmpty(info.text));
        info.alignment = TextAlignmentOptions.Center;
        ResearchPanelUi2A.Place(info.rectTransform, 0, 0, rowWidth, rowHeight);
    }
    private static void SetButton(Button button, bool enabled)
    { button.interactable = enabled; MissionPanelStyle2A.Action(button, enabled); }
    private void LateUpdate()
    {
        if (IsReady && (_lastSize != ((RectTransform)transform).rect.size || _lastHero != Header.sprite)) Layout();
        _tutorialPurchaseHint?.RefreshPosition();
    }
    private void Layout()
    {
        if (!IsReady) return;
        _lastSize = ((RectTransform)transform).rect.size; _lastHero = Header.sprite;
        float width = _lastSize.x, height = _lastSize.y;
        if (width <= 0 || height <= 0) return;
        float hero = Header.sprite != null && Header.sprite.rect.width > 0 ? width * Header.sprite.rect.height / Header.sprite.rect.width : width * 4f / 9f;
        hero = Mathf.Max(300f, hero);
        ResearchPanelUi2A.Place(Header.rectTransform, 0, 214, width, hero);
        ResearchPanelUi2A.Place(_work, 0, 214 + hero, width, Mathf.Max(0, height - 214 - hero - 212));
        float workHeight = Mathf.Max(0, height - 214 - hero - 212);
        float contentWidth = Mathf.Max(0, width - 54), left = contentWidth * .677f, right = contentWidth - left;
        float panelHeight = Mathf.Max(0, workHeight - 36);
        ResearchPanelUi2A.Place(_left, 18, 18, left, panelHeight);
        ResearchPanelUi2A.Place(_right, 36 + left, 18, right, panelHeight);
        ResearchPanelUi2A.Place((RectTransform)_kinds.transform, 10, 10, left - 20, 72);
        _kindContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 72f);
        ResearchPanelUi2A.Place(_groups, 10, 92, left - 20, 72);
        // Horizontal fitting controls width only; retain a real button-height content rectangle.
        _categoryContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 72f);
        float purchaseTop = panelHeight - 90f - QuantityRowHeight(left);
        float transferTop = panelHeight - 140f;
        bool showSaleRow = _salePicker.gameObject.activeSelf || !string.IsNullOrEmpty(_sellInfo.text);
        float saleTop = showSaleRow ? transferTop - 8f - QuantityRowHeight(right) : transferTop;
        ResearchPanelUi2A.Place((RectTransform)_marketScroll.transform, 10, 176, left - 20, Mathf.Max(0, purchaseTop - 176 - 8));
        ResearchPanelUi2A.Place((RectTransform)_ownedScroll.transform, 10, 176, right - 20, Mathf.Max(0, saleTop - 176 - 8));
        ResearchPanelUi2A.Place((RectTransform)_cargo.transform, 14, 14, right - 28, 64);
        ResearchPanelUi2A.Place((RectTransform)_storage.transform, 14, 94, right - 28, 64);
        LayoutQuantity(_purchaseRow, _quantityPicker, _buyInfo, left, purchaseTop);
        _saleRow.gameObject.SetActive(showSaleRow);
        if (showSaleRow)
            LayoutQuantity(_saleRow, _salePicker, _sellInfo, right, saleTop);
        ResearchPanelUi2A.Place((RectTransform)_buy.transform, 14, panelHeight - 82, left - 28, 68);
        ResearchPanelUi2A.Place((RectTransform)_transfer.transform, 14, transferTop, right - 28, 48);
        ResearchPanelUi2A.Place((RectTransform)_sell.transform, 14, panelHeight - 82, right - 28, 68);
        ResearchPanelUi2A.Place(_marketEmpty.rectTransform, 20, 188, left - 40, 80);
        ResearchPanelUi2A.Place(_ownedEmpty.rectTransform, 20, 188, right - 40, 80);
        if (_equipmentInfo.IsOpen) _equipmentInfo.Layout();
        _grid.constraintCount = left >= 820 ? 3 : 2;
        _grid.cellSize = new Vector2(Mathf.Max(80, (left - 28 - 14 * (_grid.constraintCount - 1)) / _grid.constraintCount), _equipmentVisible ? 380 : 300);
    }
}
