using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class StartingPathUi : MonoBehaviour
{
    public const string BaseRequired = "Сначала состыкуйтесь с рейнджерской базой и получите корабль.";
    private const string RangerApproachMessage =
        "Сколько здесь кораблей… И, похоже, моё появление никого особенно не удивляет. Куда же меня занесло?";

    private StartingPathService _path;
    private GameObject _panel;
    private RectTransform _root;
    private RectTransform _topHud;
    private RectTransform _panelRect;
    private Button _flightPromptButton;
    private RawImage _translator;
    private Image _offeredShip;
    private TMP_Text _message;
    private TMP_Text _actionLabel;
    private Button _action;
    private Button _acceptTranslator;
    private TMP_InputField _callSign;
    private bool _inStation;
    private StartingPathStep _displayedStep;
    private bool _deliveryActive;
    private bool _landedAction;
    private bool _rangerApproach;
    private bool _restoreRangerRoute;
    private string _laterMessage;
    private string _sizedMessage;
    private Vector2 _sizedArea;
    private int _sizedTextScale;

    public static void CreateFlightPrompt(GameObject root, Button reference, StartingPathService path, RectTransform topHud) =>
        Create(root, reference, path, inStation: false, topHud: topHud);

    public static void CreateStationPanel(GameObject root, Button reference, StartingPathService path) =>
        Create(root, reference, path, inStation: true);

    private static void Create(GameObject root, Button reference, StartingPathService path, bool inStation,
        RectTransform topHud = null)
    {
        if (root == null || path == null || path.Step == StartingPathStep.None ||
            path.Step == StartingPathStep.Completed) return;

        var go = ResearchPanelUi2A.Rect(root.transform, inStation ? "StartingPathStation" : "StartingPathFlight");
        var view = go.gameObject.AddComponent<StartingPathUi>();
        view._topHud = topHud;
        var template = reference?.GetComponentInChildren<TMP_Text>(true);
        if (template == null) template = root.GetComponentInChildren<TMP_Text>(true);
        view.Initialize(go, template, path, inStation);
    }

    private void Initialize(RectTransform root, TMP_Text template, StartingPathService path, bool inStation)
    {
        _path = path;
        _inStation = inStation;
        _root = root;
        ResearchPanelUi2A.Stretch(root);

        var background = ResearchPanelUi2A.Popup(root, "Briefing");
        _panel = background.gameObject;
        _panelRect = background.rectTransform;
        background.raycastTarget = inStation;

        _message = ResearchPanelUi2A.Text(_panelRect, template, "Message", string.Empty);
        StationPanelStyle2A.StylePopupBody(_message);
        if (inStation)
        {
            _translator = ResearchPanelUi2A.Rect(_panelRect, "Translator").gameObject.AddComponent<RawImage>();
            _translator.raycastTarget = false;
            _translator.gameObject.SetActive(false);
            _offeredShip = ResearchPanelUi2A.Picture(_panelRect, "OfferedShip", Color.white);
            _offeredShip.preserveAspect = true;
            _offeredShip.gameObject.SetActive(false);
            _action = ResearchPanelUi2A.Button(_panelRect, template, "Confirm", string.Empty, out _actionLabel);
            StationPanelStyle2A.StyleStoryButtonLabel(_actionLabel);
            _action.onClick.AddListener(Confirm);
            _acceptTranslator = ResearchPanelUi2A.Button(_panelRect, template, "AcceptTranslator",
                "Согласиться", out var acceptLabel);
            StationPanelStyle2A.StyleStoryButtonLabel(acceptLabel);
            _acceptTranslator.onClick.AddListener(Confirm);
            _callSign = BuildCallSign(_panelRect, template);
        }
        else
        {
            _flightPromptButton = _panel.AddComponent<Button>();
            _flightPromptButton.targetGraphic = background;
            _flightPromptButton.transition = Selectable.Transition.None;
            _flightPromptButton.enabled = false;
            _flightPromptButton.onClick.AddListener(RestoreRangerRoute);
        }
        Refresh();
        FitPanel();
    }

    private static TMP_InputField BuildCallSign(RectTransform rect, TMP_Text template)
    {
        var input = ResearchPanelUi2A.Picture(rect, "CallSign", new Color(.09f, .16f, .23f));
        input.raycastTarget = true;
        var viewport = ResearchPanelUi2A.Rect(input.transform, "Viewport");
        Place(viewport, .04f, .04f, .96f, .96f);
        viewport.gameObject.AddComponent<RectMask2D>();
        var text = ResearchPanelUi2A.Text(viewport, template, "Value", string.Empty);
        ResearchPanelUi2A.Stretch(text.rectTransform);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.richText = false;
        text.enableAutoSizing = false;
        var hint = ResearchPanelUi2A.Text(viewport, template, "Hint", "Введите позывной");
        ResearchPanelUi2A.Stretch(hint.rectTransform);
        hint.alignment = TextAlignmentOptions.MidlineLeft;
        hint.color = new Color(.7f, .8f, .9f);
        var field = input.gameObject.AddComponent<TMP_InputField>();
        field.targetGraphic = input;
        field.textViewport = viewport;
        field.textComponent = text;
        field.placeholder = hint;
        field.characterLimit = 24;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.richText = false;
        return field;
    }

    private void LateUpdate()
    {
        Refresh();
        if (_panel.activeSelf && (_message.text != _sizedMessage || _root.rect.size != _sizedArea ||
            UiReadability2A.Percent != _sizedTextScale))
            FitPanel();
        if (_panel.activeSelf && _topHud != null && IsTopFlightPrompt())
            PositionPromptBelowHud();
    }

    private void FitPanel()
    {
        if (!_panel.activeSelf) return;
        _sizedMessage = _message.text;
        _sizedArea = _root.rect.size;
        _sizedTextScale = UiReadability2A.Percent;
        if (_sizedArea.x <= 0f || _sizedArea.y <= 0f) return;

        const float gap = 14f;
        bool centered = _inStation && (!_path.IsLaterStep || _landedAction);
        var actionButton = _displayedStep == StartingPathStep.AdaptLanguage ? _acceptTranslator : _action;
        bool showAction = actionButton != null && actionButton.gameObject.activeSelf;
        bool showInput = _callSign != null && _callSign.gameObject.activeSelf;
        bool topFlightPrompt = IsTopFlightPrompt();
        float width = _sizedArea.x * (topFlightPrompt ? .76f : centered ? .70f : .86f);
        float padding = Mathf.Min(24f, width * .06f);
        float contentWidth = width - 2f * padding;
        float maxHeight = _sizedArea.y * .60f;
        float controlHeight = Mathf.Min(76f, maxHeight * .24f);
        float imageWidth = width - 16f;
        bool showTranslator = _translator != null && _translator.gameObject.activeSelf;
        bool showShip = _offeredShip != null && _offeredShip.gameObject.activeSelf;
        float imageHeight = showTranslator
            ? Mathf.Min(imageWidth * _translator.texture.height / _translator.texture.width, maxHeight * .50f) : 0f;
        float shipWidth = 0f;
        if (showShip)
        {
            var spriteRect = _offeredShip.sprite.rect;
            float aspect = spriteRect.width / spriteRect.height;
            imageHeight = Mathf.Min(imageWidth / aspect, maxHeight * .36f);
            shipWidth = imageHeight * aspect;
        }
        float imageSpace = imageHeight > 0f ? imageHeight + gap : 0f;
        float reservedHeight = 2f * padding + imageSpace + (showInput ? controlHeight + gap : 0f) +
            (showAction ? controlHeight + gap : 0f);
        float textHeight = Mathf.Clamp(Mathf.Ceil(_message.GetPreferredValues(_sizedMessage, contentWidth, 0f).y),
            1f, Mathf.Max(1f, maxHeight - reservedHeight));

        _panelRect.anchorMin = _panelRect.anchorMax = topFlightPrompt && _topHud != null
            ? new Vector2(.45f, 1f)
            : new Vector2(.5f, centered ? .495f : .79f);
        _panelRect.pivot = new Vector2(.5f, centered ? .5f : 1f);
        _panelRect.anchoredPosition = Vector2.zero;
        _panelRect.sizeDelta = new Vector2(width, textHeight + reservedHeight);
        if (showTranslator)
        {
            ResearchPanelUi2A.Place(_translator.rectTransform, 8f, padding, imageWidth, imageHeight);
            float visibleHeight = imageHeight / imageWidth * _translator.texture.width / _translator.texture.height;
            _translator.uvRect = new Rect(0f, (1f - visibleHeight) * .5f, 1f, visibleHeight);
        }
        if (showShip)
            ResearchPanelUi2A.Place(_offeredShip.rectTransform, (width - shipWidth) * .5f, padding, shipWidth, imageHeight);
        float messageTop = padding + imageSpace;
        ResearchPanelUi2A.Place(_message.rectTransform, padding, messageTop, contentWidth, textHeight);
        float top = messageTop + textHeight + gap;
        if (showInput)
        {
            ResearchPanelUi2A.Place((RectTransform)_callSign.transform, padding, top, contentWidth, controlHeight);
            top += controlHeight + gap;
        }
        if (showAction)
            ResearchPanelUi2A.Place((RectTransform)actionButton.transform, padding, top, contentWidth, controlHeight);
    }

    private void PositionPromptBelowHud()
    {
        var hudBottom = _topHud.TransformPoint(0f, _topHud.rect.yMin, 0f);
        float y = _root.InverseTransformPoint(hudBottom).y - _root.rect.yMax - 14f;
        if (!Mathf.Approximately(_panelRect.anchoredPosition.y, y))
            _panelRect.anchoredPosition = new Vector2(0f, y);
    }

    private bool IsTopFlightPrompt() =>
        !_inStation && (_restoreRangerRoute || _rangerApproach ||
            _displayedStep is StartingPathStep.FirstDelivery or StartingPathStep.BuyTradeCargo or StartingPathStep.Recon ||
            StartingPathState.IsFlightPractice(_displayedStep));

    private void RestoreRangerRoute()
    {
        if (!_path.ShouldRestoreRangerRoute) return;

        var camera = FindFirstObjectByType<SystemCameraController2A>();
        if (_path.ShouldHighlightRangerFlight)
        {
            if (!_path.PrepareRangerDeparture()) return;

            camera?.FrameRangerStation();
            StationSelectableView2A.TrySelectStation(_path.RangerStationId);
        }
        else if (StationSelectableView2A.TrySelectStation(_path.RangerStationId) && _path.IsFlyingToRangerStation)
        {
            camera?.ReturnToShip();
        }
    }

    private void Refresh()
    {
        var step = _path.Step;
        bool atBase = _path.IsAtStartingBase;
        bool deliveryActive = step == StartingPathStep.FirstDelivery && _path.HasActiveFirstDelivery;
        bool later = _path.IsLaterStep;
        bool landedAction = later && _path.HasLandedAction;
        bool rangerApproach = !_inStation && _path.IsFlyingToRangerStation;
        bool restoreRangerRoute = !_inStation && _path.ShouldRestoreRangerRoute;
        bool visible = _inStation
            ? later || (atBase && step is (StartingPathStep.AdaptLanguage or StartingPathStep.RegisterCallSign or
                StartingPathStep.ReceiveShip))
            : !atBase && (later || rangerApproach || restoreRangerRoute || StartingPathState.IsFlightPractice(step) ||
                    step is StartingPathStep.PanCamera or StartingPathStep.ReturnCamera or
                        StartingPathStep.InstallWeapon ||
                    (step == StartingPathStep.FirstDelivery && !_path.ShouldGuideFirstDeliveryInSpace));
        visible = visible && _path.CurrentStory.Cue == default && step != StartingPathStep.SellTradeCargo &&
            !_path.IsAwaitingReconAcceptance && !_path.ShouldHighlightReconTakeoff && !_path.ShouldGuideReconInSpace &&
            !_path.IsFlyingToReconObject && !_path.IsReconReturnInSpace && !_path.ShouldHighlightReconReward &&
            !(_inStation && (_path.ShouldHighlightTutorialMarket || _path.ShouldHighlightTutorialRefuel));
        if (_panel.activeSelf != visible) _panel.SetActive(visible);
        if (!visible) { _displayedStep = StartingPathStep.None; return; }
        string currentMessage = later ? LaterMessage(step) : null;
        if (step == _displayedStep && deliveryActive == _deliveryActive &&
            landedAction == _landedAction && currentMessage == _laterMessage && rangerApproach == _rangerApproach &&
            restoreRangerRoute == _restoreRangerRoute) return;
        _displayedStep = step;
        _deliveryActive = deliveryActive;
        _landedAction = landedAction;
        _rangerApproach = rangerApproach;
        _restoreRangerRoute = restoreRangerRoute;
        _laterMessage = currentMessage;
        _sizedMessage = null;
        if (_flightPromptButton != null)
        {
            _flightPromptButton.enabled = restoreRangerRoute;
            _flightPromptButton.targetGraphic.raycastTarget = restoreRangerRoute;
        }
        if (_translator != null)
        {
            bool showTranslator = step == StartingPathStep.AdaptLanguage;
            if (showTranslator && _translator.texture == null)
                _translator.texture = Resources.Load<Texture2D>("UI/starting_path_translator");
            _translator.gameObject.SetActive(showTranslator && _translator.texture != null);
            _acceptTranslator.gameObject.SetActive(showTranslator);
            _offeredShip.sprite = step == StartingPathStep.ReceiveShip ? _path.OfferedRangerShipImage : null;
            _offeredShip.gameObject.SetActive(_offeredShip.sprite != null);
        }

        if (later)
        {
            _message.SetText(currentMessage);
            if (_inStation)
            {
                _panel.GetComponent<Image>().raycastTarget = landedAction;
                _callSign.gameObject.SetActive(false);
                _action.gameObject.SetActive(landedAction);
                _actionLabel.SetText(LaterButton(step));
                if (landedAction) _panel.transform.parent.SetAsLastSibling();
            }
            return;
        }

        if (!_inStation)
        {
            _message.SetText(step switch
            {
                StartingPathStep.FlyToPoint => "Нажмите на свободное место на карте звездной системы",
                StartingPathStep.ChangeCourse => "А ну как еще разок...",
                StartingPathStep.ThirdFlight => "Ха ха. Не дрейфь. Получается...",
                StartingPathStep.PanCamera => "Перетащите карту пальцем, чтобы сдвинуть камеру.",
                StartingPathStep.ReturnCamera => "Нажмите кнопку возврата камеры к кораблю.",
                StartingPathStep.FindRangerBase when restoreRangerRoute => "Летите на станцию",
                StartingPathStep.FindRangerBase when rangerApproach => RangerApproachMessage,
                StartingPathStep.InstallWeapon => "Установите выданное орудие из трюма в ангаре.",
                StartingPathStep.FirstDelivery => deliveryActive
                    ? "Доставьте груз на планету «" + _path.FirstDeliveryPlanetName + "». Сдайте его в разделе миссий."
                    : "Вернитесь на Пост Первопроходцев за первым поручением.",
                _ => string.Empty
            });
            return;
        }

        _panel.transform.parent.SetAsLastSibling();
        _panel.GetComponent<Image>().raycastTarget = true;
        _callSign.gameObject.SetActive(step == StartingPathStep.RegisterCallSign);
        _action.gameObject.SetActive(step != StartingPathStep.AdaptLanguage);
        _message.SetText(step switch
        {
            StartingPathStep.AdaptLanguage => "Речь незнакома. Представитель базы предлагает устройство языковой адаптации.\n\n" +
                "Что это такое? Переводчик? Надеюсь, они знают, что делают…",
            StartingPathStep.RegisterCallSign => "Теперь я понимаю их. Для регистрации нужен позывной.",
            StartingPathStep.ReceiveShip => "Старый корабль повреждён. База предлагает замену и стартовое снаряжение.",
            _ => string.Empty
        });
        _actionLabel.SetText(step switch
        {
            StartingPathStep.RegisterCallSign => "Представиться",
            StartingPathStep.ReceiveShip => "Согласиться на обмен",
            _ => string.Empty
        });
    }

    private string LaterMessage(StartingPathStep step) => step switch
    {
        StartingPathStep.BuyTradeCargo => "Откройте рынок на планете «" +
            _path.TradeOriginName + "» и купите «" + _path.CommodityName + "».",
        StartingPathStep.RefuelForFirstJump => "Заправьте корабль на планете «" + _path.TradeOriginName + "».",
        StartingPathStep.SellTradeCargo => "Продайте товар «" + _path.CommodityName + "» на рынке планеты «" +
            _path.TradeDestinationName + "» в системе «" + _path.TradeSystemName + "».",
        StartingPathStep.AcceptRecon => "Примите поручение «Неизвестный объект» на планете «" +
            _path.TradeDestinationName + "».",
        StartingPathStep.Recon => _path.ReconScanned
            ? "Данные об аппарате собраны. Сдайте отчёт на планете «" + _path.TradeDestinationName + "»."
            : _path.HasActiveRecon
                ? "Выберите миссию «Неизвестный объект» в списке миссий и приблизьтесь к аппарату для сканирования."
                : "Вернитесь на планету «" + _path.TradeDestinationName + "» и примите разведку повторно.",
        StartingPathStep.AcceptTraining => (_path.TrainingAttempts > 0
            ? "Тренировка остановлена, корабль и снаряжение сохранены. Вернитесь на планету для повтора. "
            : "Отчёт передан исследователям. На планете можно начать проверку боевой готовности. ") +
            "Нужно рабочее установленное орудие.",
        StartingPathStep.TrainingCombat => _path.DroneShieldDown
            ? "Щит беспилотника сбит. Продолжайте огонь и меняйте курс."
            : "Вылетите, выберите учебный беспилотник, назначьте орудие и войдите в дальность. Следите за щитом и корпусом.",
        StartingPathStep.CollectTrainingLoot => "Беспилотник уничтожен. Подлетите и соберите все четыре трофея захватом.",
        StartingPathStep.ServiceShip => "Сядьте на «" + _path.TradeDestinationName +
            "». Отремонтируйте корпус в ангаре и при необходимости заправьтесь на обратный рейс. Щит сам не восстанавливается.",
        StartingPathStep.SellTrainingLoot => "Продайте учебный трофей на рынке. Подойдут запасные части или трофейное орудие.",
        StartingPathStep.BuyUpgrade => "Сравните уровень, качество и характеристики. Купите совместимое оружие или модуль и оставьте запас на топливо.",
        StartingPathStep.InstallUpgrade => "Откройте ангар и установите купленное улучшение из трюма в подходящий слот.",
        StartingPathStep.ReturnToBase => "Вернитесь в Рубежный Узел и состыкуйтесь с Постом Первопроходцев.",
        StartingPathStep.GalaxyBriefing => "Древние, ИИ и Заражённые захватили большую часть галактики. Первый сектор по неизвестной причине остаётся безопасным. " +
            "Системы бывают стабильными, под угрозой, во вторжении и захваченными. Освобождайте миры и защищайте открытые системы.",
        StartingPathStep.ClaimSectorMap => "В каталогах Земли нет. Возможно, сведения сохранились в архивах захваченных систем. За подготовку база выдаёт карту сектора 2 бесплатно.",
        StartingPathStep.FreeFlightBriefing => "Подготовка завершена. Сектор 2 открыт. Можете остаться в безопасном секторе, заработать и усилить корабль перед вылетом.",
        _ => "Следуйте текущему поручению."
    };

    private static string LaterButton(StartingPathStep step) => step switch
    {
        StartingPathStep.AcceptTraining => "Начать тренировку",
        StartingPathStep.GalaxyBriefing => "Продолжить",
        StartingPathStep.ClaimSectorMap => "Получить карту",
        StartingPathStep.FreeFlightBriefing => "Начать свободную игру",
        _ => string.Empty
    };

    private void Confirm()
    {
        if (_path.IsLaterStep)
        {
            if (!_path.ConfirmLaterStep())
                _message.SetText("Действие пока недоступно. Проверьте текущую цель, место в трюме и снаряжение.");
            Refresh();
            return;
        }
        switch (_path.Step)
        {
            case StartingPathStep.AdaptLanguage:
                _path.AcceptLanguageAdaptation();
                break;
            case StartingPathStep.RegisterCallSign:
                if (!_path.RegisterCallSign(_callSign.text)) _message.SetText("Введите позывной без управляющих символов и знаков < >.");
                break;
            case StartingPathStep.ReceiveShip:
                if (!_path.ReceiveShip()) _message.SetText("Не удалось выдать корабль. Проверьте конфигурацию стартового комплекта.");
                break;
        }
        Refresh();
    }

    private static void Place(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
