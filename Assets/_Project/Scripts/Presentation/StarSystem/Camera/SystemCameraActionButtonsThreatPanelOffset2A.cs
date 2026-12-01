using UnityEngine;
using UnityEngine.UI;
using TMPro;

[DisallowMultipleComponent]
public sealed class SystemCameraActionButtonsThreatPanelOffset2A :
    MonoBehaviour
{
    private const string ThreatPanelName = "PlayerThreatListPanel";
    private const string DuelIconPath = "UI/ui_camera_combat_duel_01";
    private const string GroupIconPath = "UI/ui_camera_combat_group_01";

    [SerializeField] private RectTransform actionButtonsRoot;
    [SerializeField] private RectTransform threatPanel;
    [SerializeField] private float panelGap = 18f;

    [SerializeField] private Sprite editorZoomButtonBackground;
    private SystemCameraController2A _combatCamera;
    private Button _duelButton, _groupButton;
    private float _nextCombatButtonRefresh;

    private void EnsureCombatButtons()
    {
        if (_duelButton != null || actionButtonsRoot == null) return;
        var returnButton = actionButtonsRoot.Find("ReturnToShipButton");
        if (returnButton == null || !returnButton.TryGetComponent<Button>(out var template)) return;
        _duelButton = CreateCombatButton(template, true);
        _groupButton = CreateCombatButton(template, false);
        LayoutRebuilder.MarkLayoutForRebuild(actionButtonsRoot);
    }

    private Button CreateCombatButton(Button template, bool duel)
    {
        var go = new GameObject(duel ? "CombatDuelCameraButton" : "CombatGroupCameraButton",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.layer = template.gameObject.layer;
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(actionButtonsRoot, false);
        rect.SetSiblingIndex(template.transform.GetSiblingIndex());
        var layout = go.GetComponent<LayoutElement>();
        var templateLayout = template.GetComponent<LayoutElement>();
        layout.preferredWidth = templateLayout != null ? templateLayout.preferredWidth : 90f;
        layout.preferredHeight = templateLayout != null ? templateLayout.preferredHeight : 90f;
        var image = go.GetComponent<Image>();
        Sprite combatIcon = Resources.Load<Sprite>(duel ? DuelIconPath : GroupIconPath);
        image.sprite = combatIcon != null ? combatIcon : editorZoomButtonBackground;
        image.type = Image.Type.Simple;
        image.preserveAspect = true;
        image.color = combatIcon != null ? Color.white : CombatButtonColor(false);
        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(.35f, .85f, 1f, 1f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        outline.useGraphicAlpha = true;
        outline.enabled = false;
        var button = go.GetComponent<Button>();
        button.targetGraphic = image;
        button.colors = template.colors;
        button.transition = Selectable.Transition.ColorTint;
        button.interactable = false;
        button.onClick.AddListener(() =>
        {
            if (_combatCamera != null) _combatCamera.ToggleCombatCamera(duel);
            _nextCombatButtonRefresh = 0f;
            RefreshCombatButtons();
        });

        // The illustration replaces the old label. Keep the text only as a missing-asset fallback.
        if (combatIcon != null) return button;
        Debug.LogWarning("[CombatCamera] Missing icon: " + (duel ? DuelIconPath : GroupIconPath));
        var labelObject = new GameObject("ModeLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelObject.layer = go.layer;
        var lr = labelObject.GetComponent<RectTransform>();
        lr.SetParent(rect, false);
        lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
        lr.offsetMin = new Vector2(4f, 4f); lr.offsetMax = new Vector2(-4f, -4f);
        var label = labelObject.GetComponent<TextMeshProUGUI>();
        label.text = duel ? "1:1" : "1:N";
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = 30f; label.enableAutoSizing = true;
        label.fontSizeMin = 18f; label.fontSizeMax = 34f;
        label.color = new Color(.55f, .89f, 1f, 1f);
        label.raycastTarget = false;
        return button;
    }

    private void RefreshCombatButtonAppearance(Button button, bool active)
    {
        if (button.transform.Find("ModeLabel") != null)
            button.image.color = CombatButtonColor(active);
        else
            button.image.color = Color.white;
        if (button.TryGetComponent<Outline>(out var outline))
            outline.enabled = active;
    }

    private Color CombatButtonColor(bool active)
    {
        if (active) return new Color(.35f, .85f, 1f, 1f);
        return editorZoomButtonBackground != null ? Color.white : new Color(.08f, .23f, .38f);
    }

    private void RefreshCombatButtons()
    {
        if (_duelButton == null || _groupButton == null || Time.unscaledTime < _nextCombatButtonRefresh) return;
        _nextCombatButtonRefresh = Time.unscaledTime + .2f;
        if (_combatCamera == null) _combatCamera = FindFirstObjectByType<SystemCameraController2A>();
        bool duelActive = _combatCamera != null && _combatCamera.Mode == SystemCameraMode2A.CombatDuel;
        bool groupActive = _combatCamera != null && _combatCamera.Mode == SystemCameraMode2A.CombatGroup;
        _duelButton.interactable = duelActive || (_combatCamera != null && _combatCamera.CanUseCombatCamera(true));
        _groupButton.interactable = groupActive || (_combatCamera != null && _combatCamera.CanUseCombatCamera(false));
        RefreshCombatButtonAppearance(_duelButton, duelActive);
        RefreshCombatButtonAppearance(_groupButton, groupActive);
    }

#if UNITY_EDITOR
    private MapCameraController _editorMapCamera;
    private Button _zoomInButton;
    private Button _zoomOutButton;

    private void EnsureEditorZoomButtons()
    {
        if (_zoomInButton != null || actionButtonsRoot == null) return;
        var returnButton = actionButtonsRoot.Find("ReturnToShipButton");
        if (returnButton == null || !returnButton.TryGetComponent<Button>(out var template)) return;
        _zoomInButton = CreateZoomButton(template, true);
        _zoomOutButton = CreateZoomButton(template, false);
        LayoutRebuilder.MarkLayoutForRebuild(actionButtonsRoot);
    }

    private Button CreateZoomButton(Button template, bool zoomIn)
    {
        var go = new GameObject(zoomIn ? "EditorZoomInButton" : "EditorZoomOutButton",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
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
        image.sprite = editorZoomButtonBackground;
        image.color = editorZoomButtonBackground != null ? Color.white : new Color(0.08f, 0.23f, 0.38f);
        var button = go.GetComponent<Button>();
        button.targetGraphic = image;
        button.colors = template.colors;
        button.transition = Selectable.Transition.ColorTint;
        button.onClick.AddListener(() => { if (_editorMapCamera != null) _editorMapCamera.EditorZoomStep(zoomIn); });

        // Draw a cyan magnifier with a plus/minus; no font or additional asset needed.
        var icon = new GameObject("ZoomGlyph", typeof(RectTransform), typeof(CanvasRenderer), typeof(SystemEditorZoomGlyph2A));
        icon.layer = go.layer;
        var iconRect = icon.GetComponent<RectTransform>();
        iconRect.SetParent(rect, false);
        iconRect.anchorMin = new Vector2(.18f, .18f);
        iconRect.anchorMax = new Vector2(.82f, .82f);
        iconRect.offsetMin = iconRect.offsetMax = Vector2.zero;
        var glyph = icon.GetComponent<SystemEditorZoomGlyph2A>();
        glyph.ZoomIn = zoomIn;
        glyph.color = new Color(.55f, .89f, 1f, 1f);
        glyph.raycastTarget = false;
        return button;
    }

    private void RefreshEditorZoomButtons()
    {
        if (_zoomInButton == null || _zoomOutButton == null) return;
        if (_editorMapCamera == null)
        {
            var controller = FindFirstObjectByType<SystemCameraController2A>();
            if (controller != null && controller.TargetCamera != null)
                _editorMapCamera = controller.TargetCamera.GetComponent<MapCameraController>();
        }
        bool available = _editorMapCamera != null && _editorMapCamera.isActiveAndEnabled;
        _zoomInButton.interactable = available;
        _zoomOutButton.interactable = available;
    }
#endif

    private Vector2 _baseAnchoredPosition;
    private bool _basePositionCaptured;

    private void Awake()
    {
        ResolveActionButtonsRoot();
        CaptureBasePosition();
        ResolveThreatPanel();
        EnsureCombatButtons();
#if UNITY_EDITOR
        EnsureEditorZoomButtons();
#endif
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
        RefreshCombatButtons();
#if UNITY_EDITOR
        RefreshEditorZoomButtons();
#endif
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
