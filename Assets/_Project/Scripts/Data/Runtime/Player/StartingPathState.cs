using System;
using System.Collections.Generic;

public enum StartingPathStep
{
    None,
    FindRangerBase,
    AdaptLanguage,
    RegisterCallSign,
    ReceiveShip,
    InstallWeapon,
    FirstDeliveryCompleted,
    WakeUp,
    FlyToPoint,
    ChangeCourse,
    PanCamera,
    ReturnCamera,
    FirstDelivery,
    BuyTradeCargo,
    SecondDelivery,
    SellTradeCargo,
    AcceptRecon,
    Recon,
    AcceptTraining,
    TrainingCombat,
    CollectTrainingLoot,
    ServiceShip,
    SellTrainingLoot,
    BuyUpgrade,
    InstallUpgrade,
    ReturnToBase,
    GalaxyBriefing,
    ClaimSectorMap,
    FreeFlightBriefing,
    Completed,
    ThirdFlight,
    ReturnToReception,
    RefuelForFirstJump,
    OpenTradeGalaxyMap,
    TradeJump,
    TradeEpisodeComplete
}

public enum StartingPathStoryCue
{
    Awakening = 1, FirstSignal, StationSighted, StationApproach, FirstContact, Translation,
    ShipJournal, ShipGranted, FirstAssignment, FirstCargoLoaded, FirstPlanet, FirstPayment,
    MarketAdvice, SecondAssignment, SecondCargoLoaded, FirstDeparture, GalaxyMap, FirstJump,
    SecondPayment, TradeProfit, ReconBriefing, ReconObject, ReconReport, TrainingBriefing,
    TrainingActivated, TrainingShieldDown, TrainingVictory, TrainingAbort, TrophyRecovered,
    ServiceAdvice, UpgradeAdvice, UpgradeInstalled, ReturnBriefing, SectorBriefing, FreeFlight, AfterOpeningJournal,
    FlightPracticeComplete, ShipEquipped, FirstMissionList, TradeFuelAdvice, TradePlanets, TradeEpisodeEnding,
    TradeSaleArrival, ReconDataReceived, ReconReturnFlight, TrainingApproach, TrainingStepAdvice, UpgradePurchased
}

[Serializable]
public sealed class StartingPathState
{
    public const int CurrentVersion = 1;
    public const string JournalEntry = "31.12 — 23:59:59";
    public const string JournalUnknownRoute = "Место отправления и назначения неизвестны.";

    public int Version;
    public bool StoryInitialized;
    public List<StartingPathStoryCue> PendingStory = new();
    public List<StartingPathStoryCue> SeenStory = new();
    public int StoryPage;
    public bool OpeningJournalOpened;
    public bool RangerDeparturePending;
    public bool StartingAllowancePending;
    public StartingPathStep Step;
    public string StationSystemId;
    public string StationId;
    public string WeaponInstanceId;
    public bool AwaitingFirstHangarOpen;
    public int TutorialHangarSlot;
    public bool TutorialHangarWarehouse;
    public string TutorialHangarEquipmentId;
    public string FirstDeliveryId;
    public bool FirstDeliveryBoardOpened;
    public bool DepartedStartingStation;
    public bool FirstDeliverySelectedInSpace;
    public string SecondDeliveryId;
    public string ReconId;
    public bool ReconFlightStarted;
    public int TradeQuantity;
    public string TradeCommodityId;
    public bool TutorialMarketOpened;
    public bool TutorialMarketGoodsSelected;
    public bool TutorialMarketFoodSelected;
    public int TutorialMarketPurchaseQuantity;
    public bool TutorialRefuelOpened;
    public int TutorialRefuelTarget;
    public bool TutorialGalaxyMapOpen;
    public bool TutorialTradeSystemSelected;
    public bool TutorialTradePlanetListOpened;
    public bool TutorialTradeMarketOpened;
    public int TutorialTradeSaleQuantity;
    public int TradeCost;
    public int TradeRevenue;
    public int FirstJumpFuel;
    public string UpgradeInstanceId;
    public string TrainingNpcId;
    public bool TrainingFlightStarted;
    public SystemNpcRuntimeState TrainingObject;
    public UnityEngine.Vector3 TrophyPosition;
    public int CollectedTrophies;
    public bool TrainingShieldDown;
    public bool TrainingStepped;
    public int TrainingAttempts;
    public int TrainingHullBefore;
    public int TrainingShieldBefore;
    public bool SectorMapGranted;

    public static bool IsFlightPractice(StartingPathStep step) => step is StartingPathStep.FlyToPoint or
        StartingPathStep.ChangeCourse or StartingPathStep.ThirdFlight;

    public static bool IsLanguageUnadapted(StartingPathStep step) => IsFlightPractice(step) ||
        step is StartingPathStep.WakeUp or StartingPathStep.PanCamera or StartingPathStep.ReturnCamera or
            StartingPathStep.FindRangerBase or StartingPathStep.AdaptLanguage;

    public static bool IsBeforeShipGrant(PlayerState player) =>
        player?.StartingPath is { Version: CurrentVersion, Step: StartingPathStep.WakeUp or
            StartingPathStep.FlyToPoint or StartingPathStep.ChangeCourse or StartingPathStep.ThirdFlight or StartingPathStep.PanCamera or
            StartingPathStep.ReturnCamera or StartingPathStep.FindRangerBase or
            StartingPathStep.AdaptLanguage or StartingPathStep.RegisterCallSign or StartingPathStep.ReceiveShip };
}
