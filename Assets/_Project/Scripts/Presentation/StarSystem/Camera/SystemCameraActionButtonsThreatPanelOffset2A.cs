using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SystemCameraActionButtonsThreatPanelOffset2A :
    MonoBehaviour
{
    private const string ThreatPanelName = "PlayerThreatListPanel";
    [SerializeField] private Sprite combatActiveSprite;
    private Sprite _combatInactiveSprite;
    private Button _combatButton;
    private SystemCameraController2A _combatCamera;
    private float _nextCombatRefresh;

    private TutorialButtonHint2A _combatHint;

    internal void ShowTrainingCombatHint(bool show)
    {
        if (_combatButton == null) return;
        if (show && _combatButton.isActiveAndEnabled && _combatButton.IsInteractable())
        {
            _combatHint ??= new TutorialButtonHint2A(_combatButton, null, "Включите режим боя",
                roundBackdrop: true, sideLabelWidth: 450f);
            _combatHint.SetVisible(true);
        }
        else _combatHint?.SetVisible(false);
    }

    private void BindCombatButton()
    {
        if (_combatButton != null || actionButtonsRoot == null) return;
        var child = actionButtonsRoot.Find("CombatModeButton");
        if (child == null || !child.TryGetComponent<Button>(out _combatButton)) return;
        _combatInactiveSprite = _combatButton.image != null ? _combatButton.image.sprite : null;
        _combatButton.onClick.AddListener(ToggleCombatMode);
        _combatButton.gameObject.SetActive(false);
    }

    private void ToggleCombatMode()
    {
        if (_combatCamera != null) _combatCamera.ToggleCombatMode();
        _nextCombatRefresh = 0f;
        RefreshCombatButton();
    }

    private void RefreshCombatButton()
    {
        if (_combatButton == null || Time.unscaledTime < _nextCombatRefresh) return;
        _nextCombatRefresh = Time.unscaledTime + .15f;
        if (_combatCamera == null) _combatCamera = FindFirstObjectByType<SystemCameraController2A>();
        bool active = _combatCamera != null && _combatCamera.IsCombatMode;
        bool canEnter = _combatCamera != null && !active && _combatCamera.CanEnterCombatMode();
        // Preserve the existing hostile-system affordance; a selected friendly
        // or hostile pursuit makes the button available even without weapons.
        bool visible = active || canEnter || (_combatCamera != null && _combatCamera.HasCombatEnemies());
        if (_combatButton.gameObject.activeSelf != visible)
        {
            _combatButton.gameObject.SetActive(visible);
            LayoutRebuilder.MarkLayoutForRebuild(actionButtonsRoot);
        }
        _combatButton.interactable = visible && (active || canEnter);
        if (_combatButton.image != null)
        {
            _combatButton.image.sprite = active && combatActiveSprite != null
                ? combatActiveSprite : _combatInactiveSprite;
            _combatButton.image.color = Color.white;
        }
    }

    private void OnDestroy()
    {
        if (_combatButton != null) _combatButton.onClick.RemoveListener(ToggleCombatMode);
    }

    [SerializeField] private RectTransform actionButtonsRoot;
    [SerializeField] private RectTransform threatPanel;
    [SerializeField] private float panelGap = 18f;
    [SerializeField] private Sprite zoomInSprite;
    [SerializeField] private Sprite zoomOutSprite;

    private MapCameraController _mapCamera;
    private Button _zoomInButton;
    private Button _zoomOutButton;

    private void EnsureZoomButtons()
    {
        if (_zoomInButton != null || actionButtonsRoot == null || zoomInSprite == null || zoomOutSprite == null) return;
        var returnButton = actionButtonsRoot.Find("ReturnToShipButton");
        if (returnButton == null || !returnButton.TryGetComponent<Button>(out var template)) return;
        _zoomInButton = CreateZoomButton(template, true);
        _zoomOutButton = CreateZoomButton(template, false);
        LayoutRebuilder.MarkLayoutForRebuild(actionButtonsRoot);
    }

    private Button CreateZoomButton(Button template, bool zoomIn)
    {
        var go = new GameObject(zoomIn ? "ZoomInButton" : "ZoomOutButton",
            typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.layer = template.gameObject.layer;
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(actionButtonsRoot, false);
        // Above the existing controls: the original bottom-anchored positions stay unchanged.
        rect.SetSiblingIndex(zoomIn ? 0 : 1);
        var layout = go.GetComponent<LayoutElement>();
        var templateLayout = template.GetComponent<LayoutElement>();
        layout.preferredWidth = templateLayout != null ? templateLayout.preferredWidth : 90f;
        layout.preferredHeight = templateLayout != null ? templateLayout.preferredHeight : 90f;
        var image = go.GetComponent<Image>();
        image.sprite = zoomIn ? zoomInSprite : zoomOutSprite;
        image.preserveAspect = true;
        var button = go.GetComponent<Button>();
        button.targetGraphic = image;
        button.colors = template.colors;
        button.transition = Selectable.Transition.ColorTint;
        button.interactable = false;
        button.onClick.AddListener(() => { if (_mapCamera != null) _mapCamera.ZoomStep(zoomIn); });
        return button;
    }

    private void RefreshZoomButtons()
    {
        if (_zoomInButton == null || _zoomOutButton == null) return;
        if (_mapCamera == null && _combatCamera != null && _combatCamera.TargetCamera != null)
        {
            _mapCamera = _combatCamera.TargetCamera.GetComponent<MapCameraController>();
        }
        bool available = _mapCamera != null && _mapCamera.CanZoomWithButtons;
        _zoomInButton.interactable = available;
        _zoomOutButton.interactable = available;
    }

    private Vector2 _baseAnchoredPosition;
    private bool _basePositionCaptured;

    private void Awake()
    {
        ResolveActionButtonsRoot();
        CaptureBasePosition();
        ResolveThreatPanel();
        BindCombatButton();
        EnsureZoomButtons();
        RefreshPosition();
    }

    private void OnEnable()
    {
        ResolveActionButtonsRoot();
        CaptureBasePosition();
        ResolveThreatPanel();
        RefreshPosition();
    }

    private void LateUpdate()
    {
        RefreshCombatButton();
        RefreshZoomButtons();
        ResolveThreatPanel();
        RefreshPosition();
    }

    private void ResolveActionButtonsRoot()
    {
        if (actionButtonsRoot != null)
            return;

        actionButtonsRoot = GetComponent<RectTransform>();
    }

    private void CaptureBasePosition()
    {
        if (_basePositionCaptured ||
            actionButtonsRoot == null)
        {
            return;
        }

        _baseAnchoredPosition = actionButtonsRoot.anchoredPosition;
        _basePositionCaptured = true;
    }

    private void ResolveThreatPanel()
    {
        if (threatPanel != null)
            return;

        RectTransform[] rectTransforms =
            Resources.FindObjectsOfTypeAll<RectTransform>();

        for (int i = 0; i < rectTransforms.Length; i++)
        {
            RectTransform candidate = rectTransforms[i];

            if (candidate == null ||
                candidate.gameObject == null ||
                candidate.gameObject.scene != gameObject.scene ||
                candidate.name != ThreatPanelName)
            {
                continue;
            }

            threatPanel = candidate;
            return;
        }
    }

    private void RefreshPosition()
    {
        if (actionButtonsRoot == null ||
            !_basePositionCaptured)
        {
            return;
        }

        Vector2 position = _baseAnchoredPosition;

        if (IsThreatPanelVisible())
        {
            float panelTopY =
                threatPanel.anchoredPosition.y +
                threatPanel.rect.height;

            position.y =
                Mathf.Max(
                    position.y,
                    panelTopY + panelGap);
        }

        if (actionButtonsRoot.anchoredPosition != position)
            actionButtonsRoot.anchoredPosition = position;
    }

    private bool IsThreatPanelVisible()
    {
        return threatPanel != null &&
               threatPanel.gameObject != null &&
               threatPanel.gameObject.activeInHierarchy &&
               threatPanel.rect.height > 0f;
    }
}
