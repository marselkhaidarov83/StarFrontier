using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SystemSelectedTargetInfoHud2A :
    CustomMonoBehaviour,
    ISystemHudWidgetBinder2A
{
    [Header("Panel")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private RectTransform panelRect;
    [SerializeField] private TMP_Text headerText;
    [SerializeField] private TMP_Text rowsText;

    [Header("Target Header")]
    [SerializeField] private Image headerIcon;
    [SerializeField] private Color allyHeaderColor = new Color32(88, 187, 246, 255);
    [SerializeField] private Color enemyHeaderColor = new Color32(255, 80, 80, 255);

    [Header("Layout")]
    [SerializeField] private float headerHeight = 48f;
    [SerializeField] private float rowHeight = 40f;
    [SerializeField] private float verticalPadding = 8f;
    [SerializeField] private float minPanelHeight = 126f;
    [SerializeField] private float maxPanelHeight = 680f;
    [SerializeField] private float refreshIntervalSeconds = 0.2f;

    private readonly StringBuilder _builder = new();
    private IGameSessionService _session;
    private readonly Dictionary<string, WeaponConfig> _weaponConfigsById = new();

    private SimpleEventBus _eventBus;
    private ISystemNpcRuntimeService _npcRuntimeService;
    private ISystemEnemyService _enemyService;
    private IConfigService _configService;
    private ITargetService2A _targetService;
    private IPlayerAttackService _playerAttackService;

    private string _currentTargetId;
    private SystemGameplayTargetType _currentTargetType;
    private bool _nameOnly;
    private float _refreshTimer;
    private bool _isBound;
    private bool _combatHudMode, _combatCollapsed, _infoWasVisible;
    private string _infoBeforeCombat;
    private SystemGameplayTargetType _infoTypeBeforeCombat;
    private bool _nameOnlyBeforeCombat;
    private Button _combatHeaderButton;
    public RectTransform CombatPanelRect => panelRect;

    public void SetCombatHudMode(bool active, string targetId)
    {
        if (_combatHudMode == active) return;
        if (active)
        {
            _infoWasVisible = panelRoot != null && panelRoot.activeSelf;
            _infoBeforeCombat = _currentTargetId;
            _infoTypeBeforeCombat = _currentTargetType;
            _nameOnlyBeforeCombat = _nameOnly;
            _combatHudMode = true;
            _combatCollapsed = true;
            EnsureCombatHeader();
            ShowTarget(targetId, ResolveCombatInfoTargetType(targetId));
        }
        else
        {
            _combatHudMode = false;
            _combatCollapsed = false;
            if (rowsText != null) rowsText.gameObject.SetActive(true);
            if (_infoWasVisible) ShowTarget(_infoBeforeCombat, _infoTypeBeforeCombat, _nameOnlyBeforeCombat);
            else HidePanel();
        }
    }

    public void EnsureCombatInfoTarget(string targetId)
    {
        if (!_combatHudMode || string.IsNullOrEmpty(targetId)) return;
        if (panelRoot == null || !panelRoot.activeSelf || _currentTargetId != targetId)
            ShowTarget(targetId, ResolveCombatInfoTargetType(targetId));
    }

    private SystemGameplayTargetType ResolveCombatInfoTargetType(string targetId)
    {
        if (!string.IsNullOrEmpty(targetId) && _npcRuntimeService != null &&
            _npcRuntimeService.TryGetNpc(targetId, out var npc) && npc != null && !npc.IsHostileToPlayer)
            return SystemGameplayTargetType.Ally;
        return SystemGameplayTargetType.Enemy;
    }

    private void EnsureCombatHeader()
    {
        if (_combatHeaderButton != null || panelRoot == null) return;
        var background = panelRoot.transform.Find("HeaderBackground");
        if (background == null || !background.TryGetComponent<Image>(out var image)) return;
        image.raycastTarget = true;
        _combatHeaderButton = background.GetComponent<Button>();
        if (_combatHeaderButton == null) _combatHeaderButton = background.gameObject.AddComponent<Button>();
        _combatHeaderButton.targetGraphic = image;
        _combatHeaderButton.transition = Selectable.Transition.None;
        _combatHeaderButton.onClick.AddListener(ToggleCombatInfo);
        // Let the header background receive clicks through the text and icon.
        if (headerText != null) headerText.raycastTarget = false;
        if (headerIcon != null) headerIcon.raycastTarget = false;
    }

    private void ToggleCombatInfo()
    {
        if (!_combatHudMode) return;
        _combatCollapsed = !_combatCollapsed;
        if (rowsText != null) rowsText.gameObject.SetActive(!_combatCollapsed);
        RefreshCurrentTarget();
    }

    public bool IsBound => _isBound;

    private void Awake()
    {
        ResolveSerializedReferences();
        HidePanel();
    }

    private void OnEnable()
    {
        ResolveSerializedReferences();
    }

    private void OnDisable()
    {
        if (_isBound)
            Unbind();
    }

    private void Update()
    {
        double startedAt =
            Time.realtimeSinceStartupAsDouble;

        double refreshMs = 0.0;

        bool panelActive = false;
        bool hasTarget = false;
        bool refreshed = false;

        try
        {
            panelActive =
                panelRoot != null &&
                panelRoot.activeSelf;

            hasTarget =
                !string.IsNullOrWhiteSpace(_currentTargetId);

            if (!panelActive || !hasTarget)
                return;

            _refreshTimer -= Time.unscaledDeltaTime;

            if (_refreshTimer > 0f)
                return;

            _refreshTimer = Mathf.Max(0.05f, refreshIntervalSeconds);

            double phaseStartedAt =
                Time.realtimeSinceStartupAsDouble;

            RefreshCurrentTarget();

            refreshMs =
                (Time.realtimeSinceStartupAsDouble - phaseStartedAt) * 1000.0;

            refreshed = true;
        }
        finally
        {
            double elapsedMs =
                (Time.realtimeSinceStartupAsDouble - startedAt) * 1000.0;

            string details =
                "Name=" + name +
                " | IsBound=" + _isBound +
                " | PanelActive=" + panelActive +
                " | HasTarget=" + hasTarget +
                " | Refreshed=" + refreshed +
                " | TargetId=" + _currentTargetId +
                " | TargetType=" + _currentTargetType +
                " | RefreshMs=" + refreshMs.ToString("F3");

            VisualUpdateAggregateLog.Record(
                "SystemSelectedTargetInfoHud2A.Update",
                elapsedMs,
                details);

            VisualUpdatePerfLog.LogIfSlow(
                "SystemSelectedTargetInfoHud2A.Update",
                startedAt,
                details);
        }
    }

    public void Bind(SystemHudBindingContext2A context)
    {
        if (context == null)
            return;

        _eventBus = context.Get<SimpleEventBus>();
        context.TryGet(out _npcRuntimeService);
        context.TryGet(out _enemyService);
        context.TryGet(out _configService);
        context.TryGet(out _session);
        context.TryGet(out _targetService);
        context.TryGet(out _playerAttackService);

        RebuildWeaponConfigCache();

        _eventBus.Subscribe<SystemSelectedTargetInfoPanelRequestedEvent2A>(
            OnPanelRequested);
        _eventBus.Subscribe<SystemSelectedTargetInfoPanelCloseRequestedEvent2A>(
            OnPanelCloseRequested);
        _eventBus.Subscribe<SystemObjectsPanelCloseRequestedEvent2A>(
            OnObjectsPanelCloseRequested);
        _eventBus.Subscribe<SystemObjectsPanelRequestedEvent2A>(
            OnObjectsPanelRequested);
        _eventBus.Subscribe<SystemNpcDamagedEvent>(
            OnNpcDamaged);
        _eventBus.Subscribe<SystemNpcDestroyedEvent>(
            OnNpcDestroyed);
        _eventBus.Subscribe<SystemEnemyDestroyedEvent>(
            OnEnemyDestroyed);

        _isBound = true;
        HidePanel();
    }

    public void Unbind()
    {
        if (_eventBus != null)
        {
            _eventBus.Unsubscribe<SystemSelectedTargetInfoPanelRequestedEvent2A>(
                OnPanelRequested);
            _eventBus.Unsubscribe<SystemSelectedTargetInfoPanelCloseRequestedEvent2A>(
                OnPanelCloseRequested);
            _eventBus.Unsubscribe<SystemObjectsPanelCloseRequestedEvent2A>(
                OnObjectsPanelCloseRequested);
            _eventBus.Unsubscribe<SystemObjectsPanelRequestedEvent2A>(
                OnObjectsPanelRequested);
            _eventBus.Unsubscribe<SystemNpcDamagedEvent>(
                OnNpcDamaged);
            _eventBus.Unsubscribe<SystemNpcDestroyedEvent>(
                OnNpcDestroyed);
            _eventBus.Unsubscribe<SystemEnemyDestroyedEvent>(
                OnEnemyDestroyed);
        }

        _eventBus = null;
        _npcRuntimeService = null;
        _enemyService = null;
        _configService = null;
        _targetService = null;
        _playerAttackService = null;

        _weaponConfigsById.Clear();
        _isBound = false;
    }

    private void OnPanelRequested(
        SystemSelectedTargetInfoPanelRequestedEvent2A evt)
    {
        ShowTarget(evt.TargetId, evt.TargetType, evt.NameOnly);
    }

    private void OnPanelCloseRequested(
    SystemSelectedTargetInfoPanelCloseRequestedEvent2A evt)
    {
        HidePanel();

        _targetService?.ClearTarget();
        _playerAttackService?.ClearSelectedTargetIfNoAssignedWeapons();
    }

    private void OnObjectsPanelCloseRequested(
        SystemObjectsPanelCloseRequestedEvent2A evt)
    {
        HidePanel();
    }

    private void OnObjectsPanelRequested(
        SystemObjectsPanelRequestedEvent2A evt)
    {
        HidePanel();
    }

    private void OnNpcDamaged(SystemNpcDamagedEvent evt)
    {
        if (evt.RuntimeNpcId != _currentTargetId)
            return;

        RefreshCurrentTarget();
    }

    private void OnNpcDestroyed(SystemNpcDestroyedEvent evt)
    {
        if (evt.RuntimeNpcId == _currentTargetId)
            HidePanel();
    }

    private void OnEnemyDestroyed(SystemEnemyDestroyedEvent evt)
    {
        if (evt.RuntimeEnemyId == _currentTargetId)
            HidePanel();
    }

    private void ShowTarget(
        string targetId,
        SystemGameplayTargetType targetType,
        bool nameOnly = false)
    {
        if (!IsSystemScene())
        {
            HidePanel();
            return;
        }

        _currentTargetId = targetId ?? string.Empty;
        _currentTargetType = targetType;
        _nameOnly = nameOnly;
        _refreshTimer = 0f;

        if (!RefreshCurrentTarget())
        {
            HidePanel();
            return;
        }

        if (panelRoot != null)
            panelRoot.SetActive(true);
    }

    private bool RefreshCurrentTarget()
    {
        if (string.IsNullOrWhiteSpace(_currentTargetId))
            return false;

        if (_npcRuntimeService != null &&
            _npcRuntimeService.TryGetNpc(
                _currentTargetId,
                out SystemNpcRuntimeState npc))
        {
            return RefreshNpc(npc);
        }

        if (_enemyService != null &&
            _enemyService.TryGetEnemy(
                _currentTargetId,
                out SystemEnemyRuntimeState enemy))
        {
            return RefreshEnemy(enemy);
        }

        return false;
    }

    private bool RefreshNpc(SystemNpcRuntimeState npc)
    {
        if (npc == null || !npc.IsAlive)
            return false;

        _builder.Clear();
        int rows = 0;

        var player = _session?.State?.Player;
        int scannerLevel = PlayerRadarRules.ScannerLevel(player, _configService);
        if (_nameOnly || scannerLevel <= 0 || !PlayerRadarRules.Detects(player, _configService, npc.CurrentPosition))
        {
            SetHeader(BuildNpcDisplayName(npc), false, null);
            SetRowsText();
            ApplyHeight(0);
            return true;
        }

        SetHeader(BuildNpcDisplayName(npc), npc.IsHostileToPlayer, ResolveNpcIcon(npc));
        AppendStatLine("Здоровье", npc.CurrentHull);
        rows++;

        AppendStatLine("Щит", npc.CurrentShield);
        rows++;

        if (scannerLevel >= 5)
            rows += AppendNpcWeapons(npc, scannerLevel >= 6);
        if (scannerLevel >= 7 && npc.InstalledComponents != null)
        {
            foreach (var component in npc.InstalledComponents)
            {
                if (component == null || _configService.GetItemConfigById(component.ComponentConfigId) is not ShipEquipmentConfig config)
                    continue;
                string label = config.DisplayName + " L" + config.Level;
                if (scannerLevel >= 8)
                    label += $" · {component.CurrentDurability}/{component.MaximumDurability}";
                _builder.AppendLine(label);
                rows++;
            }
        }
        if (scannerLevel >= 9)
        {
            AppendStatLine("Вместимость трюма", npc.CargoCapacity);
            rows++;
            if (npc.CargoBatches != null)
                foreach (var batch in npc.CargoBatches)
                {
                    if (batch == null) continue;
                    AppendStatLine(_configService.GetItemConfigById(batch.ItemConfigId)?.DisplayName ?? batch.ItemConfigId, batch.Quantity);
                    rows++;
                }
            if (npc.CargoEquipment != null)
                foreach (var item in npc.CargoEquipment)
                {
                    if (item == null) continue;
                    string itemName = item.IsComponent
                        ? _configService.GetItemConfigById(item.ComponentConfigId)?.DisplayName
                        : BuildWeaponDisplayName(GetWeaponConfig(item.WeaponConfigId), item.SlotIndex);
                    _builder.AppendLine(itemName ?? item.EquipmentConfigId);
                    rows++;
                }
        }

        SetRowsText();
        ApplyHeight(rows);

        return true;
    }

    private bool RefreshEnemy(SystemEnemyRuntimeState enemy)
    {
        if (enemy == null || !enemy.IsAlive)
            return false;

        _builder.Clear();
        int rows = 0;

        var player = _session?.State?.Player;
        int scannerLevel = PlayerRadarRules.ScannerLevel(player, _configService);
        if (_nameOnly || scannerLevel <= 0 || !PlayerRadarRules.Detects(player, _configService, enemy.Position))
        {
            SetHeader(BuildEnemyDisplayName(enemy), false, null);
            SetRowsText();
            ApplyHeight(0);
            return true;
        }

        SetHeader(BuildEnemyDisplayName(enemy), true, ResolveEnemyIcon(enemy));
        AppendStatLine("Здоровье", enemy.CurrentHull);
        rows++;

        AppendStatLine("Щит", enemy.CurrentShield);
        rows++;

        if (scannerLevel >= 6)
            rows += AppendLegacyEnemyWeapon(enemy);

        SetRowsText();
        ApplyHeight(rows);

        return true;
    }

    private int AppendNpcWeapons(SystemNpcRuntimeState npc, bool includeStats)
    {
        if (npc.Weapons == null || npc.Weapons.Count == 0 || System.Linq.Enumerable.All(npc.Weapons, w => w == null))
        {
            if (!npc.IsHostileToPlayer) return 0;
            int missingRows = CountGroupSpacerRows();
            AppendGroup("Оружие");
            _builder.AppendLine("Нет данных");
            return missingRows + 2;
        }

        int rows = CountGroupSpacerRows();
        AppendGroup("Оружие");
        rows++;

        for (int i = 0; i < npc.Weapons.Count; i++)
        {
            SystemNpcWeaponRuntimeState weapon = npc.Weapons[i];

            if (weapon == null)
                continue;

            WeaponConfig config =
                GetWeaponConfig(weapon.WeaponConfigId);

            string weaponName =
                BuildWeaponDisplayName(config, i);

            int damage =
                GetWeaponDamage(config);

            int range =
                Mathf.RoundToInt(Mathf.Max(0f, weapon.ShotDistance));

            if (includeStats) AppendWeaponLine(weaponName, damage, range);
            else _builder.AppendLine(weaponName);
            rows++;
        }

        return rows;
    }

    private int AppendLegacyEnemyWeapon(SystemEnemyRuntimeState enemy)
    {
        if (enemy.BaseAttackDamage <= 0 &&
            enemy.AttackRange <= 0f)
        {
            return 0;
        }

        int rows = CountGroupSpacerRows();
        AppendGroup("Оружие");
        AppendWeaponLine(
            "Оружие1",
            Mathf.Max(0, enemy.BaseAttackDamage),
            Mathf.RoundToInt(Mathf.Max(0f, enemy.AttackRange)));

        return rows + 2;
    }

    private void AppendStatLine(
        string label,
        int value)
    {
        _builder
            .Append("<color=#FFFFFF>")
            .Append(label)
            .Append(" ")
            .Append(Mathf.Max(0, value))
            .Append("</color>")
            .AppendLine();
    }

    private void AppendGroup(string text)
    {
        if (_builder.Length > 0)
            _builder.AppendLine();

        _builder
            .Append("<color=#58BBF6><b>")
            .Append(text)
            .Append("</b></color>")
            .AppendLine();
    }

    private int CountGroupSpacerRows()
    {
        return _builder.Length > 0
            ? 1
            : 0;
    }

    private void AppendWeaponLine(
        string weaponName,
        int damage,
        int range)
    {
        _builder
            .Append("<color=#FFFFFF>")
            .Append(string.IsNullOrWhiteSpace(weaponName)
                ? "Оружие"
                : weaponName)
            .Append(" ")
            .Append(Mathf.Max(0, damage))
            .Append("/")
            .Append(Mathf.Max(0, range))
            .Append("</color>")
            .AppendLine();
    }

    private Sprite ResolveNpcIcon(SystemNpcRuntimeState npc)
    {
        if (_configService == null)
            return null;

        if (npc.NpcType == SystemNpcType.Enemy)
        {
            EnemyConfig config = _configService.GetEnemyConfigById(npc.ConfigId);
            return config?.HullGroup?.Resolve(npc.InstalledHull?.ConfigId)?.Icon;
        }

        if (npc.NpcType == SystemNpcType.Pirate)
        {
            PirateConfig config = _configService.GetPirateConfigById(npc.ConfigId);
            return config != null ? (config.CombatSprite != null ? config.CombatSprite : config.Icon) : null;
        }

        AllyConfig ally = _configService.GetAllyConfigById(npc.ConfigId);
        return ally?.HullGroup?.Resolve(npc.InstalledHull?.ConfigId)?.Icon;
    }

    private Sprite ResolveEnemyIcon(SystemEnemyRuntimeState enemy)
    {
        EnemyConfig config = enemy.EnemyConfig;
        if (config == null && _configService != null)
            config = _configService.GetEnemyConfigById(enemy.EnemyConfigId);

        return config?.HullGroup?.Resolve(enemy.InstalledHull?.ConfigId)?.Icon;
    }

    private void SetHeader(string text, bool isHostile, Sprite icon)
    {
        if (headerIcon != null)
        {
            headerIcon.sprite = icon;
            headerIcon.enabled = icon != null;
        }

        if (headerText == null)
            return;

        headerText.color = isHostile ? enemyHeaderColor : allyHeaderColor;
        headerText.SetText(
            string.IsNullOrWhiteSpace(text)
                ? "ЦЕЛЬ"
                : text.ToUpperInvariant());

        LayoutHeader();
    }

    private void LayoutHeader()
    {
        if (panelRect == null || headerText == null)
            return;

        bool hasIcon = headerIcon != null && headerIcon.enabled;
        float iconWidth = hasIcon ? headerIcon.rectTransform.rect.width : 0f;
        float iconGap = hasIcon ? 8f : 0f;
        float groupOffset = (iconWidth + iconGap) * 0.5f;
        float availableWidth = Mathf.Max(0f, panelRect.rect.width - 16f - iconWidth - iconGap);
        float textWidth = Mathf.Min(headerText.preferredWidth, availableWidth);

        RectTransform textRect = headerText.rectTransform;
        Vector2 textSize = textRect.sizeDelta;
        textSize.x = textWidth - panelRect.rect.width;
        textRect.sizeDelta = textSize;
        Vector2 textPosition = textRect.anchoredPosition;
        textPosition.x = groupOffset;
        textRect.anchoredPosition = textPosition;

        if (!hasIcon)
            return;

        Vector2 iconPosition = headerIcon.rectTransform.anchoredPosition;
        iconPosition.x = panelRect.rect.width * 0.5f + groupOffset
            - textWidth * 0.5f - iconGap - iconWidth * 0.5f;
        headerIcon.rectTransform.anchoredPosition = iconPosition;
    }

    private void SetRowsText()
    {
        if (rowsText != null)
            rowsText.SetText(_builder.ToString());
    }

    private void ApplyHeight(int visualRows)
    {
        if (panelRect == null)
            return;

        if (rowsText != null) rowsText.gameObject.SetActive(!_combatHudMode || !_combatCollapsed);
        if (_combatHudMode && _combatCollapsed)
        {
            panelRect.sizeDelta = new Vector2(panelRect.sizeDelta.x, Mathf.Max(1f, headerHeight + verticalPadding));
            return;
        }
        float rowsHeight = Mathf.Max(0, visualRows) * rowHeight;
        if (rowsText != null)
        {
            float width = Mathf.Max(1f, panelRect.rect.width - 24f);
            rowsHeight = Mathf.Max(rowsHeight, rowsText.GetPreferredValues(
                rowsText.text, width, Mathf.Infinity).y + 16f);
        }

        float targetHeight =
            Mathf.Clamp(
                Mathf.Max(72f, headerHeight + verticalPadding + 16f) + rowsHeight,
                minPanelHeight,
                maxPanelHeight);

        Vector2 size = panelRect.sizeDelta;
        size.y = targetHeight;
        panelRect.sizeDelta = size;
    }

    private string BuildNpcDisplayName(SystemNpcRuntimeState npc)
    {
        if (npc == null)
            return string.Empty;

        if (!string.IsNullOrWhiteSpace(npc.DisplayName))
            return npc.DisplayName;

        return string.IsNullOrWhiteSpace(npc.ConfigId)
            ? npc.RuntimeNpcId
            : npc.ConfigId;
    }

    private string BuildEnemyDisplayName(SystemEnemyRuntimeState enemy)
    {
        if (enemy == null)
            return string.Empty;

        if (enemy.EnemyConfig != null &&
            !string.IsNullOrWhiteSpace(enemy.EnemyConfig.DisplayName))
        {
            return enemy.EnemyConfig.DisplayName;
        }

        return string.IsNullOrWhiteSpace(enemy.EnemyConfigId)
            ? enemy.RuntimeEnemyId
            : enemy.EnemyConfigId;
    }

    private string BuildWeaponDisplayName(
        WeaponConfig config,
        int index)
    {
        if (config != null &&
            !string.IsNullOrWhiteSpace(config.DisplayName))
        {
            return config.DisplayName;
        }

        return "Оружие" + (index + 1);
    }

    private int GetWeaponDamage(WeaponConfig config)
    {
        if (config == null)
            return 0;

        return Mathf.RoundToInt(
            (Mathf.Max(0, config.BaseDamageMin) +
             Mathf.Max(0, config.BaseDamageMax)) * 0.5f);
    }

    private WeaponConfig GetWeaponConfig(string weaponConfigId)
    {
        if (string.IsNullOrWhiteSpace(weaponConfigId))
            return null;

        if (_weaponConfigsById.TryGetValue(
                weaponConfigId,
                out WeaponConfig cached))
        {
            return cached;
        }

        if (_configService == null)
            return null;

        WeaponConfig config =
            _configService.GetWeaponConfigById(weaponConfigId);

        if (config != null)
            _weaponConfigsById[weaponConfigId] = config;

        return config;
    }

    private void RebuildWeaponConfigCache()
    {
        _weaponConfigsById.Clear();

        if (_configService == null)
            return;

        IReadOnlyList<WeaponConfig> configs =
            _configService.GetAllWeapons();

        if (configs == null)
            return;

        for (int i = 0; i < configs.Count; i++)
        {
            WeaponConfig config = configs[i];

            if (config == null ||
                string.IsNullOrWhiteSpace(config.Id))
            {
                continue;
            }

            _weaponConfigsById[config.Id] = config;
        }
    }

    private bool IsSystemScene()
    {
        return SceneManager.GetActiveScene().name == "SystemScene";
    }

    private void HidePanel()
    {
        _currentTargetId = string.Empty;

        if (panelRoot != null)
            panelRoot.SetActive(false);
    }

    private void ResolveSerializedReferences()
    {
        if (panelRoot == null)
            panelRoot = transform.Find("SelectedTargetInfoPanel")?.gameObject;

        if (panelRect == null && panelRoot != null)
            panelRect = panelRoot.GetComponent<RectTransform>();

        if (headerText == null && panelRoot != null)
            headerText = panelRoot
                .transform
                .Find("HeaderText")
                ?.GetComponent<TMP_Text>();

        if (headerIcon == null && panelRoot != null)
            headerIcon = panelRoot.transform.Find("HeaderIcon")?.GetComponent<Image>();

        if (rowsText == null && panelRoot != null)
            rowsText = panelRoot
                .transform
                .Find("RowsText")
                ?.GetComponent<TMP_Text>();
    }
}
