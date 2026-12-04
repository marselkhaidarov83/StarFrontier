using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class SystemFlightJournal2A
{
    private static readonly (FlightJournalCategory Category, string Label, float Width)[] Categories =
    {
        (FlightJournalCategory.Missions, "Миссии", 190f),
        (FlightJournalCategory.Trade, "Торговля", 205f),
        (FlightJournalCategory.Research, "Исследования", 270f),
        (FlightJournalCategory.Health, "Здоровье", 205f),
        (FlightJournalCategory.Journal, "Бортовой журнал", 320f)
    };

    private readonly Button[] _categoryButtons = new Button[Categories.Length];
    private FlightJournalCategory _category = FlightJournalCategory.Journal;
    private bool _activeOnly = true;
    private TMP_Text _template;
    private TMP_Text _emptyMessage;
    private Button _activeFilter;
    private Button _allFilter;
    private ScrollRect _categoryScroll;
    private ScrollRect _messageScroll;
    private RectTransform _messageContent;
    private float _cardsWidth;
    private int _cardsTextScale;

    private void CreatePanel(Transform hudRoot, TMP_Text template)
    {
        _template = template;
        var overlay = ResearchPanelUi2A.Picture(hudRoot, "SystemFlightJournalOverlay", new Color(0f, 0f, 0f, .35f));
        ResearchPanelUi2A.Stretch(overlay.rectTransform);
        overlay.raycastTarget = true;
        _panel = overlay.gameObject;
        var canvas = _panel.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 90;
        _panel.AddComponent<GraphicRaycaster>();
        _panel.SetActive(false);

        var card = ResearchPanelUi2A.Popup(overlay.transform, "SystemFlightJournalPanel");
        card.raycastTarget = true;
        Place(card.rectTransform, 0f, 0f, 1f, .80f);

        var title = ResearchPanelUi2A.Text(card.transform, template, "Title", "Бортовой журнал");
        title.color = Accent;
        title.fontSize = title.fontSizeMax = 42f;
        SetHeaderRow(title.rectTransform, 18f, 60f);
        title.rectTransform.offsetMax = new Vector2(-210f, -18f);
        var close = ResearchPanelUi2A.Button(card.transform, template, "CloseFlightJournal", "Закрыть", out _);
        var closeRect = (RectTransform)close.transform;
        closeRect.anchorMin = closeRect.anchorMax = Vector2.one;
        closeRect.pivot = Vector2.one;
        closeRect.anchoredPosition = new Vector2(-24f, -18f);
        closeRect.sizeDelta = new Vector2(174f, 60f);
        close.onClick.AddListener(CloseAndContinue);

        _categoryScroll = ResearchPanelUi2A.Scroll(card.transform, "ContentFilters", true, out var categoryContent);
        SetHeaderRow((RectTransform)_categoryScroll.transform, 90f, 72f);
        categoryContent.anchorMin = Vector2.zero;
        categoryContent.anchorMax = Vector2.up;
        categoryContent.offsetMin = categoryContent.offsetMax = Vector2.zero;
        for (int i = 0; i < Categories.Length; i++)
        {
            var (category, label, width) = Categories[i];
            var button = ResearchPanelUi2A.Button(categoryContent, template, category.ToString(), label, out _);
            button.gameObject.AddComponent<LayoutElement>().preferredWidth = width;
            button.onClick.AddListener(() =>
            {
                _category = category;
                RefreshFilters();
            });
            _categoryButtons[i] = button;
        }

        var stateRow = ResearchPanelUi2A.Rect(card.transform, "MessageFilters");
        SetHeaderRow(stateRow, 174f, 64f);
        _activeFilter = ResearchPanelUi2A.Button(stateRow, template, "Active", "Активные", out _);
        _allFilter = ResearchPanelUi2A.Button(stateRow, template, "All", "Все", out _);
        Place((RectTransform)_activeFilter.transform, 0f, 0f, .5f, 1f);
        Place((RectTransform)_allFilter.transform, .5f, 0f, 1f, 1f);
        ((RectTransform)_activeFilter.transform).offsetMax = new Vector2(-6f, 0f);
        ((RectTransform)_allFilter.transform).offsetMin = new Vector2(6f, 0f);
        _activeFilter.onClick.AddListener(() => SelectStatus(true));
        _allFilter.onClick.AddListener(() => SelectStatus(false));

        _messageScroll = ResearchPanelUi2A.Scroll(card.transform, "MessageList", false, out _messageContent);
        var listRect = (RectTransform)_messageScroll.transform;
        ResearchPanelUi2A.Stretch(listRect);
        listRect.offsetMin = new Vector2(24f, 24f);
        listRect.offsetMax = new Vector2(-24f, -254f);
        _emptyMessage = ResearchPanelUi2A.Text(listRect, template, "EmptyMessage", string.Empty);
        SetHeaderRow(_emptyMessage.rectTransform, 8f, 90f);
        StationPanelStyle2A.StylePopupBody(_emptyMessage);
    }

    private static void SetHeaderRow(RectTransform rect, float offset, float height)
    {
        rect.anchorMin = Vector2.up;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(24f, -offset - height);
        rect.offsetMax = new Vector2(-24f, -offset);
    }

    private void FitMessageListToSafeArea()
    {
        var listRect = (RectTransform)_messageScroll.transform;
        var overlay = (RectTransform)_panel.transform;
        float bottom = 24f + overlay.rect.height * Screen.safeArea.yMin / Mathf.Max(1f, Screen.height);
        if (!Mathf.Approximately(listRect.offsetMin.y, bottom))
            listRect.offsetMin = new Vector2(24f, bottom);
    }

    private void SelectStatus(bool activeOnly)
    {
        _activeOnly = activeOnly;
        RefreshFilters();
    }

    private void RefreshFilters()
    {
        for (int i = 0; i < Categories.Length; i++)
            StyleFilter(_categoryButtons[i], Categories[i].Category == _category);
        StyleFilter(_activeFilter, _activeOnly);
        StyleFilter(_allFilter, !_activeOnly);
        RefreshCards();
    }

    private static void StyleFilter(Button button, bool selected)
    {
        var image = (Image)button.targetGraphic;
        image.color = selected ? MissionPanelStyle2A.ActionBackground : MissionPanelStyle2A.CardBackground;
        MissionPanelStyle2A.Frame(image, selected ? Accent : new Color(.22f, .36f, .5f));
    }

    private void RefreshCards()
    {
        var entries = _openedSession?.Player?.FlightJournal;
        _cardsWidth = _messageScroll.viewport.rect.width;
        _cardsTextScale = UiReadability2A.Percent;

        for (int i = _messageContent.childCount - 1; i >= 0; i--)
        {
            var previous = _messageContent.GetChild(i).gameObject;
            previous.SetActive(false);
            Destroy(previous);
        }

        bool hasVisibleMessages = false;
        if (entries != null)
        {
            foreach (var message in entries)
            {
                if (message == null || message.Category != _category || (_activeOnly && message.Acknowledged))
                    continue;
                CreateMessageCard(message);
                hasVisibleMessages = true;
            }
        }
        _emptyMessage.SetText(_activeOnly ? "Нет активных сообщений." : "В этой категории пока нет сообщений.");
        _emptyMessage.gameObject.SetActive(!hasVisibleMessages);
        _messageScroll.StopMovement();
        _messageScroll.verticalNormalizedPosition = 1f;
    }

    private void CreateMessageCard(FlightJournalMessage message)
    {
        var card = ResearchPanelUi2A.Picture(_messageContent, "MessageCard", MissionPanelStyle2A.CardBackground);
        var body = ResearchPanelUi2A.Text(card.transform, _template, "Message", message.Text);
        body.richText = false;
        StationPanelStyle2A.StylePopupBody(body);
        float width = Mathf.Max(1f, _cardsWidth - 8f - 2f * 24f);
        float textHeight = Mathf.Max(54f, Mathf.Ceil(body.GetPreferredValues(message.Text, width, 0f).y));
        SetHeaderRow(body.rectTransform, 16f, textHeight);

        var layout = card.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = textHeight + 32f + (message.Acknowledged ? 0f : 70f);
        if (message.Acknowledged) return;

        var ok = ResearchPanelUi2A.Button(card.transform, _template, "Acknowledge", "ОК", out _);
        var okRect = (RectTransform)ok.transform;
        okRect.anchorMin = okRect.anchorMax = Vector2.right;
        okRect.pivot = Vector2.right;
        okRect.anchoredPosition = new Vector2(-24f, 16f);
        okRect.sizeDelta = new Vector2(120f, 58f);
        ok.onClick.AddListener(() => Acknowledge(message));
    }
}
