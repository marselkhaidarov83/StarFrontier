using System.Collections.Generic;
using System.Linq;

public sealed class PlayerAttackService : CustomService, IPlayerAttackService
{
    private readonly IGameSessionService _gameSessionService;
    private readonly ISystemNpcRuntimeService _npcRuntimeService;
    private readonly ISystemNpcCombatService _combatService;
    private readonly SystemSpaceLootService _spaceLootService;
    private readonly ISystemTravelService _travelService;
    private readonly SimpleEventBus _eventBus;

    private readonly Dictionary<string, int> _lastShotTickByWeapon = new();
    private readonly Dictionary<int, string> _weaponTargetNpcIdsBySlot = new();

    private int _prevTick = -1;
    private int _nextAssignmentSlotIndex;

    public string CurrentTargetNpcId { get; private set; }

    public IReadOnlyDictionary<int, string> WeaponTargetNpcIdsBySlot =>
        _weaponTargetNpcIdsBySlot;

    public PlayerAttackService()
    {
        _gameSessionService =
            Bootstrapper.Instance.ServiceRegistry.Get<IGameSessionService>();

        _npcRuntimeService =
            Bootstrapper.Instance.ServiceRegistry.Get<ISystemNpcRuntimeService>();

        _combatService =
            Bootstrapper.Instance.ServiceRegistry.Get<ISystemNpcCombatService>();

        _spaceLootService =
            Bootstrapper.Instance.ServiceRegistry.Get<SystemSpaceLootService>();

        _travelService =
            Bootstrapper.Instance.ServiceRegistry.Get<ISystemTravelService>();

        _eventBus =
            Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();

        _eventBus.Subscribe<GameTickStartedEvent>(OnGameTickStarted);
        _eventBus.Subscribe<SystemNpcDestroyedEvent>(OnNpcDestroyed);
        _eventBus.Subscribe<SpaceLootDestroyedEvent>(OnLootDestroyed);
        _eventBus.Subscribe<SystemEncounterResolvedEvent>(OnEncounterResolved);
        _eventBus.Subscribe<SystemEncounterDefeatedEvent>(OnEncounterDefeated);
        _eventBus.Subscribe<PlayerDestroyedEvent>(OnPlayerDestroyed);
        _eventBus.Subscribe<ShipEquipmentChangedEvent>(OnEquipmentChanged);
    }

    private void OnGameTickStarted(GameTickStartedEvent evt)
    {
        Tick(evt.CurrentTick);
    }

    private void OnNpcDestroyed(SystemNpcDestroyedEvent evt)
    {
        ClearNpcTarget(evt.RuntimeNpcId);
    }

    private void OnLootDestroyed(SpaceLootDestroyedEvent evt)
    {
        ClearNpcTarget(evt.LootId);
    }

    private void OnEncounterResolved(SystemEncounterResolvedEvent evt)
    {
        ClearAllCombatUiTargets();
    }

    private void OnEncounterDefeated(SystemEncounterDefeatedEvent evt)
    {
        ClearAllCombatUiTargets();
    }

    private void OnEquipmentChanged(ShipEquipmentChangedEvent evt)
    {
        ClearAllCombatUiTargets();
    }

    private void OnPlayerDestroyed(PlayerDestroyedEvent evt)
    {
        ClearAllCombatUiTargets();
    }

    private void ClearNpcTarget(string runtimeNpcId)
    {
        bool changed = false;

        if (string.Equals(
                CurrentTargetNpcId,
                runtimeNpcId,
                System.StringComparison.Ordinal))
        {
            CurrentTargetNpcId = null;
            changed = true;
        }

        List<int> slotsToClear = null;

        foreach (var pair in _weaponTargetNpcIdsBySlot)
        {
            if (string.Equals(
                    pair.Value,
                    runtimeNpcId,
                    System.StringComparison.Ordinal))
            {
                if (slotsToClear == null)
                    slotsToClear = new List<int>();

                slotsToClear.Add(pair.Key);
            }
        }

        if (slotsToClear != null)
        {
            for (int i = 0; i < slotsToClear.Count; i++)
                _weaponTargetNpcIdsBySlot.Remove(slotsToClear[i]);

            changed = true;
        }

        if (_weaponTargetNpcIdsBySlot.Count == 0)
            _nextAssignmentSlotIndex = 0;

        if (changed)
            PublishAssignmentsChanged();
    }

    // Duel presentation explicitly requests a single target for every installed weapon.
    // Do not call SetNpcDestination: the player may be retreating or flying manually.
    public void AssignAllWeaponsForDuel(string targetNpcId)
    {
        if (!_npcRuntimeService.TryGetNpc(targetNpcId, out var npc) || npc == null ||
            !npc.IsAvailableForCombat() || !npc.IsHostileToPlayer ||
            npc.CurrentSystemId != _gameSessionService?.State?.Player?.CurrentSystemId)
            return;

        var weaponIds = GetActiveShip()?.EquippedWeaponIds;
        if (weaponIds == null) return;
        int installedCount = 0;
        bool changed = CurrentTargetNpcId != targetNpcId;
        for (int i = 0; i < weaponIds.Count; i++)
        {
            if (string.IsNullOrEmpty(weaponIds[i])) continue;
            installedCount++;
            if (!_weaponTargetNpcIdsBySlot.TryGetValue(i, out string assigned) || assigned != targetNpcId)
                changed = true;
        }
        if (!changed && _weaponTargetNpcIdsBySlot.Count == installedCount) return;

        CurrentTargetNpcId = targetNpcId;
        _weaponTargetNpcIdsBySlot.Clear();
        for (int i = 0; i < weaponIds.Count; i++)
            if (!string.IsNullOrEmpty(weaponIds[i])) _weaponTargetNpcIdsBySlot[i] = targetNpcId;
        _nextAssignmentSlotIndex = 0;
        PublishAssignmentsChanged();
    }

    public void SetTarget(string targetNpcId)
    {
        if (!IsValidHostileTarget(targetNpcId))
            return;

        CurrentTargetNpcId = targetNpcId;
        _travelService?.SetNpcDestination(targetNpcId);
        PublishAssignmentsChanged();
    }

    public void SetLootTarget(string lootId)
    {
        if (!IsValidLootTarget(lootId))
            return;

        CurrentTargetNpcId = lootId;
        PublishAssignmentsChanged();
        AppLog.Info(DebugLogChannel.Loot,
            "[LOOT_TARGET_SELECTED] LootId=" + lootId);
    }

    public void AssignNextWeaponSlotToLoot(string lootId)
    {
        if (!IsValidLootTarget(lootId))
            return;

        AssignNextWeaponSlotToTarget(lootId);
    }

    public void AssignNextWeaponSlotToTarget(string targetNpcId)
    {
        if (!IsValidHostileTarget(targetNpcId) && !IsValidLootTarget(targetNpcId))
            return;

        ShipRuntimeData activeShip = GetActiveShip();

        CurrentTargetNpcId = targetNpcId;
        if (!IsValidLootTarget(targetNpcId))
            _travelService?.SetNpcDestination(targetNpcId);

        if (activeShip == null ||
            activeShip.EquippedWeaponIds == null ||
            activeShip.EquippedWeaponIds.Count == 0)
        {
            PublishAssignmentsChanged();
            return;
        }

        int weaponCount = activeShip.EquippedWeaponIds.Count;

        int assignedSlotIndex =
            ClampSlotIndex(_nextAssignmentSlotIndex, weaponCount);

        for (int offset = 0; offset < weaponCount; offset++)
        {
            int index = (assignedSlotIndex + offset) % weaponCount;
            if (string.IsNullOrEmpty(activeShip.EquippedWeaponIds[index])) continue;
            AssignWeaponSlotToTarget(index, targetNpcId);
            _nextAssignmentSlotIndex = (index + 1) % weaponCount;
            break;
        }
    }

    public void AssignWeaponSlotToTarget(
        int weaponSlotIndex,
        string targetNpcId)
    {
        if (!IsValidHostileTarget(targetNpcId) && !IsValidLootTarget(targetNpcId))
            return;

        ShipRuntimeData activeShip = GetActiveShip();

        if (activeShip == null ||
            activeShip.EquippedWeaponIds == null ||
            weaponSlotIndex < 0 ||
            weaponSlotIndex >= activeShip.EquippedWeaponIds.Count ||
            string.IsNullOrEmpty(activeShip.EquippedWeaponIds[weaponSlotIndex]))
        {
            return;
        }

        if (IsValidLootTarget(targetNpcId) &&
            Bootstrapper.Instance.ServiceRegistry.Get<IConfigService>()
                .GetWeaponConfigById(activeShip.EquippedWeaponIds[weaponSlotIndex])?.ShotType == WeaponShotType2A.Wave)
            return;

        CurrentTargetNpcId = targetNpcId;
        if (!IsValidLootTarget(targetNpcId))
            _travelService?.SetNpcDestination(targetNpcId);
        _weaponTargetNpcIdsBySlot[weaponSlotIndex] = targetNpcId;

        PublishAssignmentsChanged();

        LogCustom(
            "[PlayerAttackService] Weapon slot assigned. Slot: " +
            weaponSlotIndex +
            ", Target: " +
            targetNpcId);
    }

    public void ClearWeaponSlotTarget(int weaponSlotIndex)
    {
        if (!_weaponTargetNpcIdsBySlot.TryGetValue(
                weaponSlotIndex,
                out string clearedTargetNpcId))
        {
            return;
        }

        _weaponTargetNpcIdsBySlot.Remove(weaponSlotIndex);

        if (_weaponTargetNpcIdsBySlot.Count == 0)
            _nextAssignmentSlotIndex = 0;

        if (!string.IsNullOrWhiteSpace(CurrentTargetNpcId) &&
            string.Equals(
                CurrentTargetNpcId,
                clearedTargetNpcId,
                System.StringComparison.Ordinal) &&
            !HasAssignedWeaponForTarget(CurrentTargetNpcId))
        {
            CurrentTargetNpcId = null;
        }

        PublishAssignmentsChanged();

        LogCustom(
            "[PlayerAttackService] Weapon slot target cleared. Slot: " +
            weaponSlotIndex);
    }

    public void ClearSelectedTargetIfNoAssignedWeapons()
    {
        if (string.IsNullOrWhiteSpace(CurrentTargetNpcId))
            return;

        if (HasAssignedWeaponForTarget(CurrentTargetNpcId))
            return;

        CurrentTargetNpcId = null;
        PublishAssignmentsChanged();
    }

    private bool HasAssignedWeaponForTarget(string targetNpcId)
    {
        if (string.IsNullOrWhiteSpace(targetNpcId))
            return false;

        foreach (var pair in _weaponTargetNpcIdsBySlot)
        {
            if (string.Equals(
                    pair.Value,
                    targetNpcId,
                    System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public void ClearTarget()
    {
        ClearAllCombatUiTargets();
    }

    public void ClearAllCombatUiTargets()
    {
        CurrentTargetNpcId = null;
        _weaponTargetNpcIdsBySlot.Clear();
        _nextAssignmentSlotIndex = 0;

        _eventBus.Publish(
            CombatWeaponTargetAssignmentsChangedEvent2A.Cleared());
    }

    public void Tick(int quantTick)
    {
        if (!string.IsNullOrEmpty(_gameSessionService.State?.Player?.CurrentStationId)) return;
        if (_prevTick == quantTick)
            return;

        _prevTick = quantTick;

        ShipRuntimeData activeShip = GetActiveShip();

        if (activeShip == null)
            return;

        if (activeShip.CurrentHull <= 0)
            return;

        if (activeShip.EquippedWeaponIds == null ||
            activeShip.EquippedWeaponIds.Count == 0)
        {
            return;
        }

        RemoveInvalidAssignments(activeShip.EquippedWeaponIds.Count);

        for (int slotIndex = 0;
             slotIndex < activeShip.EquippedWeaponIds.Count;
             slotIndex++)
        {
            string weaponConfigId =
                activeShip.EquippedWeaponIds[slotIndex];

            if (string.IsNullOrWhiteSpace(weaponConfigId))
                continue;

            if (!_weaponTargetNpcIdsBySlot.TryGetValue(
                    slotIndex,
                    out string targetNpcId))
            {
                continue;
            }

            if (!IsValidHostileTarget(targetNpcId) && !IsValidLootTarget(targetNpcId))
            {
                _weaponTargetNpcIdsBySlot.Remove(slotIndex);
                PublishAssignmentsChanged();
                continue;
            }

            string weaponShotKey =
                slotIndex +
                ":" +
                weaponConfigId;

            if (_lastShotTickByWeapon.TryGetValue(
                    weaponShotKey,
                    out int lastTick))
            {
                if (lastTick == quantTick)
                    continue;
            }

            var installed = ShipLoadoutRules.Weapon(activeShip, slotIndex);
            bool fired = IsValidLootTarget(targetNpcId)
                ? _combatService.TryCreatePlayerLootProjectile(
                    targetNpcId, weaponConfigId, quantTick, installed)
                : _combatService.TryCreatePlayerProjectile(
                    targetNpcId, weaponConfigId, quantTick, installed);

            if (!fired)
                continue;

            _lastShotTickByWeapon[weaponShotKey] =
                quantTick;

            LogCustom(
                "[AttackTickDebug] Player weapon slot fired. Tick: " +
                quantTick +
                ", Slot: " +
                slotIndex +
                ", Weapon: " +
                weaponConfigId +
                ", Target: " +
                targetNpcId);
        }
    }

    private void RemoveInvalidAssignments(int weaponCount)
    {
        List<int> invalidSlots = null;

        foreach (var pair in _weaponTargetNpcIdsBySlot)
        {
            if (pair.Key < 0 ||
                pair.Key >= weaponCount ||
                (!IsValidHostileTarget(pair.Value) && !IsValidLootTarget(pair.Value)))
            {
                if (invalidSlots == null)
                    invalidSlots = new List<int>();

                invalidSlots.Add(pair.Key);
            }
        }

        bool changed = false;

        if (!string.IsNullOrWhiteSpace(CurrentTargetNpcId) &&
            !IsValidHostileTarget(CurrentTargetNpcId) &&
            !IsValidLootTarget(CurrentTargetNpcId))
        {
            CurrentTargetNpcId = null;
            changed = true;
        }

        if (invalidSlots != null)
        {
            for (int i = 0; i < invalidSlots.Count; i++)
                _weaponTargetNpcIdsBySlot.Remove(invalidSlots[i]);

            changed = true;
        }

        if (changed)
            PublishAssignmentsChanged();
    }

    private bool IsValidHostileTarget(string targetNpcId)
    {
        if (string.IsNullOrWhiteSpace(targetNpcId))
            return false;

        if (IsValidLootTarget(targetNpcId))
            return true;

        if (!_npcRuntimeService.TryGetNpc(
                targetNpcId,
                out SystemNpcRuntimeState npc))
        {
            return false;
        }

        return npc.IsAlive &&
               npc.IsHostileToPlayer &&
               !npc.IsOnPlanet;
    }

    private bool IsValidLootTarget(string lootId)
    {
        if (string.IsNullOrWhiteSpace(lootId) || _spaceLootService == null ||
            _gameSessionService?.State?.Player == null)
            return false;

        string systemId = _gameSessionService.State.Player.CurrentSystemId;
        if (_gameSessionService.State.Player.IsOnPlanet())
            return false;

        foreach (SpaceLootRuntimeState drop in _spaceLootService.Loot)
            if (drop != null && drop.LootId == lootId && drop.SystemId == systemId)
                return true;

        return false;
    }

    private ShipRuntimeData GetActiveShip()
    {
        if (_gameSessionService?.State?.Player == null)
            return null;

        return _gameSessionService
            .State
            .Player
            .PlayerShipState
            .GetActiveShip();
    }

    private int ClampSlotIndex(int slotIndex, int weaponCount)
    {
        if (weaponCount <= 0)
            return 0;

        if (slotIndex < 0)
            return 0;

        if (slotIndex >= weaponCount)
            return 0;

        return slotIndex;
    }

    private void PublishAssignmentsChanged()
    {
        ShipRuntimeData activeShip = GetActiveShip();

        if (activeShip == null ||
            activeShip.EquippedWeaponIds == null)
        {
            _eventBus.Publish(
                new CombatWeaponTargetAssignmentsChangedEvent2A(
                    CurrentTargetNpcId,
                    System.Array.Empty<CombatWeaponTargetAssignment2A>()));

            return;
        }

        CombatWeaponTargetAssignment2A[] assignments =
            _weaponTargetNpcIdsBySlot
                .OrderBy(pair => pair.Key)
                .Select(pair =>
                {
                    string weaponConfigId =
                        pair.Key >= 0 &&
                        pair.Key < activeShip.EquippedWeaponIds.Count
                            ? activeShip.EquippedWeaponIds[pair.Key]
                            : string.Empty;

                    return new CombatWeaponTargetAssignment2A(
                        pair.Key,
                        weaponConfigId,
                        pair.Value);
                })
                .ToArray();

        _eventBus.Publish(
            new CombatWeaponTargetAssignmentsChangedEvent2A(
                CurrentTargetNpcId,
                assignments));
    }
}
