using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class PlayerRecoveryView : MonoBehaviour
{
    private enum Page { Closed, Distress, Briefing, Confirmation }

    private PlayerRecoveryService _recovery;
    private bool _fromGalaxy;
    private float _briefingReadyAt;
    private Page _page;
    private Image _backdrop;
    private RectTransform _safe;
    private Rect _safePixels;
    private Vector2Int _screen;
    private Vector2 _cardArea;
    private int _textScale;
    private Image _card;
    private Image _illustration;
    private TMP_Text _title;
    private TMP_Text _body;
    private TMP_Text _primaryLabel;
    private Button _primary;
    private Sprite _distressImage;
    private Sprite _stationImage;

    public static PlayerRecoveryView Create(GameObject anchor, bool fromGalaxy = false)
    {
        var canvas = anchor?.GetComponentInParent<Canvas>(true)?.rootCanvas;
        if (canvas == null) return null;
        var template = canvas.GetComponentInChildren<TMP_Text>(true);
        var root = ResearchPanelUi2A.Rect(canvas.transform, "PlayerRecovery");
        ResearchPanelUi2A.Stretch(root);
        var layer = root.gameObject.AddComponent<Canvas>();
        layer.overrideSorting = true;
        layer.sortingOrder = 110;
        root.gameObject.AddComponent<GraphicRaycaster>();
        var view = root.gameObject.AddComponent<PlayerRecoveryView>();
        view.Initialize(root, template, fromGalaxy);
        return view;
    }

    private void Initialize(RectTransform root, TMP_Text template, bool fromGalaxy)
    {
        _recovery = Bootstrapper.Instance.ServiceRegistry.Get<PlayerRecoveryService>();
        _fromGalaxy = fromGalaxy;
        _briefingReadyAt = Time.unscaledTime + .45f;
        _backdrop = ResearchPanelUi2A.Picture(root, "Backdrop", new Color(0f, 0f, 0f, .55f));
        _backdrop.raycastTarget = true;
        ResearchPanelUi2A.Stretch(_backdrop.rectTransform);

        var dismiss = ResearchPanelUi2A.Picture(_backdrop.transform, "DismissOutsideCard", Color.clear);
        dismiss.raycastTarget = true;
        ResearchPanelUi2A.Stretch(dismiss.rectTransform);
        dismiss.gameObject.AddComponent<Button>().onClick.AddListener(() =>
        {
            if (_page == Page.Confirmation) Close();
        });

        _safe = ResearchPanelUi2A.Rect(_backdrop.transform, "RecoverySafeArea");
        _card = ResearchPanelUi2A.Popup(_safe, "RecoveryCard");
        _card.raycastTarget = true;
        _card.rectTransform.anchorMin = _card.rectTransform.anchorMax = _card.rectTransform.pivot = new Vector2(.5f, .5f);

        _title = ResearchPanelUi2A.Text(_card.transform, template, "Title", string.Empty);
        StationPanelStyle2A.StylePopupBody(_title, fitText: false);
        _title.alignment = TextAlignmentOptions.Top;
        _title.color = new Color(.50f, .88f, 1f);

        _illustration = ResearchPanelUi2A.Picture(_card.transform, "Illustration", Color.white);
        _illustration.preserveAspect = true;

        _body = ResearchPanelUi2A.Text(_card.transform, template, "Line", string.Empty);
        StationPanelStyle2A.StylePopupBody(_body, fitText: false);
        _body.richText = false;

        _primary = ResearchPanelUi2A.Button(_card.transform, template, "Primary", "Далее", out _primaryLabel);
        StationPanelStyle2A.StyleStoryButtonLabel(_primaryLabel);
        _primary.onClick.AddListener(OnPrimary);
        _backdrop.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        switch (_page)
        {
            case Page.Closed when _recovery.IsPending:
                _recovery.PauseForRecovery();
                _distressImage ??= Resources.Load<Sprite>("UI/starting_path_e06_abort");
                Show(Page.Distress, "Связь с базой",
                    $"{_recovery.PlayerName}, вы попали в переделку.\n\nМы перехватили ваш аварийный сигнал.\n\n" +
                    "Спасательный катер доставит вас на базу рейнджеров Пост Первопроходцев", _distressImage);
                break;
            case Page.Closed when !_fromGalaxy && Time.unscaledTime >= _briefingReadyAt && _recovery.ShouldExplain:
                _stationImage ??= Resources.Load<Sprite>("UI/starting_path_e02_reception");
                Show(Page.Briefing, "Пост Первопроходцев",
                    "Рейнджер, мы можем вернуть вам ваш полностью отремонтированный корабль, но не бесплатно", _stationImage);
                break;
            case Page.Distress when !_recovery.IsPending:
            case Page.Briefing when !_recovery.ShouldExplain:
            case Page.Confirmation when !_recovery.CanOffer:
                Close();
                break;
            case Page.Confirmation:
                RefreshConfirmation();
                break;
        }
        if (_page == Page.Closed) return;
        FitSafeArea();
        if (_cardArea != _safe.rect.size || _textScale != UiReadability2A.Percent) FitCard();
    }

    public void OpenConfirmation()
    {
        if (_page != Page.Closed || !_recovery.CanOffer) return;
        _recovery.AcknowledgeHint();
        Show(Page.Confirmation, "Возврат корабля", string.Empty, _recovery.ReservedShipPortrait);
        RefreshConfirmation();
    }

    private void RefreshConfirmation()
    {
        string text = "Ваш корабль и его оборудование будут полностью отремонтированы.";
        if (_recovery.Diamonds < _recovery.DiamondCost) text += "\nНедостаточно алмазов.";
        if (_body.text != text)
        {
            _body.text = text;
            FitCard();
        }
        string label = $"Восстановить\nза {_recovery.DiamondCost} алмазов";
        if (_primaryLabel.text != label) _primaryLabel.text = label;
        _primary.interactable = _recovery.Diamonds >= _recovery.DiamondCost;
    }

    private void OnPrimary()
    {
        switch (_page)
        {
            case Page.Distress:
                if (!_recovery.TryRescue(out string message))
                {
                    _body.text = message;
                    FitCard();
                    return;
                }
                Close();
                _briefingReadyAt = Time.unscaledTime + .45f;
                if (_fromGalaxy)
                    Bootstrapper.Instance.ServiceRegistry.Get<IGameStateMachine>().Enter(new SystemState());
                break;
            case Page.Briefing:
                _recovery.AcknowledgeOffer();
                Close();
                break;
            case Page.Confirmation:
                if (_recovery.TryReturnShip(out _)) Close();
                break;
        }
    }

    private void Show(Page page, string title, string body, Sprite illustration)
    {
        _page = page;
        _title.text = title;
        _body.text = body;
        _primaryLabel.text = "Далее";
        _primaryLabel.fontSizeMin = page == Page.Confirmation ? 26f : 36f;
        _primaryLabel.textWrappingMode = page == Page.Confirmation ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
        _primary.interactable = true;
        _illustration.sprite = illustration;
        _illustration.gameObject.SetActive(illustration != null);
        _title.fontStyle = illustration != null ? FontStyles.Bold : FontStyles.Normal;
        _backdrop.gameObject.SetActive(true);
        FitSafeArea();
        FitCard();
    }

    private void Close()
    {
        _page = Page.Closed;
        _backdrop.gameObject.SetActive(false);
    }

    private void FitSafeArea()
    {
        var area = Screen.safeArea;
        var screen = new Vector2Int(Screen.width, Screen.height);
        if (screen.x <= 0 || screen.y <= 0 || (area == _safePixels && screen == _screen)) return;
        _safePixels = area;
        _screen = screen;
        StartingPathStoryView.Place(_safe,
            area.xMin / screen.x, area.yMin / screen.y, area.xMax / screen.x, area.yMax / screen.y);
    }

    private void FitCard()
    {
        _cardArea = _safe.rect.size;
        _textScale = UiReadability2A.Percent;
        if (_cardArea.x <= 0f || _cardArea.y <= 0f) return;
        var (width, padding, contentWidth, maxHeight, titleHeight, buttonHeight, reservedHeight, bodyHeight) =
            StartingPathStoryView.MeasureCard(_cardArea, _title, _body,
                buttonHeightLimit: _page == Page.Confirmation ? 128f : 88f);
        const float gap = StartingPathStoryView.RowGap;
        float top = padding;
        ResearchPanelUi2A.Place(_title.rectTransform, padding, top, contentWidth, titleHeight - gap);
        top += titleHeight;
        if (_illustration.sprite != null)
        {
            var size = _illustration.sprite.rect.size;
            float aspect = size.x / size.y;
            float room = Mathf.Max(0f, maxHeight - reservedHeight - bodyHeight - gap);
            float imageHeight = _page == Page.Confirmation
                ? Mathf.Min(contentWidth / (2f * aspect), 240f, room)
                : Mathf.Min(contentWidth / aspect, maxHeight * .45f, room);
            float imageWidth = imageHeight * aspect;
            ResearchPanelUi2A.Place(_illustration.rectTransform, (width - imageWidth) * .5f, top, imageWidth, imageHeight);
            if (imageHeight > 0f)
            {
                top += imageHeight + gap;
                reservedHeight += imageHeight + gap;
            }
        }

        _card.rectTransform.sizeDelta = new Vector2(width, reservedHeight + bodyHeight);
        ResearchPanelUi2A.Place(_body.rectTransform, padding, top, contentWidth, bodyHeight);
        top += bodyHeight + StartingPathStoryView.FooterGap;
        float buttonWidth = _page == Page.Confirmation ? contentWidth * .6f : (contentWidth - gap) / 2f;
        ResearchPanelUi2A.Place((RectTransform)_primary.transform, (width - buttonWidth) * .5f, top, buttonWidth, buttonHeight);
    }
}
