using System;
using UnityEngine;

public sealed partial class StartingPathService
{
    private const int AllTrophies = 15;
    private const float ReconApproachOffset = 36f;
    private const string DronePrefix = "starting_path_m04_";
    public static bool IsTrainingDroneId(string id) => id?.StartsWith(DronePrefix, StringComparison.Ordinal) == true;
    private const string TrophyPrefix = "starting_path_trophy_";

    public bool IsReconMission(string missionId) =>
        !string.IsNullOrEmpty(missionId) && missionId == Progress?.ReconId;

    public static bool IsReconApparatusId(string id) =>
        !string.IsNullOrEmpty(id) && id.StartsWith("starting_path_m03_", StringComparison.Ordinal) &&
        id.EndsWith("_signal", StringComparison.Ordinal);

    public SystemNpcRuntimeState ReconApparatus => Step == StartingPathStep.Recon && !Paid(Progress.ReconId)
        ? Progress.TrainingObject : null;

    public SystemNpcRuntimeState TrainingMapObject => Step == StartingPathStep.TrainingCombat
        ? Progress.TrainingObject : ReconApparatus;

    public bool IsAwaitingReconAcceptance =>
        (Step is StartingPathStep.AcceptRecon or StartingPathStep.Recon) &&
        AtTradeDestination && !HasActiveRecon && !Paid(Progress.ReconId);

    public bool ShouldHighlightReconTakeoff => Step == StartingPathStep.Recon && AtTradeDestination &&
        HasActiveRecon && !ReconScanned && CurrentStory.Cue == default;

    public bool ShouldGuideReconInSpace => Step == StartingPathStep.Recon && HasActiveRecon &&
        !ReconScanned && CurrentStory.Cue == default && IsInTrainingSpace() && !IsFlyingToReconObject;

    internal void ResetUnfinishedReconOnLoad()
    {
        if (Step != StartingPathStep.Recon) return;
        var mission = _missions.GetMissionById(Progress.ReconId);
        if (mission?.Objective == null ||
            mission.Status is not (MissionStatus.Accepted or MissionStatus.InProgress) ||
            mission.Objective.CurrentAmount >= mission.Objective.RequiredAmount)
            return;

        Progress.ReconFlightStarted = false;
        if (CurrentStory.Cue == StartingPathStoryCue.ReconObject)
            Progress.StoryPage = 0;
        Progress.PendingStory?.Remove(StartingPathStoryCue.ReconObject);
    }

    internal void CancelUnfinishedReconRouteOnLoad()
    {
        if (!ReconScanned && IsFlyingToReconObject)
            Registry.Get<ISystemTravelService>().CancelTravel();
    }

    public bool IsFlyingToReconObject
    {
        get
        {
            var target = Progress?.TrainingObject;
            if (Step != StartingPathStep.Recon || target == null || !IsInTrainingSpace()) return false;
            var travel = Registry.Get<ISystemTravelService>().State;
            if (travel?.IsFlying != true || travel.Destination?.Type != TravelDestinationType.MapPoint)
                return false;

            // Route planning can adjust the endpoint, but the selected map point remains unchanged.
            Vector2 selectedPoint = travel.Destination.FixedMapPosition;
            return (selectedPoint - (Vector2)ReconApproachPoint(target)).sqrMagnitude < 1f ||
                (selectedPoint - (Vector2)target.CurrentPosition).sqrMagnitude < 1f;
        }
    }

    private static Vector3 ReconApproachPoint(SystemNpcRuntimeState target) =>
        target.CurrentPosition + Vector3.down * ReconApproachOffset;

    public MissionInstanceData GetReconOffer()
    {
        if (!IsAwaitingReconAcceptance || CurrentStory.Cue != default) return null;
        var template = Tutorial.TrainingReconTemplate;
        if (template == null) return null;
        var mission = _missions.GetMissionById(Progress.ReconId);
        if (mission?.Status != MissionStatus.Available)
        {
            string existingObjectId = Progress.TrainingObject?.RuntimeNpcId;
            Progress.ReconId = "starting_path_m03_" + Guid.NewGuid().ToString("N");
            Progress.ReconFlightStarted = false;
            mission = new MissionInstanceData
            {
                MissionRuntimeId = Progress.ReconId, TemplateId = template.Id,
                Title = "Неизвестный объект",
                Description = "Подойдите к источнику сигнала на дальность радара с исправным сканером. Сдайте отчёт на планете.",
                SourceSystemId = TradeSystem.Id, SourcePlanetId = Tutorial.TradeDestination.Id,
                TargetSystemId = TradeSystem.Id, TrainingReconObjectId = existingObjectId ?? Progress.ReconId + "_signal",
                MissionType = MissionType.Recon, Status = MissionStatus.Available,
                Reward = new MissionRewardData { Credits = template.RewardCredits, Xp = template.XpRewardMin },
                Objective = new MissionObjectiveData
                {
                    TargetSystemId = TradeSystem.Id, RequiredAmount = 1
                }
            };
            AddOffer(mission);
        }
        return mission;
    }

    public bool TryAcceptRecon(string missionId)
    {
        if (!IsReconMission(missionId) || !IsAwaitingReconAcceptance || CurrentStory.Cue != default)
            return false;
        var mission = _missions.GetMissionById(missionId);
        if (mission?.Status != MissionStatus.Available) return false;
        if (!_missions.AcceptMission(mission.MissionRuntimeId)) return false;
        if (Step != StartingPathStep.Recon) SetStep(StartingPathStep.Recon);
        return true;
    }

    public bool IsTrainingMission(string id) => IsTrainingDroneId(id) && id == Progress?.TrainingNpcId;
    public bool IsAwaitingTrainingAcceptance => Step == StartingPathStep.AcceptTraining && AtTradeDestination;
    public bool ShouldHighlightTrainingTakeoff => Step == StartingPathStep.TrainingCombat && AtTradeDestination &&
        CurrentStory.Cue == default;
    private bool OnTrainingMissionMap => TradeSystem != null && !string.IsNullOrEmpty(Player?.CurrentSystemId) &&
        Registry.Get<IPlayerCombatTargetService>().IsPlayerAvailableInSystem(Player.CurrentSystemId);
    public bool OutsideTrainingSystem => Player?.CurrentSystemId != TutorialTradeSystemId;
    public bool ShouldGuideTrainingInSpace => Step == StartingPathStep.TrainingCombat &&
        CurrentStory.Cue == default && OnTrainingMissionMap && ActiveMission(Progress.TrainingNpcId) &&
        (OutsideTrainingSystem || (Progress.TrainingObject?.IsAggressiveToPlayer != true && !IsDroneRoute()));

    public enum BattleHint { None, Enemy, Weapon, CombatMode, Step, Fight }

    public bool AwaitingTrainingStep => Step == StartingPathStep.TrainingCombat &&
        Progress.TrainingObject?.IsAggressiveToPlayer == true && !Progress.TrainingStepped && IsInTrainingSpace();

    public bool ShowFightPrompt => Progress?.TrainingStepped == true && GetBattleHint(false) == BattleHint.Fight;

    public BattleHint GetBattleHint(bool combatModeActive)
    {
        if (Step != StartingPathStep.TrainingCombat || CurrentStory.Cue != default ||
            Progress.TrainingObject?.IsAggressiveToPlayer != true || !IsInTrainingSpace()) return BattleHint.None;
        var attack = Registry.Get<IPlayerAttackService>();
        foreach (var target in attack.WeaponTargetNpcIdsBySlot.Values)
        {
            if (target != Progress.TrainingNpcId) continue;
            if (Progress.TrainingStepped) return BattleHint.Fight;
            if (!combatModeActive) return BattleHint.CombatMode;
            if (Progress.SeenStory?.Contains(StartingPathStoryCue.TrainingStepAdvice) == true) return BattleHint.Step;
            RecordStory(StartingPathStoryCue.TrainingStepAdvice, save: true);
            return BattleHint.None;
        }
        return attack.CurrentTargetNpcId == Progress.TrainingNpcId ? BattleHint.Weapon : BattleHint.Enemy;
    }

    public bool AllowTimeStep(bool combatModeActive)
    {
        if (!AwaitingTrainingStep) return true;
        if (GetBattleHint(combatModeActive) != BattleHint.Step || !Registry.Get<IGameTimeService>().IsPaused) return false;
        Progress.TrainingStepped = true;
        RequestPathSave();
        return true;
    }

    public bool IsTrainingReturn => Step == StartingPathStep.ServiceShip && Progress.CollectedTrophies != 0 &&
        OnTrainingMissionMap && IsTrainingDroneId(Progress.TrainingNpcId);
    public bool ShouldGuideTrainingReturn => IsTrainingReturn && CurrentStory.Cue == default &&
        (OutsideTrainingSystem || !(Registry.Get<ISystemTravelService>().State is { Status: SystemTravelStatus.Flying } travel &&
          !string.IsNullOrEmpty(travel.Destination?.PlanetId)));
    // Navigation row only. The completed mission has already left the active list.
    public MissionInstanceData TrainingReturnMission => IsTrainingReturn ? new MissionInstanceData
    {
        MissionRuntimeId = Progress.TrainingNpcId, Title = "Возвращение после боя",
        MissionType = MissionType.Recon, TargetSystemId = TradeSystem.Id, Status = MissionStatus.Completed
    } : null;

    public void ResumeTrainingReturn(string id)
    {
        if (IsTrainingMission(id) && IsTrainingReturn && !ShouldGuideTrainingReturn && CurrentStory.Cue == default)
            Registry.Get<IGameTimeService>().SetPaused(false);
    }

    public bool IsCurrentTrophy(string id) => Step == StartingPathStep.CollectTrainingLoot &&
        IsTrainingTrophy(id) && id.StartsWith(TrophyPrefix + Progress.TrainingNpcId + "_", StringComparison.Ordinal);

    private bool IsDroneRoute()
    {
        var travel = Registry.Get<ISystemTravelService>().State;
        var npc = Progress.TrainingObject;
        return npc != null && travel?.IsFlying == true && travel.Destination?.Type == TravelDestinationType.MapPoint &&
            ((Vector2)travel.Destination.FixedMapPosition - (Vector2)npc.CurrentPosition).sqrMagnitude < 1f;
    }

    public MissionInstanceData GetTrainingOffer()
    {
        if (!IsAwaitingTrainingAcceptance || CurrentStory.Cue != default || TradeSystem == null) return null;
        var template = Tutorial.TrainingReconTemplate;
        if (template == null) return null;
        var mission = _missions.GetMissionById(Progress.TrainingNpcId);
        if (mission?.Status == MissionStatus.Available) return mission;
        if (mission != null && MissionLifecycleRules.IsActive(mission.Status)) return null;
        string id = DronePrefix + Guid.NewGuid().ToString("N");
        Progress.TrainingNpcId = id;
        mission = new MissionInstanceData
        {
            MissionRuntimeId = id, TemplateId = template.Id, TrainingReconObjectId = id,
            Title = "Разведка и уничтожение тестового врага",
            Description = "Обнаружьте учебный беспилотник в правой верхней части карты системы и уничтожьте его.",
            SourceSystemId = TradeSystem.Id, SourcePlanetId = Tutorial.TradeDestination.Id,
            TargetSystemId = TradeSystem.Id, MissionType = MissionType.Recon, Status = MissionStatus.Available,
            Reward = new MissionRewardData(),
            Objective = new MissionObjectiveData { TargetSystemId = TradeSystem.Id, TargetEnemyId = id, RequiredAmount = 2 }
        };
        AddOffer(mission);
        return mission;
    }

    public bool TryAcceptTraining(string id)
    {
        if (!IsTrainingMission(id) || !IsAwaitingTrainingAcceptance || CurrentStory.Cue != default) return false;
        var ship = Player.GetActiveShip();
        if (ship?.InstalledWeapons?.Exists(item => item != null && item.CurrentDurability > 0) != true ||
            ShipLoadoutRules.Component(ship, ShipComponentSlot.Scanner) is not { CurrentDurability: > 0 } ||
            ShipLoadoutRules.Component(ship, ShipComponentSlot.Radar) is not { CurrentDurability: > 0 } ||
            _config.GetEnemyConfigById(DroneProfile) == null || _config.GetWeaponConfigById(DroneWeapon) == null ||
            !_missions.AcceptMission(id)) return false;
        Progress.TrainingAttempts++;
        Progress.TrainingFlightStarted = false;
        Progress.TrainingShieldDown = false;
        Progress.TrainingStepped = false;
        Progress.SeenStory.Remove(StartingPathStoryCue.TrainingStepAdvice);
        Progress.SeenStory.Remove(StartingPathStoryCue.TrainingShieldDown);
        Progress.SeenStory.Remove(StartingPathStoryCue.TrainingAbort);
        Progress.TrainingHullBefore = ship.CurrentHull;
        Progress.TrainingShieldBefore = ship.CurrentShield;
        Progress.SeenStory.Remove(StartingPathStoryCue.TrainingActivated);
        Progress.SeenStory.Remove(StartingPathStoryCue.TrainingApproach);
        SetStep(StartingPathStep.TrainingCombat, save: false);
        EnsureTrainingObject(id, true);
        RequestPathSave();
        return true;
    }

    private const string DroneProfile = "enemy_ai_L01_01";
    private const string DroneWeapon = "weapon_ai_pulse_silver_L01_01";

    private const float DroneClearance = 60f;

    private int CalculateDroneDamage()
    {
        var weapons = Player?.GetActiveShip()?.InstalledWeapons;
        var playerWeapon = weapons?.Find(weapon => weapon != null && weapon.CurrentDurability > 0 &&
                                                   weapon.RolledStats.Damage > 0 && weapon.InstanceId == Progress.WeaponInstanceId)
            ?? weapons?.Find(weapon => weapon != null && weapon.CurrentDurability > 0 && weapon.RolledStats.Damage > 0);
        int playerDamage = playerWeapon?.RolledStats.Damage ?? Tutorial.EffectiveE02WeaponReward?.RollRuntimeStats(0).Damage ?? 1;
        return Mathf.Max(1, Mathf.CeilToInt(playerDamage * Tutorial.TrainingDamageFraction));
    }

    private (int Hull, int Shield) CalculateDroneHealth()
    {
        var ship = Player.GetActiveShip();
        int hull = Mathf.Max(1, ship?.HullCapacity ?? 0);
        var shieldItem = ShipLoadoutRules.Component(ship, ShipComponentSlot.ShieldGenerator);
        var shieldConfig = _config.GetItemConfigById(shieldItem?.ComponentConfigId) as ShipEquipmentConfig;
        int maxShield = shieldItem?.GetComponentStats(shieldConfig)?.ShieldCapacity ?? 0;
        return (hull, Mathf.CeilToInt(Mathf.Max(0, maxShield) * 0.5f));
    }

    private void StopDroneApproach()
    {
        if (!IsDroneRoute()) return;
        Registry.Get<ISystemTravelService>().CancelTravel();
        Registry.Get<IShipMovementService>().StopImmediately();
    }

    internal void RestoreTrainingDroneOnLoad()
    {
        if (Step == StartingPathStep.CollectTrainingLoot && TradeSystem != null && Player.CurrentSystemId == TradeSystem.Id)
        {
            Registry.Get<IGameTimeService>().SetPaused(true);
            EnsureTrophies();
            return;
        }
        if (Step != StartingPathStep.TrainingCombat || TradeSystem == null ||
            Player.CurrentSystemId != TradeSystem.Id || Player.IsOnPlanet() ||
            !string.IsNullOrEmpty(Player.CurrentStationId) || !ActiveMission(Progress.TrainingNpcId)) return;

        var drone = EnsureTrainingObject(Progress.TrainingNpcId, true);
        if (drone == null || (!drone.IsAggressiveToPlayer &&
            CurrentStory.Cue != StartingPathStoryCue.TrainingActivated)) return;
        StopDroneApproach();
        if (!Progress.TrainingStepped) Registry.Get<IGameTimeService>().SetPaused(true);
        if (Progress.PendingStory.Contains(StartingPathStoryCue.TrainingAbort) ||
            Progress.SeenStory.Contains(StartingPathStoryCue.TrainingAbort)) return;
        // Earlier saves can have both ships at the same map point.
        Vector3 player = Player.SystemMapShipPosition;
        player.z = drone.CurrentPosition.z;
        var delta = drone.CurrentPosition - player;
        if (delta.sqrMagnitude >= DroneClearance * DroneClearance) return;
        var direction = delta.sqrMagnitude > .01f ? delta.normalized : -drone.FacingDirection.normalized;
        direction.z = 0f;
        if (direction.sqrMagnitude < .01f) direction = Vector3.up;
        var position = player + direction.normalized * DroneClearance;
        Registry.Get<ISystemNpcRuntimeService>().UpdateNpcPosition(drone.RuntimeNpcId, position);
        Debug.Log($"[E06Drone] Restored separation player={player} drone={position} id={drone.RuntimeNpcId}");
        RequestPathSave();
    }

    public void TryNavigateToDrone(MissionInstanceData mission)
    {
        if (Step != StartingPathStep.TrainingCombat || !IsTrainingMission(mission?.MissionRuntimeId) ||
            !IsInTrainingSpace() || !ActiveMission(Progress.TrainingNpcId)) return;
        var drone = EnsureTrainingObject(Progress.TrainingNpcId, true);
        if (drone == null) return;
        if (drone.IsAggressiveToPlayer)
        {
            Registry.Get<ISystemTravelService>().SetNpcDestination(drone.RuntimeNpcId);
            return;
        }
        Registry.Get<ISystemTravelService>().SetMapPointDestination(drone.CurrentPosition);
        if (!IsDroneRoute()) return;
        Progress.TrainingFlightStarted = true;
        RecordStory(StartingPathStoryCue.TrainingApproach);
        RequestPathSave();
        Registry.Get<IGameTimeService>().SetPaused(false);
    }

    public void Tick(float deltaTime)
    {
        switch (Step)
        {
            case StartingPathStep.FirstDelivery:
                ReconcileFirstDelivery();
                break;
            case StartingPathStep.RefuelForFirstJump:
                ReconcileFirstJumpRefuel();
                break;
            case StartingPathStep.FirstDeliveryCompleted:
                ReconcileLaterEpisodes();
                break;
            case StartingPathStep.OpenTradeGalaxyMap:
                ObserveStoryDeparture();
                break;
            case StartingPathStep.AcceptRecon when HasActiveRecon:
                SetStep(StartingPathStep.Recon);
                break;
            case StartingPathStep.Recon:
                TickRecon();
                break;
            case StartingPathStep.TrainingCombat:
                TickTrainingDrone(deltaTime);
                break;
            case StartingPathStep.CollectTrainingLoot:
                EnsureTrophies();
                break;
            case StartingPathStep.ServiceShip when AtServicePlanet:
            case StartingPathStep.SellTrainingLoot when AtServicePlanet:
                SetStep(StartingPathStep.BuyUpgrade);
                break;
            case StartingPathStep.InstallUpgrade:
                ObserveInstalledUpgrade();
                break;
            case StartingPathStep.ReturnToBase when IsAtStartingBase:
                SetStep(StartingPathStep.GalaxyBriefing);
                break;
            case StartingPathStep.GalaxyBriefing:
                ContinueBaseBriefing(save: true);
                break;
        }
    }

    private void TickRecon()
    {
        if (Paid(Progress.ReconId)) { ReconcileLaterEpisodes(); return; }
        var mission = _missions.GetMissionById(Progress.ReconId);
        if (IsInTrainingSpace())
        {
            string objectId = Progress.TrainingObject?.RuntimeNpcId;
            if (mission != null && MissionLifecycleRules.IsActive(mission.Status))
                objectId = mission.TrainingReconObjectId;
            EnsureTrainingObject(objectId, false);
        }
        QueueReconReturnStory();
    }

    private void QueueReconReturnStory()
    {
        if (!IsReconReturnInSpace) return;
        RecordStory(StartingPathStoryCue.ReconDataReceived, save: true);
        if (IsFlyingToReconReward)
            RecordStory(StartingPathStoryCue.ReconReturnFlight, save: true);
    }

    public void ObserveReconRewardRoute(string missionId)
    {
        if (!IsReconMission(missionId) || !IsFlyingToReconReward) return;
        QueueReconReturnStory();
        Registry.Get<IGameTimeService>().SetPaused(false);
    }

    public bool TryNavigateToReconObject(MissionInstanceData mission)
    {
        if (Step != StartingPathStep.Recon || mission == null || mission.MissionRuntimeId != Progress.ReconId ||
            mission.Status is not (MissionStatus.Accepted or MissionStatus.InProgress) ||
            !IsInTrainingSpace())
            return false;

        var target = EnsureTrainingObject(mission.TrainingReconObjectId, false);
        if (target == null) return false;

        var travel = Registry.Get<ISystemTravelService>();
        // Stop below the apparatus so it remains visible beside the ship.
        travel.SetMapPointDestination(ReconApproachPoint(target));
        if (!IsFlyingToReconObject) return false;

        Progress.ReconFlightStarted = true;
        RecordStory(StartingPathStoryCue.ReconObject);
        RequestPathSave();
        Registry.Get<IGameTimeService>().SetPaused(false);
        return true;
    }

    private bool IsInTrainingSpace() => TradeSystem != null && Player?.CurrentSystemId == TradeSystem.Id &&
        Registry.Get<IPlayerCombatTargetService>().IsPlayerAvailableInSystem(TradeSystem.Id);

    private SystemNpcRuntimeState EnsureTrainingObject(string id, bool isDrone)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var npcs = Registry.Get<ISystemNpcRuntimeService>();
        string systemId = TradeSystem.Id;
        npcs.TryGetNpc(id, out var existing);
        int droneDamage = isDrone ? CalculateDroneDamage() : 0;
        var (maxHull, maxShield) = isDrone ? CalculateDroneHealth() : (1, 0);
        if (isDrone)
        {
            var saved = existing ?? Progress.TrainingObject;
            if (saved?.RuntimeNpcId == id && saved.TrainingCombatant && saved.IsAlive)
            {
                bool changed = saved.MaxHull != maxHull || saved.MaxShield != maxShield;
                if (saved.MaxHull != maxHull)
                {
                    int hullDamage = Mathf.Max(0, saved.MaxHull - saved.CurrentHull);
                    saved.MaxHull = maxHull;
                    saved.CurrentHull = Mathf.Clamp(maxHull - hullDamage, 1, maxHull);
                }
                if (saved.MaxShield != maxShield)
                {
                    bool shieldDown = saved.MaxShield > 0 && saved.CurrentShield <= 0;
                    int shieldDamage = Mathf.Max(0, saved.MaxShield - saved.CurrentShield);
                    saved.MaxShield = maxShield;
                    saved.CurrentShield = shieldDown ? 0 : Mathf.Max(0, maxShield - shieldDamage);
                }
                if (saved.Weapons?.Count > 0 && saved.Weapons[0] is SystemNpcWeaponRuntimeState slot &&
                    slot.RolledStats.Damage != droneDamage)
                {
                    slot.RolledStats.Damage = droneDamage;
                    changed = true;
                }
                if (changed)
                    RequestPathSave();
            }
        }
        if (existing != null && existing.IsAlive &&
            (isDrone || (existing.CurrentSystemId == systemId && !existing.IsOnPlanet &&
             existing.TravelState == SystemNpcTravelState.Idle && existing.CurrentBehavior == SystemNpcBehaviorType.None &&
             !existing.HasActiveBehavior && string.IsNullOrEmpty(existing.TargetSystemId))))
        {
            Progress.TrainingObject = existing;
            return existing;
        }
        var npc = existing ?? Progress.TrainingObject;
        Vector3 position = (Vector3)(TradeSystem.Sun?.LocalOffset ?? Vector2.zero) +
            (isDrone ? new Vector3(850f, 1350f, 0f) : new Vector3(-530f, 560f, 0f));
        if (npc?.RuntimeNpcId != id || !npc.IsAlive)
        {
            var profile = Tutorial.RangerShipReward;
            var weapon = isDrone ? _config.GetWeaponConfigById(DroneWeapon) : Tutorial.RangerWeaponReward;
            var enemy = isDrone ? _config.GetEnemyConfigById(DroneProfile) : null;
            if ((isDrone ? enemy == null : profile == null) || weapon == null) return null;
            npc = isDrone
                ? SystemNpcRuntimeFactory.CreateEnemy(enemy, systemId, systemId, position)
                : SystemNpcRuntimeFactory.CreateAlly(profile, systemId, systemId, null, position);
            npc.IsAggressiveToPlayer = false;
            npc.RuntimeNpcId = id;
            npc.NpcType = SystemNpcType.Training;
            npc.TrainingCombatant = isDrone;
            npc.DisplayName = isDrone ? "Учебный беспилотник" : "Неизвестный аппарат";
            npc.IsOnPlanet = false;
            npc.TravelState = SystemNpcTravelState.Idle;
            npc.CurrentBehavior = SystemNpcBehaviorType.None;
            npc.HasActiveBehavior = false;
            npc.CombatState = SystemNpcCombatState.None;
            npc.MaxHull = npc.CurrentHull = maxHull;
            npc.MaxShield = npc.CurrentShield = maxShield;
            npc.Weapons.Clear();
            if (isDrone)
            {
                var stats = weapon.RollRuntimeStats(0);
                stats.Damage = droneDamage;
                npc.Weapons.Add(new SystemNpcWeaponRuntimeState
                {
                    InstanceId = Guid.NewGuid().ToString("N"), LastShotTick = -1,
                    WeaponConfigId = weapon.Id, RolledStats = stats, ShotDistance = stats.Range,
                    MaximumDurability = weapon.MaximumDurability, CurrentDurability = weapon.MaximumDurability
                });
            }
        }
        if (!isDrone)
        {
            npc.CurrentSystemId = systemId;
            npc.TargetSystemId = null;
            npc.TargetSystemEntryPoint = Vector3.zero;
            npc.TargetSystemExitPoint = Vector3.zero;
            npc.CurrentPlanetId = null;
            npc.TargetPlanetId = null;
            npc.IsOnPlanet = false;
            npc.TravelState = SystemNpcTravelState.Idle;
            npc.CurrentBehavior = SystemNpcBehaviorType.None;
            npc.HasActiveBehavior = false;
            npc.CurrentPosition = position;
            npc.StartPosition = position;
            npc.TargetPosition = position;
            npc.CurrentMovementTargetPosition = position;
        }
        Progress.TrainingObject = npc;
        if (existing != null) npcs.RestoreNpc(npc);
        else npcs.AddNpc(npc);
        RequestPathSave();
        return npc;
    }

    private void TickTrainingDrone(float deltaTime)
    {
        if (!IsInTrainingSpace()) return;
        var npc = EnsureTrainingObject(Progress.TrainingNpcId, true);
        if (npc == null) return;
        if (CurrentStory.Cue == StartingPathStoryCue.TrainingActivated) return;
        if (!npc.IsAggressiveToPlayer)
        {
            var mission = _missions.GetMissionById(Progress.TrainingNpcId);
            if (mission?.Objective?.CurrentAmount != 1)
            {
                if (Progress.TrainingFlightStarted && !IsDroneRoute())
                {
                    Progress.TrainingFlightStarted = false;
                    Progress.PendingStory.Remove(StartingPathStoryCue.TrainingApproach);
                    RequestPathSave();
                }
                return;
            }
            Progress.PendingStory.Remove(StartingPathStoryCue.TrainingApproach);
            Progress.StoryPage = 0;
            Registry.Get<IGameTimeService>().SetPaused(true);
            StopDroneApproach();
            RecordStory(StartingPathStoryCue.TrainingActivated);
            RequestPathSave();
            return;
        }
        if (!Progress.TrainingStepped) return;
        var target = Registry.Get<IPlayerCombatTargetService>().GetPlayerPosition();
        target.z = npc.CurrentPosition.z;
        var offset = target - npc.CurrentPosition;
        if (offset.sqrMagnitude < 1f) return;
        npc.FacingDirection = offset.normalized;
        float range = npc.getShotDistance();
        float speed = Mathf.Max(1, npc.Speed) * Mathf.Max(0f, deltaTime);
        float remaining = offset.magnitude - Mathf.Max(DroneClearance, range * .55f);
        if (remaining > 0f)
            Registry.Get<ISystemNpcRuntimeService>().UpdateNpcPosition(npc.RuntimeNpcId,
                Vector3.MoveTowards(npc.CurrentPosition, target, Mathf.Min(speed, remaining)));
    }

    private void RemoveTrainingObject()
    {
        var npc = Progress?.TrainingObject;
        if (npc == null) return;
        if (IsReconApparatusId(npc.RuntimeNpcId))
            Debug.Log($"[E05Apparatus] TutorialCleanup id={npc.RuntimeNpcId} mission={Progress.ReconId} " +
                $"step={Step} status={_missions.GetMissionById(Progress.ReconId)?.Status} " +
                $"rewardPaid={Paid(Progress.ReconId)} frame={Time.frameCount}");
        Progress.TrainingObject = null;
        Registry.Get<ISystemNpcRuntimeService>().DespawnNpc(npc.RuntimeNpcId);
    }

    public bool TryRecoverTrainingDefeat(ShipRuntimeData ship, int projectedHull)
    {
        if (Step != StartingPathStep.TrainingCombat || Progress.TrainingObject is not { IsAggressiveToPlayer: true } drone ||
            Player?.CurrentSystemId != TradeSystem?.Id ||
            projectedHull > Mathf.Max(1, Mathf.RoundToInt(ship.HullCapacity * Tutorial.TrainingDefeatHullFraction))) return false;
        ship.CurrentHull = Mathf.Clamp(Progress.TrainingHullBefore, 1, ship.HullCapacity);
        ShipLoadoutRules.SetShieldHealth(ship, Progress.TrainingShieldBefore);
        drone.CurrentHull = drone.MaxHull;
        drone.CurrentShield = drone.MaxShield;
        drone.CombatState = SystemNpcCombatState.None;
        drone.IsFighting = false;
        Progress.TrainingAttempts++;
        Progress.TrainingStepped = false;
        Progress.TrainingShieldDown = false;
        Progress.PendingStory.RemoveAll(cue => cue is StartingPathStoryCue.TrainingApproach or
            StartingPathStoryCue.TrainingStepAdvice or StartingPathStoryCue.TrainingShieldDown or
            StartingPathStoryCue.TrainingAbort);
        Progress.SeenStory.Remove(StartingPathStoryCue.TrainingStepAdvice);
        Progress.SeenStory.Remove(StartingPathStoryCue.TrainingShieldDown);
        Progress.SeenStory.Remove(StartingPathStoryCue.TrainingAbort);
        Progress.StoryPage = 0;
        RecordStory(StartingPathStoryCue.TrainingAbort);
        Registry.Get<IGameTimeService>().SetPaused(true);
        Registry.Get<ISystemNpcCombatService>().EndTrainingShots(drone.RuntimeNpcId);
        Registry.Get<ISystemTravelService>().CancelTravel();
        Registry.Get<IShipMovementService>().StopImmediately();
        Registry.Get<IPlayerAttackService>().ClearAllCombatUiTargets();
        _events.PublishSafely(new ShipStatsChangedEvent(ship.ShipId), _ => { });
        RequestPathSave();
        return true;
    }

    private void OnTrainingDroneDamaged(SystemNpcDamagedEvent evt)
    {
        if (Step != StartingPathStep.TrainingCombat || evt.RuntimeNpcId != Progress.TrainingNpcId ||
            Progress.TrainingShieldDown || evt.CurrentShield > 0) return;
        Progress.TrainingShieldDown = true;
        RecordStory(StartingPathStoryCue.TrainingShieldDown, save: true);
    }

    private void OnTrainingNpcDestroyed(SystemNpcDestroyedEvent evt)
    {
        if (Step != StartingPathStep.TrainingCombat || evt.RuntimeNpcId != Progress.TrainingNpcId ||
            !evt.WasKilledByPlayer) return;
        Progress.TrainingObject = null;
        Registry.Get<IGameTimeService>().SetPaused(true);
        Progress.TrophyPosition = evt.Position;
        Progress.CollectedTrophies = 0;
        SetStep(StartingPathStep.CollectTrainingLoot, save: false);
        var mission = _missions.GetMissionById(evt.RuntimeNpcId);
        if (mission?.Objective?.CurrentAmount == 1)
        {
            mission.Objective.CurrentAmount = mission.Objective.RequiredAmount;
            _missions.CompleteMission(evt.RuntimeNpcId);
        }
        EnsureTrophies();
        RequestPathSave();
    }

    public static bool IsTrainingTrophy(string id) => id?.StartsWith(TrophyPrefix, StringComparison.Ordinal) == true;
    private string TrophyId(int index) => TrophyPrefix + Progress.TrainingNpcId + "_" + index;

    private void EnsureTrophies()
    {
        if (TradeSystem == null || Progress?.TrainingNpcId == null) return;
        var loot = Registry.Get<SystemSpaceLootService>();
        var weapon = Tutorial.TrainingTrophyWeapon;
        for (int i = 0; i < 4; i++)
        {
            string id = TrophyId(i);
            if ((Progress.CollectedTrophies & (1 << i)) != 0 || loot.Find(id) != null) continue;
            var drop = new SpaceLootRuntimeState
            {
                LootId = id, SourceNpcId = Progress.TrainingNpcId, SourceNpcType = SystemNpcType.Training,
                SystemId = TradeSystem.Id, Position = Progress.TrophyPosition + new Vector3((i % 2 == 0 ? -1 : 1) * 18f, (i < 2 ? 1 : -1) * 18f),
                Quantity = 1
            };
            switch (i)
            {
                case 0:
                    drop.Kind = SpaceLootKind.Item;
                    drop.ItemConfigId = Tutorial.FirstDeliveryCargo.Id;
                    break;
                case 1:
                    if (weapon == null) continue;
                    drop.Kind = SpaceLootKind.Equipment;
                    drop.EquipmentConfigId = weapon.Id;
                    drop.Equipment = new SystemNpcWeaponRuntimeState
                    {
                        InstanceId = id, WeaponConfigId = weapon.Id, RolledStats = weapon.RollRuntimeStats(1),
                        MaximumDurability = weapon.MaximumDurability, CurrentDurability = weapon.MaximumDurability
                    };
                    break;
                case 2:
                    drop.Kind = SpaceLootKind.Credits;
                    drop.Quantity = Mathf.Max(1, Tutorial.TrainingCreditTrophy);
                    break;
                case 3:
                    drop.Kind = SpaceLootKind.Diamonds;
                    break;
            }
            loot.Add(drop);
        }
    }

    public void ObserveTrainingTrophy(string lootId)
    {
        if (Step is not (StartingPathStep.CollectTrainingLoot or StartingPathStep.ServiceShip) || !IsTrainingTrophy(lootId)) return;
        for (int i = 0; i < 4; i++)
            if (lootId == TrophyId(i))
            {
                Progress.CollectedTrophies |= 1 << i;
                if (Step == StartingPathStep.CollectTrainingLoot)
                {
                    Registry.Get<IGameTimeService>().SetPaused(true);
                    SetStep(StartingPathStep.ServiceShip, save: false);
                }
                RequestPathSave();
                return;
            }
    }
}
