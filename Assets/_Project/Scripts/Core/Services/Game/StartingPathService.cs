using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class StartingPathService : ITickable
{
    private readonly IGameSessionService _session;
    private readonly IConfigService _config;
    private readonly SimpleEventBus _events;
    private readonly IMissionService _missions;
    private readonly NewGameFactory _shipFactory;

    public StartingPathService()
    {
        var registry = Bootstrapper.Instance.ServiceRegistry;
        _session = registry.Get<IGameSessionService>();
        _config = registry.Get<IConfigService>();
        _events = registry.Get<SimpleEventBus>();
        _missions = registry.Get<IMissionService>();
        _shipFactory = new NewGameFactory(_config);
        SubscribeLaterEpisodes();
        SubscribeStory();
        _events.Subscribe<MissionStateChangedEvent>(OnMissionStateChanged);
        _events.Subscribe<StationVisitChangedEvent>(OnStationVisit);
        _events.Subscribe<StartingStationDepartedEvent>(_ => QueueFirstMissionListStory());
        _events.Subscribe<SystemTravelCompletedEvent>(OnFlightCompleted);
        _events.Subscribe<ShipEquipmentChangedEvent>(OnEquipmentChanged);
    }

    public StartingPathStep Step
    {
        get
        {
            var progress = _session.State?.Player?.StartingPath;
            return progress?.Version == StartingPathState.CurrentVersion ? progress.Step : StartingPathStep.None;
        }
    }

    public bool AreSystemMapActionsLocked =>
        StartingPathState.IsBeforeShipGrant(Player) ||
        Step is StartingPathStep.InstallWeapon or StartingPathStep.ReturnToReception;

    public bool AreSystemObjectsLocked => Progress is not { DepartedStartingStation: true } &&
        (AreSystemMapActionsLocked || Step == StartingPathStep.FirstDelivery);

    public bool IsAtStartingBase
    {
        get
        {
            var player = _session.State?.Player;
            var progress = player?.StartingPath;
            return progress?.Version == StartingPathState.CurrentVersion &&
                player.CurrentSystemId == progress.StationSystemId && player.CurrentStationId == progress.StationId &&
                StationLocationRules.IsInside(_session.State, _config.GetStarSystemConfigById(progress.StationSystemId));
        }
    }

    public bool AcceptLanguageAdaptation() => AdvanceAtBase(StartingPathStep.AdaptLanguage, StartingPathStep.RegisterCallSign);

    public bool RegisterCallSign(string input)
    {
        if (!IsAtStartingBase || Step != StartingPathStep.RegisterCallSign) return false;
        string callSign = input?.Trim();
        if (string.IsNullOrEmpty(callSign) || callSign.Length > 24) return false;
        foreach (char character in callSign)
            if (char.IsControl(character) || character == '<' || character == '>') return false;

        var player = _session.State.Player;
        player.PlayerName = callSign;
        SetStep(StartingPathStep.ReceiveShip);
        return true;
    }

    public Sprite OfferedRangerShipImage => Tutorial?.RangerShipReward?.MapSprite;

    public bool ReceiveShip()
    {
        if (!IsAtStartingBase || Step != StartingPathStep.ReceiveShip) return false;
        var player = _session.State.Player;
        var active = player.GetActiveShip();
        var config = _config.NewGameConfig;
        if (active == null || config?.RangerShipReward?.Level != 1 ||
            config.RangerShipReward.HullGroup == null || config.EffectiveE02WeaponReward == null) return false;
        int shipIndex = player.PlayerShipState.OwnedShips.IndexOf(active);
        if (shipIndex < 0) return false;

        var ship = _shipFactory.CreateShip(config.RangerShipReward, active.ShipId, 0, 1f, armShip: false).GetActiveShip();
        if (ship == null || ShipLoadoutRules.IsComponentMissing(ship, ShipComponentSlot.Engine) ||
            ShipLoadoutRules.IsComponentMissing(ship, ShipComponentSlot.FuelTank) ||
            ShipLoadoutRules.AvailableWeapons(config.RangerShipReward,
                ShipLoadoutRules.SelectedHull(config.RangerShipReward, ship)) < 1)
            return false;

        string instanceId = "starting-path:weapon:" + ship.ShipId;
        var weapon = config.EffectiveE02WeaponReward;
        ship.Cargo = active.Cargo;
        if (active.CargoEquipment != null) ship.CargoEquipment.AddRange(active.CargoEquipment);
        ship.CargoEquipment.Add(new SystemNpcWeaponRuntimeState
        {
            InstanceId = instanceId,
            WeaponConfigId = weapon.Id,
            CurrentDurability = weapon.MaximumDurability,
            MaximumDurability = weapon.MaximumDurability,
            RolledStats = weapon.RollRuntimeStats(0)
        });
        player.PlayerShipState.OwnedShips[shipIndex] = ship;
        player.StartingPath.WeaponInstanceId = instanceId;
        player.StartingPath.StartingAllowancePending = true;
        Progress.AwaitingFirstHangarOpen = true;
        SetStep(StartingPathStep.InstallWeapon);

        _events.PublishSafely(new ActiveShipChangedEvent(ship.ShipId), _ => { });
        _events.PublishSafely(new ShipStatsChangedEvent(ship.ShipId), _ => { });
        _events.PublishSafely(new ShipEquipmentChangedEvent(ship.ShipId), _ => { });
        return true;
    }

    private void GrantStartingAllowance()
    {
        var path = Progress;
        if (path?.StartingAllowancePending != true || Tutorial == null) return;

        var player = Player;
        if (Tutorial.UseOpeningBalance && Tutorial.RangerAstraliteReward > 0 &&
            player.GetActiveShip()?.Cargo?.AddLootItem("item_astralite_ai_01", Tutorial.RangerAstraliteReward) != true)
            return;
        player.Credits = (int)Math.Min(int.MaxValue, (long)player.Credits + Mathf.Max(0, Tutorial.RangerCreditReward));
        player.Diamonds = (int)Math.Min(int.MaxValue, (long)player.Diamonds + Mathf.Max(0, Tutorial.EffectiveRangerDiamondReward));
        path.StartingAllowancePending = false;
        _events.PublishSafely(new CreditsChangedEvent(player.Credits), _ => { });
        _events.PublishSafely(new DiamondsChangedEvent(player.Diamonds), _ => { });
    }

    private void OnStationVisit(StationVisitChangedEvent evt)
    {
        if (evt.Inside && IsAtStartingBase &&
            Step is StartingPathStep.WakeUp or StartingPathStep.FlyToPoint or StartingPathStep.ChangeCourse or
                StartingPathStep.ThirdFlight or StartingPathStep.PanCamera or StartingPathStep.ReturnCamera or
                StartingPathStep.FindRangerBase)
            SetStep(StartingPathStep.AdaptLanguage);
    }

    private void OnFlightCompleted(SystemTravelCompletedEvent evt)
    {
        if (evt.DestinationType != TravelDestinationType.MapPoint) return;
        switch (Step)
        {
            case StartingPathStep.FlyToPoint:
                SetStep(StartingPathStep.ChangeCourse);
                break;
            case StartingPathStep.ChangeCourse:
                SetStep(StartingPathStep.ThirdFlight);
                break;
            case StartingPathStep.ThirdFlight:
                SetStep(StartingPathStep.PanCamera);
                break;
        }
    }

    public void ObserveCameraPan()
    {
        if (Step == StartingPathStep.PanCamera &&
            CurrentStory.Cue is not (StartingPathStoryCue.FlightPracticeComplete or StartingPathStoryCue.FirstSignal))
            SetStep(StartingPathStep.ReturnCamera);
    }

    public void ObserveCameraFollowingShip()
    {
        if (Step == StartingPathStep.ReturnCamera) SetStep(StartingPathStep.FindRangerBase);
    }

    private void OnEquipmentChanged(ShipEquipmentChangedEvent evt)
    {
        if (Step == StartingPathStep.InstallUpgrade) { ObserveInstalledUpgrade(); return; }
        if (Step != StartingPathStep.InstallWeapon) return;
        var player = _session.State.Player;
        var ship = player.GetActiveShip();
        if (ship?.ShipId != evt.ShipId || ship.InstalledWeapons == null) return;
        bool tutorialWeaponStillInCargo = ship.CargoEquipment?.Exists(item =>
            item?.InstanceId == player.StartingPath.WeaponInstanceId) == true;
        if (ship.InstalledWeapons.Exists(item => item != null && item.CurrentDurability > 0 &&
            !string.IsNullOrEmpty(item.WeaponConfigId) &&
            (item.InstanceId == player.StartingPath.WeaponInstanceId || !tutorialWeaponStillInCargo)))
            SetStep(StartingPathStep.ReturnToReception);
    }

    public bool ShouldRestoreTutorialHangar =>
        IsAtStartingBase && (Step == StartingPathStep.ReturnToReception ||
            (ShouldHighlightHangar && !Progress.AwaitingFirstHangarOpen));

    public (int Slot, bool Warehouse, string EquipmentId) TutorialHangarSelection => ShouldHighlightHangar
        ? (Progress.TutorialHangarSlot, Progress.TutorialHangarWarehouse, Progress.TutorialHangarEquipmentId)
        : default;

    public void SaveTutorialHangarSelection(int slot, bool warehouse, string equipmentId)
    {
        if (!ShouldHighlightHangar) return;
        var path = Progress;
        if (!path.AwaitingFirstHangarOpen && TutorialHangarSelection == (slot, warehouse, equipmentId)) return;

        path.AwaitingFirstHangarOpen = false;
        path.TutorialHangarSlot = slot;
        path.TutorialHangarWarehouse = warehouse;
        path.TutorialHangarEquipmentId = equipmentId;
        RequestPathSave();
    }

    public void ObserveStartingReceptionOpened()
    {
        if (ShouldHighlightReception)
            SetStep(StartingPathStep.FirstDelivery);
    }

    public bool CanShowFirstDeliveryOffer => Step == StartingPathStep.FirstDelivery &&
        IsAtStartingBase && CurrentStory.Cue == default && !HasActiveFirstDelivery &&
        (Progress.FirstDeliveryBoardOpened || Progress.SeenStory?.Contains(StartingPathStoryCue.FirstAssignment) == true);

    public bool CanLaunchFirstDelivery =>
        Step == StartingPathStep.FirstDelivery && IsAtStartingBase && HasActiveFirstDelivery;

    public bool CanOpenSystemMissionList => !AreSystemMapActionsLocked &&
        (Step != StartingPathStep.FirstDelivery ||
            (Progress.DepartedStartingStation && (Progress.FirstDeliverySelectedInSpace ||
                Progress.SeenStory?.Contains(StartingPathStoryCue.FirstMissionList) == true)));

    public bool ShouldGuideFirstDeliveryInSpace => Step == StartingPathStep.FirstDelivery &&
        CanOpenSystemMissionList && CurrentStory.Cue == default &&
        !Progress.FirstDeliverySelectedInSpace && HasActiveFirstDelivery &&
        string.IsNullOrEmpty(Player.CurrentStationId) && string.IsNullOrEmpty(Player.CurrentPlanetId);

    public bool IsFirstDelivery(string missionId) =>
        !string.IsNullOrEmpty(missionId) && missionId == Progress?.FirstDeliveryId;

    public void ObserveFirstDeliverySelectedInSpace(string missionId)
    {
        if (!IsFirstDelivery(missionId) || !ShouldGuideFirstDeliveryInSpace) return;
        Progress.FirstDeliverySelectedInSpace = true;
        RequestPathSave();
    }

    public string FirstDeliveryPlanetName => _config.NewGameConfig?.FirstDeliveryPlanet?.DisplayName ?? string.Empty;

    public bool HasActiveFirstDelivery
    {
        get
        {
            var id = _session.State?.Player?.StartingPath?.FirstDeliveryId;
            var mission = _missions.GetMissionById(id);
            return mission != null && MissionLifecycleRules.IsActive(mission.Status);
        }
    }

    public MissionInstanceData GetFirstDeliveryOffer()
    {
        if (!CanShowFirstDeliveryOffer) return null;
        var state = _session.State;
        var path = state.Player.StartingPath;
        if (state.MissionBlock?.RewardGrantedMissionIds == null ||
            state.MissionBlock.RewardGrantedMissionIds.Contains(path.FirstDeliveryId)) return null;
        var config = _config.NewGameConfig;
        var template = config?.FirstDeliveryTemplate;
        var cargo = config?.FirstDeliveryCargo;
        var planet = config?.FirstDeliveryPlanet;
        if (cargo == null || cargo.CargoSize <= 0 || planet?.IsInhabited != true ||
            template == null || template.CreditRewardMin <= 0)
            return null;

        var mission = _missions.GetMissionById(path.FirstDeliveryId);
        if (mission == null || mission.Status != MissionStatus.Available)
        {
            path.FirstDeliveryId = "starting_path_m01_" + Guid.NewGuid().ToString("N");
            mission = new MissionInstanceData
            {
                MissionRuntimeId = path.FirstDeliveryId,
                TemplateId = template.Id,
                Title = "Первое поручение",
                Description = "Доставьте запасные части на планету «" + planet.DisplayName + "».",
                SourceSystemId = path.StationSystemId,
                SourceStationId = path.StationId,
                TargetSystemId = path.StationSystemId,
                TargetPlanetId = planet.Id,
                MissionType = MissionType.Delivery,
                Status = MissionStatus.Available,
                OutcomeTexts = template.OutcomeTexts,
                Reward = new MissionRewardData { Credits = template.CreditRewardMin, Xp = template.XpRewardMin },
                Objective = new MissionObjectiveData
                {
                    TargetSystemId = path.StationSystemId,
                    RequiredAmount = 1,
                    MissionCargoItemId = cargo.Id,
                    MissionCargoAmount = 1,
                    MissionCargoVolume = cargo.CargoSize
                }
            };
            var offers = new List<MissionInstanceData>(_missions.GetAvailableMissions()) { mission };
            _missions.SetAvailableMissions(offers);
        }
        return mission;
    }

    public bool TryAcceptFirstDelivery()
    {
        var mission = GetFirstDeliveryOffer();
        if (mission == null) return false;
        bool accepted = _missions.AcceptMission(mission.MissionRuntimeId);
        if (accepted) RecordStory(StartingPathStoryCue.FirstCargoLoaded, save: true);
        return accepted;
    }

    internal void RestoreFirstDepartureOnLoad()
    {
        if (Step != StartingPathStep.FirstDelivery || !HasActiveFirstDelivery ||
            !string.IsNullOrEmpty(Player.CurrentStationId)) return;

        Progress.DepartedStartingStation = true;
        if (!string.IsNullOrEmpty(Player.CurrentPlanetId))
        {
            Progress.FirstDeliverySelectedInSpace = true;
            return;
        }

        if (!Progress.FirstDeliverySelectedInSpace)
        {
            QueueFirstMissionListStory();
            return;
        }

        var mission = _missions.GetMissionById(Progress.FirstDeliveryId);
        if (mission.Status == MissionStatus.ReadyToComplete || mission.Objective?.IsMissionCargoDelivered == true)
            return;

        Progress.FirstDeliverySelectedInSpace = false;
        Progress.SeenStory ??= new List<StartingPathStoryCue>();
        if (!Progress.SeenStory.Contains(StartingPathStoryCue.FirstMissionList))
            Progress.SeenStory.Add(StartingPathStoryCue.FirstMissionList);
    }

    private void QueueFirstMissionListStory()
    {
        if (Step == StartingPathStep.FirstDelivery && HasActiveFirstDelivery && !Progress.FirstDeliverySelectedInSpace)
            RecordStory(StartingPathStoryCue.FirstMissionList);
    }

    public void ReconcileFirstDelivery()
    {
        if (Step != StartingPathStep.FirstDelivery) { ReconcileLaterEpisodes(); return; }
        var state = _session.State;
        string id = state.Player.StartingPath.FirstDeliveryId;
        if (!string.IsNullOrEmpty(id) && state.MissionBlock?.RewardGrantedMissionIds?.Contains(id) == true)
            SetStep(StartingPathStep.BuyTradeCargo);
    }

    private void OnMissionStateChanged(MissionStateChangedEvent evt)
    {
        var path = _session.State?.Player?.StartingPath;
        if (Step == StartingPathStep.TrainingCombat && IsTrainingMission(evt.MissionRuntimeId) &&
            path.TrainingObject?.IsAggressiveToPlayer == false &&
            _missions.GetMissionById(evt.MissionRuntimeId)?.Objective?.CurrentAmount == 1)
            TickTrainingDrone(0f);
        if (IsReconMission(evt.MissionRuntimeId)) QueueReconReturnStory();
        if (path != null && (evt.MissionRuntimeId == path.FirstDeliveryId || evt.MissionRuntimeId == path.ReconId))
            ReconcileFirstDelivery();
    }

    private bool AdvanceAtBase(StartingPathStep current, StartingPathStep next)
    {
        if (!IsAtStartingBase || Step != current) return false;
        SetStep(next);
        return true;
    }

    private void SetStep(StartingPathStep next, bool save = true)
    {
        var previous = Step;
        _session.State.Player.StartingPath.Step = next;
        QueueStoryForStep(next, previous);
        PlayerAnalyticsSafe.Track(PlayerAnalyticsAction.StartingPathStepCompleted, true, contentId: previous.ToString());
        if (next != StartingPathStep.Completed)
            PlayerAnalyticsSafe.Track(PlayerAnalyticsAction.StartingPathStepStarted, true, contentId: next.ToString());
        if (save) _events.PublishSafely(new SaveNeedEvent("starting_path_" + next), _ => { });
    }
}
