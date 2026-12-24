using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class SystemNpcRuntimeService : CustomService, ISystemNpcRuntimeService
{
    private readonly List<SystemNpcRuntimeState> _npcs = new();
    private readonly Dictionary<string, SystemNpcRuntimeState> _npcByRuntimeId = new();
    private readonly SimpleEventBus _eventBus;
    private readonly IDamageService2A _damageService;
    private readonly ISystemEncounterService _encounterService;

    public IReadOnlyList<SystemNpcRuntimeState> Npcs => _npcs;

    private static void TraceReconRuntime(string action, SystemNpcRuntimeState npc, bool includeStack = false)
    {
        if (!StartingPathService.IsReconApparatusId(npc?.RuntimeNpcId)) return;
        string stack = includeStack ? "\n" + System.Environment.StackTrace : string.Empty;
        Debug.Log($"[E05Apparatus] {action} id={npc.RuntimeNpcId} system={npc.CurrentSystemId} " +
            $"position={npc.CurrentPosition} alive={npc.IsAlive} frame={Time.frameCount}{stack}");
    }

    public SystemNpcRuntimeService()
    {
        _debugStop = false;
        _eventBus = Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();
        _damageService = ResolveDamageService();
        _encounterService = ResolveEncounterService();
    }

    public void AddNpc(SystemNpcRuntimeState npc)
    {
        if (npc == null)
            return;

        if (string.IsNullOrWhiteSpace(npc.RuntimeNpcId))
            return;

        if (_npcByRuntimeId.ContainsKey(npc.RuntimeNpcId))
            return;

        SystemNpcMovementTime2A.Reset(npc, SystemNpcMovementTime2A.Now);

        _npcs.Add(npc);
        _npcByRuntimeId[npc.RuntimeNpcId] = npc;

        _eventBus.Publish(new SystemNpcCreatedEvent(
            npc.RuntimeNpcId,
            npc.NpcType,
            npc.ConfigId,
            npc.CurrentSystemId));

        TraceReconRuntime("RuntimeAdded", npc);
        AppLog.Info(DebugLogChannel.NpcMovement,
            $"[NPC_COUNT] NPC spawned. TotalNpcs: {_npcs.Count}, Id: {npc.RuntimeNpcId}, Type: {npc.NpcType}, Config: {npc.ConfigId}, System: {npc.CurrentSystemId}");

        LogCustom(
            $"NPC added. TotalNpcs: {_npcs.Count}, Id: {npc.RuntimeNpcId}, Type: {npc.NpcType}, Config: {npc.ConfigId}, System: {npc.CurrentSystemId}");
    }

    public bool TryGetNpc(string runtimeNpcId, out SystemNpcRuntimeState npc)
    {
        npc = null;

        if (string.IsNullOrWhiteSpace(runtimeNpcId))
            return false;

        return _npcByRuntimeId.TryGetValue(runtimeNpcId, out npc) &&
               npc != null;
    }

    public IReadOnlyList<SystemNpcRuntimeState> GetAliveNpcsInSystem(string systemId)
    {
        return _npcs
            .Where(x => x.IsAlive && x.CurrentSystemId == systemId)
            .ToList();
    }

    public IReadOnlyList<SystemNpcRuntimeState> GetAliveNpcsByGroupId(string groupId)
    {
        return _npcs
            .Where(x => x.IsAlive && x.GroupRuntimeId == groupId)
            .ToList();
    }

    public IReadOnlyList<SystemNpcRuntimeState> GetAliveNpcsInSystemByType(
        string systemId,
        SystemNpcType npcType)
    {
        return _npcs
            .Where(x =>
                x.IsAlive &&
                x.CurrentSystemId == systemId &&
                x.NpcType == npcType)
            .ToList();
    }

    public IReadOnlyList<SystemNpcRuntimeState> GetAliveNpcsBySpawnRule(
        string systemId,
        string spawnRuleId,
        SystemNpcType npcType)
    {
        return _npcs
            .Where(x =>
                x.IsAlive &&
                x.OriginSystemId == systemId &&
                x.NpcType == npcType &&
                x.SpawnRuleId == spawnRuleId)
            .ToList();
    }

    public IReadOnlyList<SystemNpcRuntimeState> GetAliveEnemyGroupsInSystem(
        string systemId)
    {
        return _npcs
            .Where(npc =>
                npc.IsAlive &&
                npc.CurrentSystemId == systemId &&
                npc.NpcType == SystemNpcType.Enemy)
            .GroupBy(npc =>
                string.IsNullOrEmpty(npc.GroupRuntimeId)
                    ? npc.RuntimeNpcId
                    : npc.GroupRuntimeId)
            .Select(group => group.First())
            .ToList();
    }

    public IReadOnlyList<SystemNpcRuntimeState> GetAliveEnemyGroupsByRule(
        string systemId,
        string groupRuleId)
    {
        return _npcs
            .Where(x =>
                x.IsAlive &&
                x.CurrentSystemId == systemId &&
                x.NpcType == SystemNpcType.Enemy &&
                x.SpawnRuleId == groupRuleId)
            .GroupBy(x => x.GroupRuntimeId)
            .Select(g => g.First())
            .ToList();
    }

    public void UpdateNpcPosition(string runtimeNpcId, Vector3 position)
    {
        if (!TryGetNpc(runtimeNpcId, out SystemNpcRuntimeState npc))
            return;

        if (!npc.IsAlive)
            return;

        npc.CurrentPosition = position;

        _eventBus.Publish(new SystemNpcPositionChangedEvent(
            npc.RuntimeNpcId,
            npc.CurrentSystemId,
            npc.CurrentPosition));
    }

    public CombatDamageResult2A ApplyDamage(
        string runtimeNpcId,
        int damage,
        bool killedByPlayer,
        bool damagedByPlayer)
    {
        if (!TryGetNpc(runtimeNpcId, out SystemNpcRuntimeState npc))
            return default;

        if (!npc.IsAlive || (npc.IsTraining && (!npc.TrainingCombatant || !npc.IsAggressiveToPlayer || (!killedByPlayer && !damagedByPlayer))))
            return default;

        int hullBefore = npc.CurrentHull;
        int shieldBefore = npc.CurrentShield;
        CombatDamageResult2A result = _damageService.ApplyDamage(
            npc.CurrentShield,
            npc.CurrentHull,
            damage);

        if (result.AppliedDamage <= 0)
            return default;

        // Start participation while the victim is still included in the alive count.
        if (npc.IsEnemy && (killedByPlayer || damagedByPlayer) &&
            Bootstrapper.Instance.ServiceRegistry.TryGet<IMissionService>(out var battleMissions))
            battleMissions.ObserveBattleParticipation(npc.CurrentSystemId);

        npc.ApplyDamageResult(
            result.CurrentShield,
            result.CurrentHull);

        // Publish the actual lethal transition before other subscribers can clear assigned targets.
        // DespawnNpc deliberately continues to publish only SystemNpcDestroyedEvent.
        if (!npc.IsAlive)
            _eventBus.Publish(new SystemNpcDeathConfirmedEvent2A(
                npc.RuntimeNpcId, npc.NpcType, npc.CurrentSystemId));

        if (!npc.IsTraining && Bootstrapper.Instance.ServiceRegistry.TryGet<SystemSpaceLootService>(out var spaceLoot))
            NpcLootProcessor.ProcessDamage(npc, hullBefore, shieldBefore, GetCurrentQuantTick(),
                Bootstrapper.Instance.ServiceRegistry.Get<IConfigService>(), spaceLoot);

        if (killedByPlayer || damagedByPlayer)
        {
            npc.WasDamagedByPlayer = true;

            if (npc.IsPirate || npc.IsTraining)
                npc.IsAggressiveToPlayer = true;
            if (npc.IsTraining && npc.TrainingCombatant && npc.IsAlive)
                npc.CurrentBehavior = SystemNpcBehaviorType.EngageEnemies;
        }

        _eventBus.Publish(new SystemNpcDamagedEvent(
            npc.RuntimeNpcId,
            result.AppliedDamage,
            npc.CurrentHull,
            npc.CurrentShield));

        if (!npc.IsAlive)
            DestroyNpc(npc, killedByPlayer);

        return result;
    }

    public void ClearAll()
    {
        foreach (var npc in _npcs)
            TraceReconRuntime("RuntimeClearAll", npc, includeStack: true);
        _npcs.Clear();
        _npcByRuntimeId.Clear();
    }

    public void RestoreNpc(SystemNpcRuntimeState npc)
    {
        if (npc == null)
            return;

        if (string.IsNullOrWhiteSpace(npc.RuntimeNpcId))
            return;

        if (_npcByRuntimeId.TryGetValue(
                npc.RuntimeNpcId,
                out SystemNpcRuntimeState existingNpc))
        {
            _npcs.Remove(existingNpc);
            _npcByRuntimeId.Remove(npc.RuntimeNpcId);
        }
        else
        {
            _npcs.RemoveAll(x => x.RuntimeNpcId == npc.RuntimeNpcId);
        }

        SystemNpcMovementTime2A.Reset(npc, SystemNpcMovementTime2A.Now);

        _npcs.Add(npc);
        _npcByRuntimeId[npc.RuntimeNpcId] = npc;

        _eventBus.Publish(new SystemNpcCreatedEvent(
            npc.RuntimeNpcId,
            npc.NpcType,
            npc.ConfigId,
            npc.CurrentSystemId));

        TraceReconRuntime("RuntimeRestored", npc);
        LogCustom(
            $"[SystemNpcRuntimeService] NPC restored. Id: {npc.RuntimeNpcId}, Type: {npc.NpcType}, Config: {npc.ConfigId}, System: {npc.CurrentSystemId}, Alive: {npc.IsAlive}");
    }

    public void RestoreNpcs(IEnumerable<SystemNpcRuntimeState> npcs)
    {
        if (npcs == null)
            return;

        foreach (var npc in npcs)
            RestoreNpc(npc);
    }

    private void DestroyNpc(
    SystemNpcRuntimeState npc,
    bool killedByPlayer)
    {
        npc.WasKilledByPlayer = killedByPlayer;
        npc.DestroyedAtTick = GetCurrentQuantTick();
        npc.NextRespawnTick = npc.IsTraining ? 0 : ScheduleRespawn(npc);

        if (npc.IsEnemy && killedByPlayer && Bootstrapper.Instance.ServiceRegistry.TryGet<IMissionService>(out var missions))
            missions.RecordBattleKill(npc.RuntimeNpcId + ":" + npc.DestroyedAtTick, npc.CurrentSystemId,
                Bootstrapper.Instance.ServiceRegistry.Get<IConfigService>().GetEnemyConfigById(npc.ConfigId)?.Level ?? 0);

        if (_encounterService?.Current?.SystemId == npc.CurrentSystemId)
        {
            if (npc.IsEnemy)
            {
                _encounterService.RegisterEnemyDestroyed(killedByPlayer);
                if (_encounterService.Current?.EnemiesAlive == 0 &&
                    Bootstrapper.Instance.ServiceRegistry.TryGet<IMissionService>(out var battleMissions))
                    battleMissions.ResolveBattle(_encounterService.Current.EncounterId, npc.CurrentSystemId, true);
            }
            else if (npc.IsAlly)
                _encounterService.RegisterAllyDestroyed();
        }

        PublishNpcDestroyedEvent(
            npc,
            killedByPlayer);

        LogCustom(
            $"[SystemNpcRuntimeService] NPC destroyed. Id: {npc.RuntimeNpcId}, Type: {npc.NpcType}, KilledByPlayer: {killedByPlayer}");

        TryLiberateCurrentEnemyOwnedSystemAfterEnemyKilled(
            npc,
            killedByPlayer);
    }

    private void TryLiberateCurrentEnemyOwnedSystemAfterEnemyKilled(
        SystemNpcRuntimeState killedNpc,
        bool killedByPlayer)
    {
        if (killedNpc == null ||
            !killedNpc.IsEnemy ||
            !killedByPlayer)
        {
            return;
        }

        string systemId =
            killedNpc.CurrentSystemId;

        if (string.IsNullOrWhiteSpace(systemId))
            return;

        if (!IsCurrentPlayerSystem(systemId))
            return;

        if (!Bootstrapper.Instance.ServiceRegistry.TryGet<
                ISystemSecurityService>(
                out ISystemSecurityService systemSecurityService))
        {
            return;
        }

        if (!systemSecurityService.TryGetSystemStatus(
                systemId,
                out StarSystemStatus systemStatus))
        {
            return;
        }

        if (systemStatus != StarSystemStatus.Captured)
            return;

        int aliveEnemiesInSystem =
            GetAliveNpcsInSystemByType(
                systemId,
                SystemNpcType.Enemy).Count;

        AppLog.Info(DebugLogChannel.NpcMovement,
            "[EnemyOwnedSystemLiberation] CHECK" +
            " | SystemId=" + systemId +
            " | KilledNpcId=" + killedNpc.RuntimeNpcId +
            " | AliveEnemiesInSystem=" + aliveEnemiesInSystem +
            " | Status=" + systemStatus);

        if (aliveEnemiesInSystem > 0)
            return;

        bool liberated =
            systemSecurityService.LiberateSystemByPlayer(systemId);

        AppLog.Info(DebugLogChannel.NpcMovement,
            "[EnemyOwnedSystemLiberation] APPLY" +
            " | SystemId=" + systemId +
            " | Liberated=" + liberated +
            " | KilledNpcId=" + killedNpc.RuntimeNpcId);
    }

    private bool IsCurrentPlayerSystem(string systemId)
    {
        if (string.IsNullOrWhiteSpace(systemId))
            return false;

        if (Bootstrapper.Instance == null ||
            Bootstrapper.Instance.ServiceRegistry == null)
        {
            return false;
        }

        if (!Bootstrapper.Instance.ServiceRegistry.TryGet<
                IGameSessionService>(
                out IGameSessionService gameSessionService))
        {
            return false;
        }

        GameRuntimeState gameState =
            gameSessionService.State;

        if (gameState == null ||
            gameState.Galaxy == null)
        {
            return false;
        }

        return string.Equals(
            gameState.Galaxy.CurrentSystemId,
            systemId,
            System.StringComparison.Ordinal);
    }

    private int GetCurrentQuantTick()
    {
        if (Bootstrapper.Instance == null ||
            Bootstrapper.Instance.ServiceRegistry == null)
            return 1;

        if (Bootstrapper.Instance.ServiceRegistry.TryGet<IGameTimeService>(
                out IGameTimeService gameTimeService))
            return Mathf.Max(1, gameTimeService.CurrentQuantTick);

        return 1;
    }

    private int ScheduleRespawn(SystemNpcRuntimeState npc)
    {
        if (npc == null)
            return 0;

        if (Bootstrapper.Instance == null ||
            Bootstrapper.Instance.ServiceRegistry == null)
            return 0;

        if (!Bootstrapper.Instance.ServiceRegistry.TryGet<
                ISystemNpcPopulationService>(
                out ISystemNpcPopulationService populationService))
            return 0;

        int nextRespawnTick = populationService.ScheduleRespawn(
            npc,
            npc.DestroyedAtTick);

        if (nextRespawnTick <= 0 ||
            string.IsNullOrWhiteSpace(npc.GroupRuntimeId))
            return nextRespawnTick;

        for (int i = 0; i < _npcs.Count; i++)
        {
            SystemNpcRuntimeState groupNpc = _npcs[i];

            if (groupNpc == null || groupNpc.IsAlive)
                continue;

            if (groupNpc.GroupRuntimeId != npc.GroupRuntimeId)
                continue;

            groupNpc.NextRespawnTick = nextRespawnTick;
        }

        return nextRespawnTick;
    }

    private static IDamageService2A ResolveDamageService()
    {
        if (Bootstrapper.Instance != null &&
            Bootstrapper.Instance.ServiceRegistry != null &&
            Bootstrapper.Instance.ServiceRegistry.TryGet(out IDamageService2A damageService))
            return damageService;

        return new DamageService2A();
    }

    private static ISystemEncounterService ResolveEncounterService()
    {
        if (Bootstrapper.Instance != null &&
            Bootstrapper.Instance.ServiceRegistry != null &&
            Bootstrapper.Instance.ServiceRegistry.TryGet(out ISystemEncounterService encounterService))
            return encounterService;

        return null;
    }

    public bool DespawnNpc(string runtimeNpcId)
    {
        if (string.IsNullOrWhiteSpace(runtimeNpcId))
        {
            AppLog.Warning(DebugLogChannel.NpcMovement,
                typeof(SystemNpcRuntimeService),
                "DespawnNpc failed. RuntimeNpcId is empty.");
            return false;
        }

        if (!TryGetNpc(runtimeNpcId, out SystemNpcRuntimeState npc) || npc == null)
        {
            AppLog.Warning(DebugLogChannel.NpcMovement,
                typeof(SystemNpcRuntimeService),
                "DespawnNpc failed. NPC not found. RuntimeNpcId: " +
                runtimeNpcId);

            return false;
        }

        TraceReconRuntime("RuntimeDespawn", npc);
        _npcs.Remove(npc);
        _npcByRuntimeId.Remove(runtimeNpcId);

        PublishNpcDestroyedEvent(
            npc,
            false);

        LogCustom(
            $"[SystemNpcRuntimeService] NPC despawned. Id: {npc.RuntimeNpcId}, Type: {npc.NpcType}");

        return true;
    }

    private void PublishNpcDestroyedEvent(
    SystemNpcRuntimeState npc,
    bool killedByPlayer)
    {
        if (npc == null)
            return;

        TraceReconRuntime("RuntimeDestroyedEvent", npc, includeStack: true);
        _eventBus.Publish(new SystemNpcDestroyedEvent(
            npc.GroupRuntimeId,
            npc.RuntimeNpcId,
            npc.NpcType,
            npc.CurrentSystemId,
            killedByPlayer,
            npc.CurrentPosition));
    }

    public bool KillNpc(string runtimeNpcId, bool killedByPlayer)
    {
        if (string.IsNullOrWhiteSpace(runtimeNpcId))
        {
            AppLog.Warning(DebugLogChannel.NpcMovement,
                typeof(SystemNpcRuntimeService),
                "KillNpc failed. RuntimeNpcId is empty.");
            return false;
        }

        if (!TryGetNpc(runtimeNpcId, out SystemNpcRuntimeState npc) || npc == null)
        {
            AppLog.Warning(DebugLogChannel.NpcMovement,
                typeof(SystemNpcRuntimeService),
                "KillNpc failed. NPC not found. RuntimeNpcId: " +
                runtimeNpcId);

            return false;
        }

        if (!npc.IsAlive || npc.LifeState != SystemNpcLifeState.Alive)
        {
            AppLog.Warning(DebugLogChannel.NpcMovement,
                typeof(SystemNpcRuntimeService),
                "KillNpc failed. NPC is not alive. RuntimeNpcId: " +
                runtimeNpcId +
                ", LifeState: " +
                npc.LifeState);

            return false;
        }

        int lethalDamage =
            Mathf.Max(
                npc.CurrentHull + npc.CurrentShield,
                999999);

        ApplyDamage(
            runtimeNpcId,
            lethalDamage,
            killedByPlayer,
            true);

        return !npc.IsAlive ||
               npc.LifeState == SystemNpcLifeState.Destroyed;
    }

    public bool ResetNpc(string runtimeNpcId)
    {
        if (string.IsNullOrWhiteSpace(runtimeNpcId))
        {
            AppLog.Warning(DebugLogChannel.NpcMovement,
                typeof(SystemNpcRuntimeService),
                "ResetNpc failed. RuntimeNpcId is empty.");
            return false;
        }

        if (!TryGetNpc(runtimeNpcId, out SystemNpcRuntimeState npc) || npc == null)
        {
            AppLog.Warning(DebugLogChannel.NpcMovement,
                typeof(SystemNpcRuntimeService),
                "ResetNpc failed. NPC not found. RuntimeNpcId: " +
                runtimeNpcId);

            return false;
        }

        npc.IsAlive = true;
        npc.LifeState = SystemNpcLifeState.Alive;
        npc.DestroyedAtTick = 0;
        npc.NextRespawnTick = 0;

        SystemNpcMovementTime2A.Reset(npc, SystemNpcMovementTime2A.Now);

        npc.CurrentHull = npc.MaxHull;
        npc.CurrentShield = npc.MaxShield;
        npc.CurrentEnergy = npc.MaxEnergy;

        npc.WasKilledByPlayer = false;
        npc.WasDamagedByPlayer = false;
        npc.IsFighting = false;
        npc.IsAggressiveToPlayer = false;

        npc.CurrentTargetRuntimeNpcId = null;
        npc.BehaviorTargetRuntimeNpcId = null;

        npc.PrevBehavior = SystemNpcBehaviorType.None;

        npc.CurrentBehavior = npc.IsEnemy
            ? SystemNpcBehaviorType.EngageEnemies
            : SystemNpcBehaviorType.StayOnPlanetForDays;

        npc.CombatState = npc.IsEnemy
            ? SystemNpcCombatState.SearchingTarget
            : SystemNpcCombatState.None;

        npc.TravelState = npc.IsOnPlanet
            ? SystemNpcTravelState.OnPlanet
            : SystemNpcTravelState.Idle;

        npc.StartPosition = npc.CurrentPosition;
        npc.TargetPosition = npc.CurrentPosition;
        npc.CurrentMovementTargetPosition = npc.CurrentPosition;
        npc.TickMovementTargetPosition = npc.CurrentPosition;
        npc.TickMovementArrived = true;

        _eventBus.Publish(new SystemNpcCreatedEvent(
            npc.RuntimeNpcId,
            npc.NpcType,
            npc.ConfigId,
            npc.CurrentSystemId));

        _eventBus.Publish(new SystemNpcPositionChangedEvent(
            npc.RuntimeNpcId,
            npc.CurrentSystemId,
            npc.CurrentPosition));

        LogCustom(
            $"[SystemNpcRuntimeService] NPC reset. Id: {npc.RuntimeNpcId}, Type: {npc.NpcType}");

        return true;
    }

    public bool AnnihilateNpc(string runtimeNpcId)
    {
        LogNpcAnnihilation(
            "[NPC_ANNIHILATION_RUNTIME_REQUEST]" +
            " RuntimeNpcId=" + runtimeNpcId);

        if (string.IsNullOrWhiteSpace(runtimeNpcId))
        {
            LogNpcAnnihilation(
                "[NPC_ANNIHILATION_RUNTIME_RESULT]" +
                " Result=False" +
                " | Reason=EmptyRuntimeNpcId");

            return false;
        }

        if (!TryGetNpc(runtimeNpcId, out SystemNpcRuntimeState npc) ||
            npc == null)
        {
            LogNpcAnnihilation(
                "[NPC_ANNIHILATION_RUNTIME_RESULT]" +
                " Result=False" +
                " | Reason=NpcNotFound" +
                " | RuntimeNpcId=" + runtimeNpcId);

            return false;
        }

        LogNpcAnnihilation(
            "[NPC_ANNIHILATION_RUNTIME_BEFORE]" +
            " RuntimeNpcId=" + npc.RuntimeNpcId +
            " | Type=" + npc.NpcType +
            " | ConfigId=" + npc.ConfigId +
            " | SystemId=" + npc.CurrentSystemId +
            " | PlanetId=" + npc.CurrentPlanetId +
            " | IsAlive=" + npc.IsAlive +
            " | LifeState=" + npc.LifeState +
            " | IsOnPlanet=" + npc.IsOnPlanet +
            " | CurrentBehavior=" + npc.CurrentBehavior +
            " | HasActiveBehavior=" + npc.HasActiveBehavior);

        if (!npc.IsAlive || npc.LifeState != SystemNpcLifeState.Alive)
        {
            LogNpcAnnihilation(
                "[NPC_ANNIHILATION_RUNTIME_RESULT]" +
                " Result=False" +
                " | Reason=NpcNotAlive" +
                " | RuntimeNpcId=" + npc.RuntimeNpcId +
                " | IsAlive=" + npc.IsAlive +
                " | LifeState=" + npc.LifeState);

            return false;
        }

        npc.Annihilate();

        npc.CurrentHull = 0;
        npc.CurrentShield = 0;
        npc.CurrentEnergy = 0;

        npc.PrevBehavior = SystemNpcBehaviorType.AnnihilateOnPlanet;
        npc.CurrentBehavior = SystemNpcBehaviorType.None;
        npc.BehaviorStartedTick = 0;
        npc.BehaviorEndsTick = 0;
        npc.DaysToStayOnPlanet = 0;
        npc.DaysStayedOnPlanet = 0;

        npc.TargetSystemId = null;
        npc.TargetSystemExitPoint = Vector3.zero;
        npc.TargetSystemEntryPoint = Vector3.zero;
        npc.TargetPlanetId = null;
        npc.TargetPosition = Vector3.zero;
        npc.CurrentMovementTargetPosition = Vector3.zero;
        npc.TickMovementTargetPosition = Vector3.zero;
        npc.TravelProgress01 = 1f;
        npc.TravelStartTick = 0;
        npc.TravelEndTick = 0;

        npc.BehaviorTargetRuntimeNpcId = null;
        npc.CurrentTargetRuntimeNpcId = null;
        npc.IsFighting = false;
        npc.CombatState = SystemNpcCombatState.None;
        npc.WasKilledByPlayer = false;
        npc.WasDamagedByPlayer = false;

        npc.DestroyedAtTick = GetCurrentQuantTick();
        npc.NextRespawnTick = ScheduleRespawn(npc);

        PublishNpcDestroyedEvent(
            npc,
            false);

        LogNpcAnnihilation(
            "[NPC_ANNIHILATION_RUNTIME_RESULT]" +
            " Result=True" +
            " | RuntimeNpcId=" + npc.RuntimeNpcId +
            " | Type=" + npc.NpcType +
            " | ConfigId=" + npc.ConfigId +
            " | SystemId=" + npc.CurrentSystemId +
            " | PlanetId=" + npc.CurrentPlanetId +
            " | IsAlive=" + npc.IsAlive +
            " | LifeState=" + npc.LifeState +
            " | DestroyedAtTick=" + npc.DestroyedAtTick +
            " | NextRespawnTick=" + npc.NextRespawnTick +
            " | AliveNpcs=" + CountAliveNpcs() +
            " | TotalNpcs=" + _npcs.Count);

        return true;
    }

    private int CountAliveNpcs()
    {
        int count = 0;

        for (int i = 0; i < _npcs.Count; i++)
        {
            SystemNpcRuntimeState npc = _npcs[i];

            if (npc != null && npc.IsAlive)
                count++;
        }

        return count;
    }

    private void LogNpcAnnihilation(string message)
    {
        if (Bootstrapper.Instance == null ||
            !Bootstrapper.Instance.IsPerformanceLogEnabled(
                DebugLogPerformanceArea.NpcAnnihilation))
        {
            return;
        }

        Bootstrapper.Instance.LogPerformance(
            DebugLogPerformanceArea.NpcAnnihilation,
            message);
    }
}
