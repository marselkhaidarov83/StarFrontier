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

    private bool BeginTraining()
    {
        if (Step != StartingPathStep.AcceptTraining || !AtTradeDestination || TradeSystem == null) return false;
        var ship = Player.GetActiveShip();
        if (ship?.InstalledWeapons?.Exists(item => item != null && item.CurrentDurability > 0) != true) return false;
        Progress.TrainingAttempts++;
        Progress.TrainingNpcId = DronePrefix + Guid.NewGuid().ToString("N");
        Progress.TrainingObject = null;
        Progress.TrainingShieldDown = false;
        Progress.TrainingHullBefore = ship.CurrentHull;
        Progress.TrainingShieldBefore = ship.CurrentShield;
        SetStep(StartingPathStep.TrainingCombat);
        return true;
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
            case StartingPathStep.ServiceShip when AtTradeDestination:
                var ship = Player.GetActiveShip();
                if (ship != null && ship.CurrentHull >= ship.HullCapacity && ship.CurrentFuel >= JumpFuelRequired)
                    SetStep(StartingPathStep.SellTrainingLoot);
                break;
            case StartingPathStep.InstallUpgrade:
                ObserveInstalledUpgrade();
                break;
            case StartingPathStep.ReturnToBase when IsAtStartingBase:
                SetStep(StartingPathStep.GalaxyBriefing);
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
        if (npcs.TryGetNpc(id, out var existing) && existing.IsAlive &&
            (isDrone || (existing.CurrentSystemId == systemId && !existing.IsOnPlanet &&
             existing.TravelState == SystemNpcTravelState.Idle && existing.CurrentBehavior == SystemNpcBehaviorType.None &&
             !existing.HasActiveBehavior && string.IsNullOrEmpty(existing.TargetSystemId))))
        {
            Progress.TrainingObject = existing;
            return existing;
        }
        var npc = existing ?? Progress.TrainingObject;
        Vector3 position = (Vector3)(TradeSystem.Sun?.LocalOffset ?? Vector2.zero) +
            (isDrone ? new Vector3(510f, -300f, 0f) : new Vector3(-530f, 560f, 0f));
        if (npc?.RuntimeNpcId != id || !npc.IsAlive)
        {
            var profile = Tutorial.RangerShipReward;
            var weapon = Tutorial.RangerWeaponReward;
            if (profile == null || weapon == null) return null;
            npc = SystemNpcRuntimeFactory.CreateAlly(profile, TradeSystem.Id, TradeSystem.Id, null, position);
            npc.RuntimeNpcId = id;
            npc.NpcType = SystemNpcType.Training;
            npc.TrainingCombatant = isDrone;
            npc.DisplayName = isDrone ? "Учебный беспилотник" : "Неизвестный аппарат";
            npc.IsOnPlanet = false;
            npc.TravelState = SystemNpcTravelState.Idle;
            npc.CurrentBehavior = SystemNpcBehaviorType.None;
            npc.HasActiveBehavior = false;
            npc.CombatState = SystemNpcCombatState.None;
            npc.MaxHull = npc.CurrentHull = isDrone ? Mathf.Max(1, Tutorial.TrainingDroneHull) : 1;
            npc.MaxShield = npc.CurrentShield = isDrone ? Mathf.Max(0, Tutorial.TrainingDroneShield) : 0;
            npc.Weapons.Clear();
            if (isDrone)
            {
                var stats = weapon.RollRuntimeStats(0);
                stats.Damage = Mathf.Max(1, Mathf.RoundToInt(stats.Damage * Tutorial.TrainingDamageFraction));
                npc.Weapons.Add(new SystemNpcWeaponRuntimeState
                {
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
        if (!npc.IsAggressiveToPlayer && IsTrainingWeaponInRange(npc))
        {
            npc.IsAggressiveToPlayer = true;
            npc.CurrentBehavior = SystemNpcBehaviorType.EngageEnemies;
            RecordStory(StartingPathStoryCue.TrainingActivated);
            RequestPathSave();
        }
        if (!npc.IsAggressiveToPlayer) return;
        RecordStory(StartingPathStoryCue.TrainingActivated, save: true);
        if (!Progress.TrainingShieldDown && npc.CurrentShield <= 0)
        {
            Progress.TrainingShieldDown = true;
            RecordStory(StartingPathStoryCue.TrainingShieldDown);
            RequestPathSave();
        }
        var target = Registry.Get<IPlayerCombatTargetService>().GetPlayerPosition();
        target.z = npc.CurrentPosition.z;
        var offset = target - npc.CurrentPosition;
        if (offset.sqrMagnitude < 1f) return;
        npc.FacingDirection = offset.normalized;
        float range = npc.getShotDistance();
        float speed = Mathf.Max(1, npc.Speed) * Mathf.Max(0f, deltaTime);
        if (offset.magnitude > range * .55f)
            Registry.Get<ISystemNpcRuntimeService>().UpdateNpcPosition(npc.RuntimeNpcId,
                Vector3.MoveTowards(npc.CurrentPosition, target, speed));
    }

    private bool IsTrainingWeaponInRange(SystemNpcRuntimeState drone)
    {
        var attack = Registry.Get<IPlayerAttackService>();
        var ship = Player.GetActiveShip();
        var position = Registry.Get<IPlayerCombatTargetService>().GetPlayerPosition();
        foreach (var assignment in attack.WeaponTargetNpcIdsBySlot)
        {
            if (assignment.Value != drone.RuntimeNpcId) continue;
            var weapon = ShipLoadoutRules.Weapon(ship, assignment.Key);
            if (weapon != null && weapon.CurrentDurability > 0 &&
                Vector2.Distance(position, drone.CurrentPosition) <= weapon.RolledStats.Range) return true;
        }
        return false;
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
        if (Step != StartingPathStep.TrainingCombat || Progress.TrainingObject?.IsAggressiveToPlayer != true ||
            Player?.CurrentSystemId != TradeSystem?.Id ||
            projectedHull > Mathf.Max(1, Mathf.RoundToInt(ship.HullCapacity * Tutorial.TrainingDefeatHullFraction))) return false;
        ship.CurrentHull = Mathf.Clamp(Progress.TrainingHullBefore, 1, ship.HullCapacity);
        ship.CurrentShield = Mathf.Max(0, Progress.TrainingShieldBefore);
        RemoveTrainingObject();
        RecordStory(StartingPathStoryCue.TrainingAbort);
        SetStep(StartingPathStep.AcceptTraining);
        _events.PublishSafely(new ShipStatsChangedEvent(ship.ShipId), _ => { });
        return true;
    }

    private void OnTrainingNpcDestroyed(SystemNpcDestroyedEvent evt)
    {
        if (Step != StartingPathStep.TrainingCombat || evt.RuntimeNpcId != Progress.TrainingNpcId ||
            !evt.WasKilledByPlayer) return;
        Progress.TrainingObject = null;
        Progress.TrophyPosition = evt.Position;
        Progress.CollectedTrophies = 0;
        SetStep(StartingPathStep.CollectTrainingLoot, save: false);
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
                SystemId = TradeSystem.Id, Position = Progress.TrophyPosition + new Vector3(i * 6f, (i % 2) * 8f),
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
        if (Step != StartingPathStep.CollectTrainingLoot || !IsTrainingTrophy(lootId)) return;
        for (int i = 0; i < 4; i++)
            if (lootId == TrophyId(i))
            {
                Progress.CollectedTrophies |= 1 << i;
                if (Progress.CollectedTrophies == AllTrophies) SetStep(StartingPathStep.ServiceShip, save: false);
                RequestPathSave();
                return;
            }
    }
}
