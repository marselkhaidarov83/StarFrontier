using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class StartingPathStoryView : MonoBehaviour
{
    internal const float PopupWidthFraction = .88f;
    private const float AwakeningImageSeconds = 3f;
    private const float CardPadding = 32f;
    internal const float RowGap = 16f;
    internal const float FooterGap = 28f;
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
    private RawImage _history;
    private TMP_Text _speaker;
    private TMP_Text _body;
    private Button _next;
    private TMP_Text _nextLabel;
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
        var shipRect = _faction.rectTransform;
        shipRect.anchorMin = shipRect.anchorMax = shipRect.pivot = new Vector2(.5f, 1f);
        _history = ResearchPanelUi2A.Rect(_card.transform, "HistoryScene").gameObject.AddComponent<RawImage>();
        _history.raycastTarget = false;
        _history.gameObject.SetActive(false);
        _speaker = ResearchPanelUi2A.Text(_card.transform, template, "Speaker", string.Empty);
        StationPanelStyle2A.StylePopupBody(_speaker, fitText: false);
        _speaker.alignment = TextAlignmentOptions.Top;
        _speaker.color = new Color(.50f, .88f, 1f);
        _body = ResearchPanelUi2A.Text(_card.transform, template, "Line", string.Empty);
        _body.richText = false;
        StationPanelStyle2A.StylePopupBody(_body, fitText: false);
        _next = ResearchPanelUi2A.Button(_card.transform, template, "NextStoryLine", "Далее", out _nextLabel);
        StationPanelStyle2A.StyleStoryButtonLabel(_nextLabel);
        _next.onClick.AddListener(Continue);
        _backdrop.gameObject.SetActive(false);
        _path.InitializeStory();
        Refresh();
    }

    private TutorialTargetArrow2A _trainingArrow;
    private RectTransform _trainingAnchor;
    private string _trainingLabel;
    private SystemPlayerThreatListHud2A _threatHud;
    private SystemPlayerWeaponListHud2A _weaponHud;
    private SystemTravelHudController _travelHud;
    private SystemCameraActionButtonsThreatPanelOffset2A _cameraButtons;
    private SystemSpaceLootViewController _drops;
    private bool _framedDrop;

    private void LateUpdate()
    {
        if (_systemCamera != null) RefreshTrainingHint();
        Refresh();
    }

    private void RefreshTrainingHint()
    {
        var hint = _path.GetBattleHint(_systemCamera.IsCombatMode);
        bool showMode = hint == StartingPathService.BattleHint.CombatMode;
        if (showMode && _cameraButtons == null)
            _cameraButtons = FindFirstObjectByType<SystemCameraActionButtonsThreatPanelOffset2A>();
        if (_cameraButtons != null) _cameraButtons.ShowTrainingCombatHint(showMode);
        if (_path.Step == StartingPathStep.TrainingCombat)
        {
            _framedDrop = false;
            switch (hint)
            {
                case StartingPathService.BattleHint.Enemy:
                    if (_threatHud == null) _threatHud = FindFirstObjectByType<SystemPlayerThreatListHud2A>(FindObjectsInactive.Include);
                    if (_threatHud != null)
                    {
                        var rows = _threatHud.TrainingRows(out string id);
                        if (PointAtLink(rows, id, "Нажмите на учебный беспилотник")) return;
                    }
                    break;
                case StartingPathService.BattleHint.Weapon:
                    if (_weaponHud == null) _weaponHud = FindFirstObjectByType<SystemPlayerWeaponListHud2A>(FindObjectsInactive.Include);
                    if (_weaponHud != null && PointAtLink(_weaponHud.TrainingRows(), null, "Выберите оружие")) return;
                    break;
                case StartingPathService.BattleHint.Step:
                    if (_travelHud == null) _travelHud = FindFirstObjectByType<SystemTravelHudController>(FindObjectsInactive.Include);
                    var step = _travelHud?.TutorialStepRect;
                    if (step != null && step.gameObject.activeInHierarchy)
                    {
                        PointAtBounds(step.TransformPoint(step.rect.min), step.TransformPoint(step.rect.max), "Нажмите для пошагового боя");
                        return;
                    }
                    break;
            }
        }
        else if (_path.Step == StartingPathStep.CollectTrainingLoot && _path.CurrentStory.Cue == default)
        {
            if (_drops == null) _drops = FindFirstObjectByType<SystemSpaceLootViewController>();
            var drop = _drops != null ? _drops.TrainingDrop(_path) : null;
            var camera = _systemCamera.TargetCamera;
            if (drop != null && camera != null)
            {
                Vector3 point = camera.WorldToScreenPoint(drop.transform.position);
                if (!_framedDrop && (point.x < Screen.width * .1f || point.x > Screen.width * .9f ||
                    point.y < Screen.height * .25f || point.y > Screen.height * .8f))
                    _framedDrop = _systemCamera.FocusOnLoot(drop.LootId);
                var layer = (RectTransform)transform;
                var canvas = GetComponentInParent<Canvas>().rootCanvas;
                var uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                float radius = drop.GetComponent<SpriteRenderer>().bounds.extents.x;
                Vector2 edge = camera.WorldToScreenPoint(drop.transform.position + camera.transform.right * radius);
                float size = Mathf.Max(8f, Vector2.Distance(point, edge));
                if (point.z > 0 && RectTransformUtility.ScreenPointToWorldPointInRectangle(layer,
                        (Vector2)point - Vector2.one * size, uiCamera, out var min) &&
                    RectTransformUtility.ScreenPointToWorldPointInRectangle(layer,
                        (Vector2)point + Vector2.one * size, uiCamera, out var max))
                {
                    PointAtBounds(min, max, "Нажмите дважды и запустите игру");
                    return;
                }
            }
        }
        if (_trainingLabel != null)
        {
            _trainingArrow.PointToRect(null, null, null, null, Vector2.zero);
            _trainingLabel = null;
        }
    }

    private bool PointAtLink(TMP_Text rows, string id, string label)
    {
        if (rows == null || !rows.isActiveAndEnabled) return false;
        if (rows.havePropertiesChanged) rows.ForceMeshUpdate();
        var info = rows.textInfo;
        for (int i = 0; i < info.linkCount; i++)
        {
            var link = info.linkInfo[i];
            string key = link.GetLinkID();
            if (id == null ? !key.StartsWith("weapon:", System.StringComparison.Ordinal) : key != id) continue;
            if (link.linkTextLength == 0) continue;
            int first = link.linkTextfirstCharacterIndex;
            var a = info.characterInfo[first];
            var b = info.characterInfo[first + link.linkTextLength - 1];
            var line = info.lineInfo[a.lineNumber];
            float right = b.lineNumber == a.lineNumber ? b.xAdvance : line.lineExtents.max.x;
            PointAtBounds(rows.transform.TransformPoint(a.origin, info.lineInfo[b.lineNumber].descender, 0f),
                rows.transform.TransformPoint(right, line.ascender, 0f), label);
            return true;
        }
        return false;
    }

    private void PointAtBounds(Vector3 min, Vector3 max, string label)
    {
        var layer = (RectTransform)transform;
        if (_trainingAnchor == null)
        {
            _trainingAnchor = ResearchPanelUi2A.Rect(layer, "TrainingHintBounds");
            _trainingAnchor.anchorMin = _trainingAnchor.anchorMax = _trainingAnchor.pivot = Vector2.one * .5f;
            _trainingArrow = new TutorialTargetArrow2A(layer, _body);
        }
        Vector2 a = layer.InverseTransformPoint(min);
        Vector2 b = layer.InverseTransformPoint(max);
        _trainingAnchor.localPosition = (a + b) * .5f;
        _trainingAnchor.sizeDelta = b - a + Vector2.one * 12f;
        if (_trainingLabel != label)
        {
            _trainingArrow.PointToRect(null, null, null, null, Vector2.zero);
            _trainingArrow.PointToRect(_trainingAnchor, layer, layer, label, Vector2.down);
            _trainingLabel = label;
        }
        _trainingArrow.RefreshPosition();
    }

    private void OnDestroy()
    {
        if (_systemCamera != null)
            _systemCamera.EndFirstJumpFrame();
    }

    private static bool IsFirstJumpDialog(StartingPathStoryCue cue) =>
        cue is StartingPathStoryCue.FirstJump or StartingPathStoryCue.TradePlanets;

    private static bool IsTopCaption(StartingPathStoryCue cue) =>
        cue is StartingPathStoryCue.ReconObject or StartingPathStoryCue.ReconReturnFlight or StartingPathStoryCue.TrainingApproach or StartingPathStoryCue.TrainingShieldDown;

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
        if (IsTopCaption(current.Cue))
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
        if (_shown.Cue is StartingPathStoryCue.TrainingActivated or StartingPathStoryCue.TrainingStepAdvice or
            StartingPathStoryCue.TrainingVictory or StartingPathStoryCue.TrophyRecovered) _gameTime?.SetPaused(true);
        if (_shown.Cue == StartingPathStoryCue.TrainingAbort && _path.Step == StartingPathStep.TrainingCombat &&
            _systemCamera?.IsCombatMode == true)
            _systemCamera.ReturnToShip();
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
        _nextLabel.SetText(_shown.Cue == StartingPathStoryCue.FreeFlight ? "Завершить обучение" : "Далее");
        _next.gameObject.SetActive(!caption);
        string body = line.Body;
        _speaker.SetText(line.Speaker);
        _speaker.gameObject.SetActive(!string.IsNullOrEmpty(line.Speaker));
        _body.SetText(body);
        Sprite illustration = null;
        if (!caption)
        {
            if (!string.IsNullOrEmpty(line.SpriteResource))
                illustration = Resources.Load<Sprite>(line.SpriteResource);
            else if (!string.IsNullOrEmpty(line.FactionImage))
                illustration = _path.StoryFactionImage(line.FactionImage);
        }
        _faction.sprite = illustration;
        _faction.gameObject.SetActive(illustration != null);
        ShowHistory(caption ? StartingPathStoryText.HistoryScene.None : line.History);
        FitCard(caption);
    }

    private void ShowHistory(StartingPathStoryText.HistoryScene scene)
    {
        int tile = (int)scene - 1;
        if (tile >= 0 && _history.texture == null)
            _history.texture = Resources.Load<Texture2D>("UI/starting_path_history");
        bool visible = tile >= 0 && _history.texture != null;
        _history.gameObject.SetActive(visible);
        if (!visible) return;

        // Atlas runs left to right from the top. Inset the UVs to avoid bleeding at the seams.
        const float inset = .002f;
        _history.uvRect = new Rect(tile % 2 * .5f + inset, (1 - tile / 2) * .5f + inset,
            .5f - 2f * inset, .5f - 2f * inset);
    }

    private void FitCard(bool caption)
    {
        _cardArea = _safe.rect.size;
        _textScale = UiReadability2A.Percent;
        if (_cardArea.x <= 0f || _cardArea.y <= 0f) return;

        bool factionCard = _faction.gameObject.activeSelf;
        _speaker.fontStyle = factionCard ? FontStyles.Bold : FontStyles.Normal;

        bool topCaption = IsTopCaption(_shown.Cue);
        var (width, padding, contentWidth, maxHeight, titleHeight, buttonHeight, reservedHeight, bodyHeight) =
            MeasureCard(_cardArea, _speaker, _body, caption);
        float room = Mathf.Max(0f, maxHeight - reservedHeight - bodyHeight - RowGap);
        float illustrationWidth = 0f;
        float illustrationHeight = 0f;
        if (factionCard)
        {
            float spriteAspect = _faction.sprite.rect.width / _faction.sprite.rect.height;
            bool wideIllustration = _shown.Cue is StartingPathStoryCue.Awakening or StartingPathStoryCue.AfterOpeningJournal
                or StartingPathStoryCue.FlightPracticeComplete or StartingPathStoryCue.FirstSignal
                or StartingPathStoryCue.StationSighted or StartingPathStoryCue.FirstContact or StartingPathStoryCue.Translation
                or StartingPathStoryCue.ShipJournal or StartingPathStoryCue.ShipGranted or StartingPathStoryCue.ShipEquipped
                or StartingPathStoryCue.FirstAssignment or StartingPathStoryCue.FirstCargoLoaded or StartingPathStoryCue.FirstMissionList
                or StartingPathStoryCue.FirstPlanet or StartingPathStoryCue.FirstPayment
                or StartingPathStoryCue.MarketAdvice or StartingPathStoryCue.TradeFuelAdvice or StartingPathStoryCue.FirstDeparture
                or StartingPathStoryCue.GalaxyMap or StartingPathStoryCue.FirstJump or StartingPathStoryCue.TradePlanets
                or StartingPathStoryCue.TradeSaleArrival or StartingPathStoryCue.TradeEpisodeEnding
                or StartingPathStoryCue.TradeProfit or StartingPathStoryCue.ReconDataReceived
                or StartingPathStoryCue.ReconReport or StartingPathStoryCue.TrainingBriefing
                or StartingPathStoryCue.TrainingActivated or StartingPathStoryCue.TrainingStepAdvice
                or StartingPathStoryCue.TrainingVictory or StartingPathStoryCue.TrainingAbort
                or StartingPathStoryCue.TrophyRecovered or StartingPathStoryCue.ServiceAdvice
                or StartingPathStoryCue.UpgradeAdvice or StartingPathStoryCue.UpgradePurchased
                or StartingPathStoryCue.UpgradeInstalled or StartingPathStoryCue.FreeFlight;
            if (_shown.Cue is StartingPathStoryCue.ReturnBriefing or StartingPathStoryCue.SectorBriefing)
                wideIllustration = spriteAspect > 1f && !string.IsNullOrEmpty(_pages[_shown.Page].SpriteResource);
            float aspect = wideIllustration ? spriteAspect : 1f;
            float heightLimit = wideIllustration ? maxHeight * .45f : Mathf.Min(360f, maxHeight * .34f);
            illustrationHeight = Mathf.Min(contentWidth / aspect, heightLimit, room);
            illustrationWidth = illustrationHeight * aspect;
            if (illustrationHeight > 0f) reservedHeight += illustrationHeight + RowGap;
        }
        float historyHeight = 0f;
        float historyWidth = 0f;
        if (_history.gameObject.activeSelf)
        {
            float aspect = (float)_history.texture.width / _history.texture.height;
            historyHeight = Mathf.Min(contentWidth / aspect, room);
            historyWidth = historyHeight * aspect;
            if (historyHeight > 0f) reservedHeight += historyHeight + RowGap;
        }

        var card = _card.rectTransform;
        if (topCaption)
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
        if (_history.gameObject.activeSelf)
        {
            ResearchPanelUi2A.Place(_history.rectTransform, (width - historyWidth) * .5f, top, historyWidth, historyHeight);
            if (historyHeight > 0f) top += historyHeight + RowGap;
        }
        if (titleHeight > 0f)
        {
            ResearchPanelUi2A.Place(_speaker.rectTransform, padding, top, contentWidth, titleHeight - RowGap);
            top += titleHeight;
        }
        if (factionCard)
        {
            _faction.rectTransform.anchoredPosition = new Vector2(0f, -top);
            _faction.rectTransform.sizeDelta = new Vector2(illustrationWidth, illustrationHeight);
            if (illustrationHeight > 0f) top += illustrationHeight + RowGap;
        }
        ResearchPanelUi2A.Place(_body.rectTransform, padding, top, contentWidth, bodyHeight);
        if (caption) return;

        top += bodyHeight + FooterGap;
        float buttonWidth = _shown.Cue == StartingPathStoryCue.FreeFlight ? contentWidth : (contentWidth - RowGap) / 2f;
        ResearchPanelUi2A.Place((RectTransform)_next.transform, (width - buttonWidth) / 2f, top, buttonWidth, buttonHeight);
    }

    internal static (float Width, float Padding, float ContentWidth, float MaxHeight, float TitleHeight,
        float ButtonHeight, float ReservedHeight, float BodyHeight) MeasureCard(
        Vector2 area, TMP_Text title, TMP_Text body, bool caption = false, float buttonHeightLimit = 88f)
    {
        float width = area.x * PopupWidthFraction;
        float padding = Mathf.Min(CardPadding, width * .06f);
        float contentWidth = width - 2f * padding;
        float maxHeight = area.y * .90f;
        float titleHeight = title.gameObject.activeSelf
            ? Mathf.Ceil(title.GetPreferredValues(title.text, contentWidth, 0f).y) + RowGap : 0f;
        float buttonHeight = caption ? 0f : Mathf.Min(buttonHeightLimit, maxHeight * .23f);
        float reservedHeight = 2f * padding + titleHeight + (caption ? 0f : buttonHeight + FooterGap);
        float bodyHeight = Mathf.Clamp(Mathf.Ceil(body.GetPreferredValues(body.text, contentWidth, 0f).y),
            1f, Mathf.Max(1f, maxHeight - reservedHeight));
        return (width, padding, contentWidth, maxHeight, titleHeight, buttonHeight, reservedHeight, bodyHeight);
    }

    private void Continue() => AdvanceCurrentLine(finish: _shown.Page >= _pages.Length - 1);

    private void AdvanceCurrentLine(bool finish)
    {
        bool startPractice = finish && _shown.Cue == StartingPathStoryCue.AfterOpeningJournal &&
            _path.Step == StartingPathStep.WakeUp && _path.CurrentStory == _shown;
        bool showNext = finish && _shown.Cue is (StartingPathStoryCue.FlightPracticeComplete or
            StartingPathStoryCue.FirstSignal or StartingPathStoryCue.StationSighted);
        bool openTutorialBoard = finish && _shown.Cue is (StartingPathStoryCue.TradeProfit or StartingPathStoryCue.TrainingBriefing) &&
            _path.CurrentStory == _shown;
        _path.AdvanceStory(_shown.Cue, _shown.Page, finish);
        if (openTutorialBoard)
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

    internal static void Place(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
