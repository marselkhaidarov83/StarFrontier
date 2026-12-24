using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class StartingPathService
{
    public bool ShouldResumeTrainingOnSceneLoad =>
        StartingPathState.IsFlightPractice(Step) ||
        Step is StartingPathStep.PanCamera or StartingPathStep.ReturnCamera ||
        (Step == StartingPathStep.FindRangerBase &&
            Progress is { RangerDeparturePending: false } &&
            CurrentStory.Cue == StartingPathStoryCue.FirstSignal);

    public bool ShouldHighlightOpeningJournal =>
        Step == StartingPathStep.WakeUp &&
        Progress is { OpeningJournalOpened: false } path &&
        path.SeenStory?.Contains(StartingPathStoryCue.Awakening) == true;

    public bool ShouldHighlightHangar =>
        Step == StartingPathStep.InstallWeapon && CurrentStory.Cue == default &&
        Progress.SeenStory?.Contains(StartingPathStoryCue.ShipGranted) == true && IsAtStartingBase;

    public bool ShouldHighlightReception =>
        Step == StartingPathStep.ReturnToReception && CurrentStory.Cue == default && IsAtStartingBase;

    public bool ShouldHighlightRangerFlight =>
        Step == StartingPathStep.FindRangerBase &&
        Progress is { RangerDeparturePending: true } path &&
        path.SeenStory?.Contains(StartingPathStoryCue.StationSighted) == true;

    public bool ShouldRestoreRangerRoute
    {
        get
        {
            if (Step != StartingPathStep.FindRangerBase ||
                Progress.SeenStory?.Contains(StartingPathStoryCue.StationSighted) != true) return false;

            var travel = Registry.Get<ISystemTravelService>().State;
            return travel?.Destination?.StationId != RangerStationId ||
                (!Progress.RangerDeparturePending && travel?.IsFlying != true);
        }
    }

    public string RangerStationId => Progress?.StationId;

    internal void RestoreRangerStationBriefingOnLoad()
    {
        var path = Progress;
        var player = Player;
        if (Step != StartingPathStep.FindRangerBase || path is not { RangerDeparturePending: false } ||
            player == null || player.CurrentSystemId != path.StationSystemId || player.IsOnPlanet() ||
            !string.IsNullOrEmpty(player.CurrentStationId) ||
            path.SeenStory?.Remove(StartingPathStoryCue.StationSighted) != true) return;

        path.RangerDeparturePending = true;
        path.PendingStory ??= new List<StartingPathStoryCue>();
        path.PendingStory.Remove(StartingPathStoryCue.StationSighted);
        path.PendingStory.Insert(0, StartingPathStoryCue.StationSighted);
        path.StoryPage = 0;
    }

    public bool IsFlyingToRangerStation
    {
        get
        {
            if (Step != StartingPathStep.FindRangerBase || Progress.RangerDeparturePending) return false;
            var travel = Registry.Get<ISystemTravelService>().State;
            return travel?.IsFlying == true && travel.Destination?.StationId == Progress.StationId;
        }
    }

    public bool PrepareRangerDeparture()
    {
        var path = Progress;
        if (Step != StartingPathStep.FindRangerBase || path?.RangerDeparturePending != true ||
            Player?.CurrentSystemId != path.StationSystemId || Player.IsOnPlanet() ||
            !string.IsNullOrEmpty(Player.CurrentStationId)) return false;

        var station = _config.GetStarSystemConfigById(path.StationSystemId)?.Station;
        if (station == null || station.Id != path.StationId) return false;

        Registry.Get<IGameTimeService>().SetPaused(true);
        var travel = Registry.Get<ISystemTravelService>();
        if (travel.State == null) return false;
        if (travel.State.Destination?.StationId != station.Id || travel.State.IsFlying)
            travel.SetStationDestination(station, startImmediately: false);
        return travel.State?.Destination?.StationId == station.Id;
    }

    public bool TryResumeRangerFlight()
    {
        if (!ShouldHighlightRangerFlight) return false;
        if (PrepareRangerDeparture())
        {
            var travel = Registry.Get<ISystemTravelService>();
            if (!travel.State.IsFlying)
                travel.StartTravel();
            if (travel.State.IsFlying)
            {
                Progress.RangerDeparturePending = false;
                Registry.Get<IGameTimeService>().SetPaused(false);
                _events.Publish(new SystemObjectsPanelCloseRequestedEvent2A());
                RequestPathSave();
            }
        }
        return true;
    }

    public void ObserveOpeningJournalClosed()
    {
        if (Step is StartingPathStep.None or StartingPathStep.Completed ||
            Progress?.SeenStory?.Contains(StartingPathStoryCue.Awakening) != true) return;
        Progress.OpeningJournalOpened = true;
        RecordStory(StartingPathStoryCue.AfterOpeningJournal, save: true);
    }

    public (StartingPathStoryCue Cue, int Page) CurrentStory
    {
        get
        {
            var pending = Progress?.PendingStory;
            return pending != null && pending.Count > 0 ? (pending[0], Progress.StoryPage) : default;
        }
    }

    public string StoryPlayerName => Player?.PlayerName;

    public bool ShouldHighlightGalaxyMap => Step == StartingPathStep.OpenTradeGalaxyMap &&
        Player.CurrentSystemId == Progress.StationSystemId &&
        string.IsNullOrEmpty(Player.CurrentPlanetId) && string.IsNullOrEmpty(Player.CurrentStationId) &&
        CurrentStory.Cue == default && Progress.SeenStory?.Contains(StartingPathStoryCue.FirstDeparture) == true;
    internal void ResetTradeSystemChoice()
    {
        if (!IsTutorialTradeGalaxy ||
            !string.IsNullOrEmpty(Player.CurrentPlanetId) || !string.IsNullOrEmpty(Player.CurrentStationId)) return;

        var path = Progress;
        path.Step = StartingPathStep.OpenTradeGalaxyMap;
        path.TutorialGalaxyMapOpen = false;
        path.TutorialTradeSystemSelected = false;
        if (CurrentStory.Cue == StartingPathStoryCue.GalaxyMap)
            path.StoryPage = 0;
        path.PendingStory?.Remove(StartingPathStoryCue.GalaxyMap);
        path.SeenStory ??= new List<StartingPathStoryCue>();
        if (!path.SeenStory.Contains(StartingPathStoryCue.FirstDeparture))
            path.SeenStory.Add(StartingPathStoryCue.FirstDeparture);

        var travel = Registry.Get<ISystemTravelService>();
        if (travel.State?.Destination?.Type == TravelDestinationType.SystemExit)
            travel.CancelTravel();
    }

    public bool StoryShipDamaged
    {
        get
        {
            var ship = Player?.GetActiveShip();
            return ship != null && ship.CurrentHull < ship.HullCapacity;
        }
    }

    public Sprite StoryFactionImage(string configId) =>
        _config.GetEnemyConfigById(configId)?.CombatSprite ?? _config.GetAllyConfigById(configId)?.CombatSprite;

    private void ContinueBaseBriefing(bool save)
    {
        if (Step == StartingPathStep.GalaxyBriefing && CurrentStory.Cue == default &&
            Progress.SeenStory?.Contains(StartingPathStoryCue.ReturnBriefing) == true && IsAtStartingBase)
            SetStep(StartingPathStep.ClaimSectorMap, save);
    }

    public void InitializeStory()
    {
        if (Progress == null || Step is StartingPathStep.None or StartingPathStep.Completed) return;
        if (Step == StartingPathStep.FreeFlightBriefing)
        {
            // Older sessions can be on a removed page or waiting for the former second confirmation.
            if (CurrentStory.Cue == StartingPathStoryCue.FreeFlight) Progress.StoryPage = 0;
            else if (CurrentStory.Cue == default)
            {
                Progress.SeenStory?.Remove(StartingPathStoryCue.FreeFlight);
                RecordStory(StartingPathStoryCue.FreeFlight);
            }
        }
        var previousCue = CurrentStory.Cue;
        Progress.PendingStory?.RemoveAll(cue => cue is StartingPathStoryCue.SecondAssignment or
            StartingPathStoryCue.SecondCargoLoaded or
            StartingPathStoryCue.SecondPayment);
        if (previousCue != CurrentStory.Cue) Progress.StoryPage = 0;
        // Older E07 saves may point to a page now included in the combined advice.
        if (CurrentStory is (StartingPathStoryCue.ServiceAdvice, 2))
        {
            Progress.PendingStory.RemoveAt(0);
            Progress.SeenStory.Add(StartingPathStoryCue.ServiceAdvice);
            Progress.StoryPage = 0;
            RecordStory(StartingPathStoryCue.UpgradeAdvice);
        }
        if (CurrentStory.Cue == StartingPathStoryCue.UpgradeAdvice) Progress.StoryPage = 0;
        if (CurrentStory is (StartingPathStoryCue.FirstSignal or StartingPathStoryCue.FirstPayment or
            StartingPathStoryCue.MarketAdvice or StartingPathStoryCue.TradeProfit, > 0))
            Progress.StoryPage = 0;
        if (Step == StartingPathStep.TradeEpisodeComplete &&
            Progress.SeenStory?.Contains(StartingPathStoryCue.TradeEpisodeEnding) == true)
            SetStep(StartingPathStep.AcceptRecon);
        if (ShouldHighlightRangerFlight)
            PrepareRangerDeparture();
        if (Step == StartingPathStep.WakeUp && Progress.SeenStory?.Contains(StartingPathStoryCue.AfterOpeningJournal) == true)
            SetStep(StartingPathStep.FlyToPoint);
        if (Step is StartingPathStep.PanCamera or StartingPathStep.ReturnCamera &&
            Progress.SeenStory?.Contains(StartingPathStoryCue.FlightPracticeComplete) == true)
            RecordStory(StartingPathStoryCue.FirstSignal, save: true);
        QueueReconReturnStory();
        // Older saves can be waiting at the former intermediate confirmation.
        ContinueBaseBriefing(save: true);
        if (Progress.StoryInitialized) return;
        Progress.StoryInitialized = true;
        QueueStoryForStep(Step, StartingPathStep.None);
        if (Progress.PendingStory is { Count: > 0 })
            RequestPathSave();
    }

    public void AdvanceStory(StartingPathStoryCue cue, int page, bool finish)
    {
        if (CurrentStory != (cue, page) || (int)cue == 0) return;
        if (finish)
        {
            bool completesTutorial = cue == StartingPathStoryCue.FreeFlight && Step == StartingPathStep.FreeFlightBriefing;
            if (completesTutorial && Tutorial.UseOpeningBalance && Tutorial.TutorialCompletionAstralites > 0 &&
                Player?.GetActiveShip()?.Cargo?.AddLootItem("item_astralite_ai_01", Tutorial.TutorialCompletionAstralites) != true)
                return;
            Progress.PendingStory.RemoveAt(0);
            Progress.SeenStory.Add(cue);
            Progress.StoryPage = 0;
            if (completesTutorial)
            {
                if (Tutorial.UseOpeningBalance)
                {
                    Player.Credits = (int)Math.Min(int.MaxValue, (long)Player.Credits + Tutorial.TutorialCompletionCredits);
                    Player.Diamonds = (int)Math.Min(int.MaxValue, (long)Player.Diamonds + Tutorial.TutorialCompletionDiamonds);
                }
                SetStep(StartingPathStep.Completed, save: false);
                if (Tutorial.UseOpeningBalance)
                {
                    _events.PublishSafely(new CreditsChangedEvent(Player.Credits), _ => { });
                    _events.PublishSafely(new DiamondsChangedEvent(Player.Diamonds), _ => { });
                    _events.PublishSafely(new CargoChangedEvent(Registry.Get<IInventoryService>().GetUsedCargo()), _ => { });
                }
            }
            if (cue == StartingPathStoryCue.ReturnBriefing)
                ContinueBaseBriefing(save: false);
            if (cue == StartingPathStoryCue.SectorBriefing && GuideSectorMap)
            {
                // A debug session may already have the second sector open.
                foreach (var sector in _config.GetAllSectors())
                    if (sector?.Order == 2 && _session.State.Galaxy.Sectors.Exists(r => r?.SectorId == sector.Id && r.IsUnlocked))
                        OnSectorMapPurchased(2);
            }
            if (cue == StartingPathStoryCue.AfterOpeningJournal && Step == StartingPathStep.WakeUp)
                SetStep(StartingPathStep.FlyToPoint, save: false);
            if (cue == StartingPathStoryCue.TradeEpisodeEnding && Step == StartingPathStep.TradeEpisodeComplete)
                SetStep(StartingPathStep.AcceptRecon, save: false);
            if (cue == StartingPathStoryCue.FlightPracticeComplete)
                RecordStory(StartingPathStoryCue.FirstSignal);
            if (cue == StartingPathStoryCue.ReconReport && Step == StartingPathStep.AcceptTraining)
                RecordStory(StartingPathStoryCue.TrainingBriefing);
            if (cue == StartingPathStoryCue.TrainingActivated && Step == StartingPathStep.TrainingCombat)
            {
                var drone = EnsureTrainingObject(Progress.TrainingNpcId, true);
                if (drone != null)
                {
                    drone.IsAggressiveToPlayer = true;
                    drone.CurrentBehavior = SystemNpcBehaviorType.EngageEnemies;
                }
                Registry.Get<IGameTimeService>().SetPaused(true);
            }
            if (cue == StartingPathStoryCue.FirstAssignment && GetFirstDeliveryOffer() != null)
                _events.PublishSafely(new GovernmentEnteredEvent(), _ => { });
            if (cue == StartingPathStoryCue.FirstSignal &&
                Step is StartingPathStep.PanCamera or StartingPathStep.ReturnCamera or StartingPathStep.FindRangerBase)
            {
                Progress.RangerDeparturePending = true;
                if (Step != StartingPathStep.FindRangerBase)
                    SetStep(StartingPathStep.FindRangerBase, save: false);
                RecordStory(StartingPathStoryCue.StationSighted);
                PrepareRangerDeparture();
            }
        }
        else Progress.StoryPage++;
        if (cue == StartingPathStoryCue.ShipGranted && page == 0)
            GrantStartingAllowance();
        RequestPathSave();
    }

    private void SubscribeStory()
    {
        _events.Subscribe<StationSelectedEvent>(evt =>
        {
            if (Step == StartingPathStep.FindRangerBase && evt?.Station?.Id == Progress.StationId)
                RecordStory(StartingPathStoryCue.StationSighted, save: true);
        });
        _events.Subscribe<PlanetEnteredEvent>(evt =>
        {
            if (Step == StartingPathStep.FirstDelivery && HasActiveFirstDelivery && evt?.PlanetId == Tutorial.FirstDeliveryPlanet?.Id)
                RecordStory(StartingPathStoryCue.FirstPlanet, save: true);
            if (Step == StartingPathStep.BuyTradeCargo && evt?.PlanetId == Tutorial.TradeOrigin?.Id)
                RecordStory(StartingPathStoryCue.MarketAdvice, save: true);
            if (Step == StartingPathStep.SellTradeCargo && AtTradeDestination && !Progress.TutorialTradeMarketOpened)
                RecordStory(StartingPathStoryCue.TradeSaleArrival, save: true);
            if ((Step is StartingPathStep.ServiceShip or StartingPathStep.SellTrainingLoot) && AtServicePlanet)
                SetStep(StartingPathStep.BuyUpgrade);
        });
        _events.Subscribe<GalaxyEnteredEvent>(_ =>
        {
            if (ShouldHighlightGalaxyMap)
            {
                Progress.TutorialGalaxyMapOpen = true;
                SetStep(StartingPathStep.TradeJump, save: false);
                RecordStory(StartingPathStoryCue.GalaxyMap);
                RequestPathSave();
                return;
            }
            if (!IsTutorialTradeGalaxy) return;
            if (!Progress.TutorialGalaxyMapOpen)
            {
                Progress.TutorialGalaxyMapOpen = true;
                RecordStory(StartingPathStoryCue.GalaxyMap);
                RequestPathSave();
            }
            else RecordStory(StartingPathStoryCue.GalaxyMap, save: true);
        });
        _events.Subscribe<StarSystemEnteredEvent>(_ =>
        {
            if (IsTutorialTradeGalaxy && Progress.TutorialGalaxyMapOpen)
            {
                var travel = Registry.Get<ISystemTravelService>().State;
                if (travel is { Status: SystemTravelStatus.Flying, Destination: { Type: TravelDestinationType.SystemExit } })
                    Progress.TutorialGalaxyMapOpen = false;
                else
                    ResetTradeSystemChoice();
                RequestPathSave();
            }
            ObserveStoryDeparture();
        });
    }

    private void ObserveStoryDeparture()
    {
        if (Step == StartingPathStep.OpenTradeGalaxyMap &&
            Player.CurrentSystemId == Progress.StationSystemId &&
            string.IsNullOrEmpty(Player.CurrentPlanetId) && string.IsNullOrEmpty(Player.CurrentStationId))
            RecordStory(StartingPathStoryCue.FirstDeparture, save: true);
    }

    private void RecordStory(StartingPathStoryCue cue, bool save = false)
    {
        var path = Progress;
        if (path == null || Step is StartingPathStep.None or StartingPathStep.Completed) return;
        path.PendingStory ??= new List<StartingPathStoryCue>();
        path.SeenStory ??= new List<StartingPathStoryCue>();
        if (path.PendingStory.Contains(cue) || path.SeenStory.Contains(cue)) return;
        path.PendingStory.Add(cue);
        if (save) RequestPathSave();
    }

    private void QueueStoryForStep(StartingPathStep step, StartingPathStep previous)
    {
        switch (step)
        {
            case StartingPathStep.WakeUp: RecordStory(StartingPathStoryCue.Awakening); break;
            case StartingPathStep.PanCamera when previous == StartingPathStep.ThirdFlight:
                RecordStory(StartingPathStoryCue.FlightPracticeComplete);
                break;
            case StartingPathStep.FindRangerBase: RecordStory(StartingPathStoryCue.FirstSignal); break;
            case StartingPathStep.AdaptLanguage: RecordStory(StartingPathStoryCue.FirstContact); break;
            case StartingPathStep.RegisterCallSign: RecordStory(StartingPathStoryCue.Translation); break;
            case StartingPathStep.ReceiveShip: RecordStory(StartingPathStoryCue.ShipJournal); break;
            case StartingPathStep.InstallWeapon: RecordStory(StartingPathStoryCue.ShipGranted); break;
            case StartingPathStep.ReturnToReception: RecordStory(StartingPathStoryCue.ShipEquipped); break;
            case StartingPathStep.FirstDelivery:
                RecordStory(HasActiveFirstDelivery ? StartingPathStoryCue.FirstCargoLoaded : StartingPathStoryCue.FirstAssignment);
                break;
            case StartingPathStep.BuyTradeCargo:
                RecordStory(StartingPathStoryCue.FirstPayment);
                if (AtTradeOrigin) RecordStory(StartingPathStoryCue.MarketAdvice);
                break;
            case StartingPathStep.RefuelForFirstJump: RecordStory(StartingPathStoryCue.TradeFuelAdvice); break;
            case StartingPathStep.TradeEpisodeComplete: RecordStory(StartingPathStoryCue.TradeEpisodeEnding); break;
            case StartingPathStep.AcceptRecon: RecordStory(StartingPathStoryCue.TradeProfit); break;
            case StartingPathStep.AcceptTraining:
                if (previous != StartingPathStep.TrainingCombat) RecordStory(StartingPathStoryCue.ReconReport);
                break;
            case StartingPathStep.CollectTrainingLoot: RecordStory(StartingPathStoryCue.TrainingVictory); break;
            case StartingPathStep.ServiceShip: RecordStory(StartingPathStoryCue.TrophyRecovered); break;
            case StartingPathStep.SellTrainingLoot: RecordStory(StartingPathStoryCue.ServiceAdvice); break;
            case StartingPathStep.BuyUpgrade:
                RecordStory(StartingPathStoryCue.ServiceAdvice);
                RecordStory(StartingPathStoryCue.UpgradeAdvice);
                break;
            case StartingPathStep.InstallUpgrade: RecordStory(StartingPathStoryCue.UpgradePurchased); break;
            case StartingPathStep.ReturnToBase: RecordStory(StartingPathStoryCue.UpgradeInstalled); break;
            case StartingPathStep.GalaxyBriefing: RecordStory(StartingPathStoryCue.ReturnBriefing); break;
            case StartingPathStep.ClaimSectorMap: RecordStory(StartingPathStoryCue.SectorBriefing); break;
            case StartingPathStep.FreeFlightBriefing: RecordStory(StartingPathStoryCue.FreeFlight); break;
        }
    }
}
