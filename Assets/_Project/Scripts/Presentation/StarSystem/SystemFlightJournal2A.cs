using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class SystemFlightJournal2A : MonoBehaviour
{
    private const string OpeningEntryId = "starting_path_opening_journal";
    private static readonly Color Accent = new(.50f, .88f, 1f);

    private Button _button;
    private TutorialButtonHint2A _openingHint;
    private GameObject _panel;
    private IGameSessionService _session;
    private GameRuntimeState _openedSession;
    private SimpleEventBus _events;
    private StartingPathService _startingPath;
    private IGameTimePauseScopeService _pauseScope;

    public void Initialize(Button galaxyButton, Sprite journalIcon, GameObject hudRoot, IGameSessionService session,
        SimpleEventBus events, StartingPathService startingPath, IGameTimePauseScopeService pauseScope)
    {
        if (_button != null || galaxyButton == null || hudRoot == null) return;
        _session = session;
        _events = events;
        _startingPath = startingPath;
        _pauseScope = pauseScope;
        _button = Instantiate(galaxyButton, galaxyButton.transform.parent, false);
        _button.name = "OpenFlightJournalButton";
        _button.transform.SetAsLastSibling();
        _button.onClick = new Button.ButtonClickedEvent();
        _button.onClick.AddListener(Toggle);
        var image = _button.GetComponent<Image>();
        image.sprite = journalIcon;
        image.preserveAspect = true;
        var rootCanvas = hudRoot.GetComponentInParent<Canvas>(true)?.rootCanvas;
        var template = rootCanvas?.GetComponentInChildren<TMP_Text>(true);
        _openingHint = new TutorialButtonHint2A(_button, template, "Бортовой журнал", roundBackdrop: true);
        RefreshHighlight();
        CreatePanel(rootCanvas != null ? rootCanvas.transform : hudRoot.transform, template);
        _events.Subscribe<SystemObjectsPanelRequestedEvent2A>(OnObjectsRequested);
        _events.Subscribe<SystemObjectsPanelCloseRequestedEvent2A>(OnPanelCloseRequested);
    }

    private void LateUpdate()
    {
        if (_openedSession != null)
        {
            if (!ReferenceEquals(_openedSession, _session.State))
                Close();
            else
            {
                FitMessageListToSafeArea();
                if (Mathf.Abs(_messageScroll.viewport.rect.width - _cardsWidth) > .5f ||
                    UiReadability2A.Percent != _cardsTextScale)
                    RefreshCards();
            }
        }
        RefreshHighlight();
    }

    private void RefreshHighlight() =>
        _openingHint?.SetVisible(_openedSession == null && _startingPath?.ShouldHighlightOpeningJournal == true);

    private void OnDestroy()
    {
        Close();
        if (_panel != null) Destroy(_panel);
        if (_button != null) _button.onClick.RemoveListener(Toggle);
        _events?.Unsubscribe<SystemObjectsPanelRequestedEvent2A>(OnObjectsRequested);
        _events?.Unsubscribe<SystemObjectsPanelCloseRequestedEvent2A>(OnPanelCloseRequested);
    }

    private void OnDisable() => Close();

    public void Close()
    {
        if (_openedSession == null) return;
        bool sameSession = ReferenceEquals(_openedSession, _session.State);
        _openedSession = null;
        if (_panel != null) _panel.SetActive(false);
        _pauseScope.EndJournalPause(restore: sameSession);
    }

    private void CloseAndContinue()
    {
        bool sameSession = _openedSession != null && ReferenceEquals(_openedSession, _session.State);
        Close();
        if (sameSession) _startingPath?.ObserveOpeningJournalClosed();
        RefreshHighlight();
    }

    private void OnObjectsRequested(SystemObjectsPanelRequestedEvent2A evt) => Close();
    private void OnPanelCloseRequested(SystemObjectsPanelCloseRequestedEvent2A evt) => Close();

    private void Toggle()
    {
        if (_openedSession != null)
        {
            CloseAndContinue();
            return;
        }

        if (_session.State?.Player == null) return;
        _events.Publish(new SystemObjectsPanelCloseRequestedEvent2A());
        _openedSession = _session.State;
        _pauseScope.BeginJournalPause();
        EnsureOpeningEntry(_openedSession.Player);
        _panel.SetActive(true);
        FitMessageListToSafeArea();
        Canvas.ForceUpdateCanvases();
        if (_category == FlightJournalCategory.Journal)
            _categoryScroll.horizontalNormalizedPosition = 1f;
        RefreshFilters();
        RefreshHighlight();
    }

    private void EnsureOpeningEntry(PlayerState player)
    {
        var path = player.StartingPath;
        if (path is not { Version: StartingPathState.CurrentVersion }) return;

        string text = StartingPathState.JournalEntry;
        if (path.SeenStory?.Contains(StartingPathStoryCue.ShipJournal) == true)
            text += "\n" + StartingPathState.JournalUnknownRoute;
        player.FlightJournal ??= new();
        var entry = player.FlightJournal.Find(message => message?.Id == OpeningEntryId);
        if (entry == null)
        {
            entry = new FlightJournalMessage { Id = OpeningEntryId, Category = FlightJournalCategory.Journal };
            player.FlightJournal.Add(entry);
        }
        if (entry.Text == text) return;
        entry.Text = text;
        RequestJournalSave();
    }

    private void Acknowledge(FlightJournalMessage message)
    {
        if (_openedSession == null || !ReferenceEquals(_openedSession, _session.State) || message.Acknowledged) return;
        message.Acknowledged = true;
        RequestJournalSave();
        RefreshCards();
    }

    private void RequestJournalSave() =>
        _events.PublishSafely(new SaveNeedEvent("flight_journal"), _ => { });

    private static void Place(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
