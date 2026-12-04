using System.Collections.Generic;
using UnityEngine;

public sealed partial class StartingPathService
{
    public bool ShouldHighlightOpeningJournal =>
        Step == StartingPathStep.WakeUp &&
        Progress is { OpeningJournalOpened: false } path &&
        path.SeenStory?.Contains(StartingPathStoryCue.Awakening) == true;

    public bool ShouldHighlightRangerFlight =>
        Step == StartingPathStep.FindRangerBase &&
        Progress is { RangerDeparturePending: true } path &&
        path.SeenStory?.Contains(StartingPathStoryCue.StationSighted) == true;

    public string RangerStationId => Progress?.StationId;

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

    public bool StoryShipDamaged
    {
        get
        {
            var ship = Player?.GetActiveShip();
            return ship != null && ship.CurrentHull < ship.HullCapacity;
        }
    }

    public Sprite StoryFactionImage(string enemyConfigId) => _config.GetEnemyConfigById(enemyConfigId)?.CombatSprite;

    public void InitializeStory()
    {
        if (Progress == null || Step is StartingPathStep.None or StartingPathStep.Completed) return;
        if (CurrentStory is (StartingPathStoryCue.FirstSignal, > 0))
            Progress.StoryPage = 0;
        if (ShouldHighlightRangerFlight)
            PrepareRangerDeparture();
        if (Step == StartingPathStep.WakeUp && Progress.SeenStory?.Contains(StartingPathStoryCue.AfterOpeningJournal) == true)
            SetStep(StartingPathStep.FlyToPoint);
        if (Step is StartingPathStep.PanCamera or StartingPathStep.ReturnCamera &&
            Progress.SeenStory?.Contains(StartingPathStoryCue.FlightPracticeComplete) == true)
            RecordStory(StartingPathStoryCue.FirstSignal, save: true);
        if (Progress.StoryInitialized) return;
        Progress.StoryInitialized = true;
        QueueStoryForStep(Step, StartingPathStep.None);
    }

    public void AdvanceStory(StartingPathStoryCue cue, int page, bool finish)
    {
        if (CurrentStory != (cue, page) || (int)cue == 0) return;
        if (finish)
        {
            Progress.PendingStory.RemoveAt(0);
            Progress.SeenStory.Add(cue);
            Progress.StoryPage = 0;
            if (cue == StartingPathStoryCue.AfterOpeningJournal && Step == StartingPathStep.WakeUp)
                SetStep(StartingPathStep.FlyToPoint, save: false);
            if (cue == StartingPathStoryCue.FlightPracticeComplete)
                RecordStory(StartingPathStoryCue.FirstSignal);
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
            if ((Step is StartingPathStep.ServiceShip or StartingPathStep.SellTrainingLoot) && AtTradeDestination)
                RecordStory(StartingPathStoryCue.ServiceAdvice, save: true);
        });
        _events.Subscribe<GalaxyEnteredEvent>(_ =>
        {
            if (Step == StartingPathStep.SecondDelivery && HasActiveSecondDelivery)
            {
                ObserveStoryDeparture();
                RecordStory(StartingPathStoryCue.GalaxyMap, save: true);
            }
        });
    }

    private void ObserveStoryDeparture()
    {
        if (Step == StartingPathStep.SecondDelivery && HasActiveSecondDelivery &&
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
            case StartingPathStep.FirstDelivery:
                RecordStory(HasActiveFirstDelivery ? StartingPathStoryCue.FirstCargoLoaded : StartingPathStoryCue.FirstAssignment);
                break;
            case StartingPathStep.BuyTradeCargo:
                RecordStory(StartingPathStoryCue.FirstPayment);
                if (AtTradeOrigin) RecordStory(StartingPathStoryCue.MarketAdvice);
                break;
            case StartingPathStep.SecondDelivery:
                RecordStory(HasActiveSecondDelivery ? StartingPathStoryCue.SecondCargoLoaded : StartingPathStoryCue.SecondAssignment);
                break;
            case StartingPathStep.SellTradeCargo: RecordStory(StartingPathStoryCue.SecondPayment); break;
            case StartingPathStep.AcceptRecon: RecordStory(StartingPathStoryCue.TradeProfit); break;
            case StartingPathStep.Recon:
                RecordStory(StartingPathStoryCue.ReconBriefing);
                if (ReconScanned) RecordStory(StartingPathStoryCue.ReconObject);
                break;
            case StartingPathStep.AcceptTraining:
                if (previous != StartingPathStep.TrainingCombat) RecordStory(StartingPathStoryCue.ReconReport);
                break;
            case StartingPathStep.TrainingCombat: RecordStory(StartingPathStoryCue.TrainingBriefing); break;
            case StartingPathStep.CollectTrainingLoot: RecordStory(StartingPathStoryCue.TrainingVictory); break;
            case StartingPathStep.ServiceShip: RecordStory(StartingPathStoryCue.TrophyRecovered); break;
            case StartingPathStep.SellTrainingLoot: RecordStory(StartingPathStoryCue.ServiceAdvice); break;
            case StartingPathStep.BuyUpgrade: RecordStory(StartingPathStoryCue.UpgradeAdvice); break;
            case StartingPathStep.ReturnToBase: RecordStory(StartingPathStoryCue.UpgradeInstalled); break;
            case StartingPathStep.GalaxyBriefing: RecordStory(StartingPathStoryCue.ReturnBriefing); break;
            case StartingPathStep.ClaimSectorMap: RecordStory(StartingPathStoryCue.SectorBriefing); break;
            case StartingPathStep.FreeFlightBriefing: RecordStory(StartingPathStoryCue.FreeFlight); break;
        }
    }
}
