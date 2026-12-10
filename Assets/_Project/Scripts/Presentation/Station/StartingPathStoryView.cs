using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class StartingPathStoryView : MonoBehaviour
{
    private const float AwakeningImageSeconds = 3f;
    private const float CardPadding = 32f;
    private const float RowGap = 16f;
    private const float FooterGap = 28f;
    private const float TopHudGap = 14f;
    private static readonly Color SystemBackdrop = new(0f, 0f, 0f, .35f);
    private StartingPathService _path;
    private SystemCameraController2A _systemCamera;
    private IGameTimeService _gameTime;
    private (StartingPathStoryCue Cue, int Page) _shown;
    private StartingPathStoryText.StoryLine[] _pages;
    private Image _backdrop;
    private RawImage _awakeningImage;
    private Image _card;
    private Image _faction;
    private TMP_Text _speaker;
    private TMP_Text _body;
    private Button _next;
    private float _openedAt;
    private Rect _safePixels;
    private RectInt _screen;
    private RectTransform _safe;
    private RectTransform _topHud;
    private Vector2 _cardArea;
    private int _textScale;
    private bool _rangerStationFramed;
    private bool _rangerStationSelected;

    public static void Create(GameObject anchor, StartingPathService path, SystemCameraController2A systemCamera,
        IGameTimeService gameTime, RectTransform topHud = null)
    {
        if (anchor == null || path == null || path.Step is StartingPathStep.None or StartingPathStep.Completed) return;
        var canvas = anchor.GetComponentInParent<Canvas>(true)?.rootCanvas;
        if (canvas == null) return;
        var template = canvas.GetComponentInChildren<TMP_Text>(true);
        var root = ResearchPanelUi2A.Rect(canvas.transform, "StartingPathStory");
        ResearchPanelUi2A.Stretch(root);
        var layer = root.gameObject.AddComponent<Canvas>();
        layer.overrideSorting = true;
        layer.sortingOrder = 100;
        root.gameObject.AddComponent<GraphicRaycaster>();
        var view = root.gameObject.AddComponent<StartingPathStoryView>();
        view._systemCamera = systemCamera;
        view._gameTime = gameTime;
        view._topHud = topHud;
        view.Initialize(path, template, root);
    }

    private void Initialize(StartingPathService path, TMP_Text template, RectTransform root)
    {
        _path = path;
        _backdrop = ResearchPanelUi2A.Picture(root, "StoryBackdrop", Color.clear);
        ResearchPanelUi2A.Stretch(_backdrop.rectTransform);
        _awakeningImage = ResearchPanelUi2A.Rect(_backdrop.transform, "NewYearMemory").gameObject.AddComponent<RawImage>();
        ResearchPanelUi2A.Stretch(_awakeningImage.rectTransform);
        _awakeningImage.raycastTarget = false;
        _awakeningImage.gameObject.SetActive(false);
        _safe = ResearchPanelUi2A.Rect(_backdrop.transform, "StorySafeArea");
        _card = ResearchPanelUi2A.Popup(_safe, "StoryCard");
        _faction = ResearchPanelUi2A.Picture(_card.transform, "FactionImage", Color.white);
        _faction.preserveAspect = true;
        _speaker = ResearchPanelUi2A.Text(_card.transform, template, "Speaker", string.Empty);
        _speaker.color = new Color(.50f, .88f, 1f);
        _speaker.fontSizeMin = 30f;
        _speaker.fontSize = _speaker.fontSizeMax = 42f;
        _body = ResearchPanelUi2A.Text(_card.transform, template, "Line", string.Empty);
        _body.richText = false;
        StationPanelStyle2A.StylePopupBody(_body);
        _next = ResearchPanelUi2A.Button(_card.transform, template, "NextStoryLine", "Далее", out var nextLabel);
        StationPanelStyle2A.StyleStoryButtonLabel(nextLabel);
        _next.onClick.AddListener(Continue);
        _backdrop.gameObject.SetActive(false);
        _path.InitializeStory();
        Refresh();
    }

    private void LateUpdate() => Refresh();

    private void OnDestroy()
    {
        if (_systemCamera != null)
            _systemCamera.EndFirstJumpFrame();
    }

    private static bool IsFirstJumpDialog(StartingPathStoryCue cue) =>
        cue is StartingPathStoryCue.FirstJump or StartingPathStoryCue.TradePlanets;

    private static bool IsReconCaption(StartingPathStoryCue cue) =>
        cue is StartingPathStoryCue.ReconObject or StartingPathStoryCue.ReconReturnFlight;

    private void Refresh()
    {
        var current = _path.CurrentStory;
        if (current.Cue == StartingPathStoryCue.ReconReturnFlight && _path.ShouldHighlightReconReward)
        {
            _path.AdvanceStory(current.Cue, current.Page, finish: true);
            current = _path.CurrentStory;
        }
        if (!IsFirstJumpDialog(current.Cue))
            _systemCamera?.EndFirstJumpFrame();
        if (current.Cue == default || _path.Step == StartingPathStep.Completed)
        {
            if (_backdrop.gameObject.activeSelf) _backdrop.gameObject.SetActive(false);
            _shown = default;
            if (_path.ShouldHighlightRangerFlight)
                ShowRangerDeparture();
            return;
        }

        FitSafeArea();
        if (_shown != current)
        {
            if (current.Cue == StartingPathStoryCue.StationSighted && _path.PrepareRangerDeparture())
            {
                if (_gameTime != null && !_gameTime.IsPaused) return;
                ShowRangerDeparture();
                if (!_rangerStationSelected) return;
            }
            if (_shown.Cue != current.Cue) _pages = StartingPathStoryText.Pages(current.Cue, _path.StoryPlayerName);
            _shown = current;
            if (current.Page < 0 || current.Page >= _pages.Length)
            {
                AdvanceCurrentLine(finish: true);
                return;
            }
            ShowLine(_pages[current.Page]);
        }

        bool caption = StartingPathStoryText.IsCaption(current.Cue);
        if (_cardArea != _safe.rect.size || _textScale != UiReadability2A.Percent)
            FitCard(caption);
        if (IsReconCaption(current.Cue))
        {
            float top = -_safe.rect.height * .14f;
            if (_topHud != null)
            {
                var hudBottom = _topHud.TransformPoint(0f, _topHud.rect.yMin, 0f);
                top = Mathf.Min(0f, _safe.InverseTransformPoint(hudBottom).y - _safe.rect.yMax) - TopHudGap;
            }
            _card.rectTransform.anchoredPosition = new Vector2(0f, top);
        }
        if (IsFirstJumpDialog(current.Cue))
            _systemCamera?.FrameFirstJumpArrival(_card.rectTransform,
                holdPosition: current.Cue == StartingPathStoryCue.TradePlanets);

        float elapsed = Time.unscaledTime - _openedAt;
        if (_awakeningImage.gameObject.activeSelf)
        {
            float opacity = 1f - Mathf.Clamp01(elapsed / AwakeningImageSeconds);
            _awakeningImage.color = new Color(1f, 1f, 1f, opacity);
            if (opacity <= 0f)
            {
                _awakeningImage.gameObject.SetActive(false);
                _card.gameObject.SetActive(true);
            }
        }
        if (current.Cue == StartingPathStoryCue.Awakening && current.Page == 1)
            _backdrop.color = Color.Lerp(Color.black, SystemBackdrop, Mathf.Clamp01(elapsed / .8f));
        if (caption && elapsed >= Mathf.Clamp(2.2f + _pages[current.Page].Body.Length * .042f, 3f, 9f))
            Continue();
    }

    private void ShowRangerDeparture()
    {
        if (!_rangerStationFramed)
            _rangerStationFramed = _path.PrepareRangerDeparture() && _systemCamera?.FrameRangerStation() != false;
        if (!_rangerStationFramed || _rangerStationSelected) return;

        _rangerStationSelected = StationSelectableView2A.TrySelectStation(_path.RangerStationId);
    }

    private void ShowLine(StartingPathStoryText.StoryLine line)
    {
        _openedAt = Time.unscaledTime;
        bool caption = StartingPathStoryText.IsCaption(_shown.Cue);
        bool awakening = _shown.Cue == StartingPathStoryCue.Awakening;
        if (_shown.Cue == StartingPathStoryCue.AfterOpeningJournal && _path.Step == StartingPathStep.WakeUp)
            _gameTime?.SetPaused(true);
        if (_shown.Cue == StartingPathStoryCue.FlightPracticeComplete && _systemCamera != null &&
            _systemCamera.Mode is not (SystemCameraMode2A.FollowShip or SystemCameraMode2A.FramingFlightPractice))
            _systemCamera.FocusFlightPractice();
        bool firstPage = awakening && _shown.Page == 0;
        bool opening = awakening && _shown.Page < 2;
        _backdrop.gameObject.SetActive(true);
        _backdrop.raycastTarget = !caption;
        if (firstPage && _awakeningImage.texture == null)
            _awakeningImage.texture = Resources.Load<Texture2D>("UI/starting_path_new_year");
        _backdrop.color = caption ? Color.clear : opening ? Color.black : SystemBackdrop;
        bool showMemory = firstPage && _awakeningImage.texture != null;
        _awakeningImage.gameObject.SetActive(showMemory);
        if (showMemory)
        {
            _awakeningImage.color = Color.white;
            FitAwakeningImage();
        }
        _card.gameObject.SetActive(!showMemory);
        _next.gameObject.SetActive(!caption);
        string body = line.Body;
        if (_shown.Cue == StartingPathStoryCue.TrophyRecovered && _shown.Page == 2 && !_path.StoryShipDamaged)
            body = "Корабль цел. И теперь у меня есть трофеи. Интересно, насколько более мощным я смогу его сделать?";
        _speaker.SetText(line.Speaker);
        _speaker.gameObject.SetActive(!string.IsNullOrEmpty(line.Speaker));
        _body.SetText(body);
        var illustration = string.IsNullOrEmpty(line.FactionImage) ? null : _path.StoryFactionImage(line.FactionImage);
        _faction.sprite = illustration;
        _faction.gameObject.SetActive(illustration != null);
        FitCard(caption);
    }

    private void FitCard(bool caption)
    {
        _cardArea = _safe.rect.size;
        _textScale = UiReadability2A.Percent;
        if (_cardArea.x <= 0f || _cardArea.y <= 0f) return;

        bool reconCaption = IsReconCaption(_shown.Cue);
        float width = _cardArea.x * (reconCaption ? .76f : .88f);
        float padding = Mathf.Min(CardPadding, width * .06f);
        float contentWidth = width - 2f * padding;
        float maxHeight = _cardArea.y * .90f;
        float titleHeight = _speaker.gameObject.activeSelf
            ? Mathf.Ceil(_speaker.GetPreferredValues(_speaker.text, contentWidth, 0f).y) + RowGap : 0f;
        float imageHeight = _faction.gameObject.activeSelf ? Mathf.Min(180f, maxHeight * .23f) + RowGap : 0f;
        float buttonHeight = caption ? 0f : Mathf.Min(88f, maxHeight * .23f);
        float footerHeight = caption ? 0f : buttonHeight + FooterGap;
        float reservedHeight = 2f * padding + titleHeight + imageHeight + footerHeight;
        float bodyHeight = Mathf.Clamp(Mathf.Ceil(_body.GetPreferredValues(_body.text, contentWidth, 0f).y),
            1f, Mathf.Max(1f, maxHeight - reservedHeight));

        var card = _card.rectTransform;
        if (reconCaption)
        {
            card.anchorMin = card.anchorMax = new Vector2(.45f, 1f);
            card.pivot = new Vector2(.5f, 1f);
        }
        else
        {
            card.anchorMin = card.anchorMax = new Vector2(.5f, caption ? .05f : .5f);
            card.pivot = new Vector2(.5f, caption ? 0f : .5f);
        }
        card.anchoredPosition = Vector2.zero;
        card.sizeDelta = new Vector2(width, reservedHeight + bodyHeight);

        float top = padding;
        if (titleHeight > 0f)
        {
            ResearchPanelUi2A.Place(_speaker.rectTransform, padding, top, contentWidth, titleHeight - RowGap);
            top += titleHeight;
        }
        if (imageHeight > 0f)
        {
            ResearchPanelUi2A.Place(_faction.rectTransform, padding, top, contentWidth, imageHeight - RowGap);
            top += imageHeight;
        }
        ResearchPanelUi2A.Place(_body.rectTransform, padding, top, contentWidth, bodyHeight);
        if (caption) return;

        top += bodyHeight + FooterGap;
        float buttonWidth = (contentWidth - RowGap) / 2f;
        ResearchPanelUi2A.Place((RectTransform)_next.transform, (width - buttonWidth) / 2f, top, buttonWidth, buttonHeight);
    }

    private void Continue() => AdvanceCurrentLine(finish: _shown.Page >= _pages.Length - 1);

    private void AdvanceCurrentLine(bool finish)
    {
        bool startPractice = finish && _shown.Cue == StartingPathStoryCue.AfterOpeningJournal &&
            _path.Step == StartingPathStep.WakeUp && _path.CurrentStory == _shown;
        bool showNext = finish && _shown.Cue is (StartingPathStoryCue.FlightPracticeComplete or
            StartingPathStoryCue.FirstSignal or StartingPathStoryCue.StationSighted);
        bool openReconBoard = finish && _shown.Cue == StartingPathStoryCue.TradeProfit &&
            _path.CurrentStory == _shown;
        _path.AdvanceStory(_shown.Cue, _shown.Page, finish);
        if (openReconBoard)
            FindFirstObjectByType<PlanetController>(FindObjectsInactive.Include)?.OpenTutorialReconBoard();
        if (showNext) Refresh();
        if (!startPractice) return;

        Refresh();
        _systemCamera?.FocusFlightPractice();
        _gameTime?.SetPaused(false);
    }

    private void FitSafeArea()
    {
        var area = Screen.safeArea;
        int width = Screen.width, height = Screen.height;
        if (width <= 0 || height <= 0 || (area == _safePixels && _screen.width == width && _screen.height == height)) return;
        _safePixels = area;
        _screen = new RectInt(0, 0, width, height);
        Place(_safe, area.xMin / width, area.yMin / height, area.xMax / width, area.yMax / height);
        FitAwakeningImage();
    }

    private void FitAwakeningImage()
    {
        var texture = _awakeningImage.texture;
        if (texture == null || _screen.width <= 0 || _screen.height <= 0) return;
        float frameAspect = (float)_screen.width / _screen.height;
        float imageAspect = (float)texture.width / texture.height;
        float width = Mathf.Min(1f, frameAspect / imageAspect);
        float height = Mathf.Min(1f, imageAspect / frameAspect);
        _awakeningImage.uvRect = new Rect((1f - width) / 2f, (1f - height) / 2f, width, height);
    }

    private static void Place(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
