using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class SystemTransitionController2 : CustomMonoBehaviour
{
    [Header("FX")]
    [SerializeField]
    private ArrivalFxView2 systemJumpFlash;

    [Header("Error Message")]
    [SerializeField]
    private Image errorImage;

    [SerializeField]
    private TMP_Text errorText;

    [SerializeField]
    private float showDuration = 2f;

    private SimpleEventBus _eventBus;
    private ISystemTravelService _systemTravelService;
    private ITravelService _travelService;
    private IGameSessionService _gameSessionService;
    private IGameStateMachine _gameStateMachine;

    private void Start()
    {
        if (Bootstrapper.Instance == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "Bootstrapper.Instance is null.");

            return;
        }

        if (Bootstrapper.Instance.ServiceRegistry == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "ServiceRegistry is null.");

            return;
        }

        IServiceRegistry registry =
            Bootstrapper.Instance.ServiceRegistry;

        _eventBus =
            registry.Get<SimpleEventBus>();

        _travelService =
            registry.Get<ITravelService>();

        _systemTravelService =
            registry.Get<ISystemTravelService>();

        _gameSessionService =
            registry.Get<IGameSessionService>();

        _gameStateMachine =
            registry.Get<IGameStateMachine>();

        if (_eventBus == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "SimpleEventBus not found.");

            return;
        }

        if (_travelService == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "ITravelService not found.");

            return;
        }

        if (_systemTravelService == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "ISystemTravelService not found.");

            return;
        }

        if (_gameSessionService == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "IGameSessionService not found.");

            return;
        }

        if (_gameStateMachine == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "IGameStateMachine not found.");

            return;
        }

        _eventBus.Subscribe<SystemTravelCompletedEvent>(
            OnTravelCompleted);
        _eventBus.Subscribe<PlanetLandingBlockedEvent2A>(OnPlanetLandingBlocked);
        _eventBus.Subscribe<SpaceLootFeedbackEvent2A>(OnSpaceLootFeedback);

        LogCustom(
            "SystemTravelCompletedEvent subscribed");
    }

    private void OnDestroy()
    {
        if (_eventBus != null)
        {
            _eventBus.Unsubscribe<SystemTravelCompletedEvent>(
                OnTravelCompleted);
            _eventBus.Unsubscribe<PlanetLandingBlockedEvent2A>(OnPlanetLandingBlocked);
            _eventBus.Unsubscribe<SpaceLootFeedbackEvent2A>(OnSpaceLootFeedback);
        }
    }

    private void OnPlanetLandingBlocked(PlanetLandingBlockedEvent2A evt)
    {
        ShowMessage(PlanetLandingRules2A.BlockedMessage);
    }

    private void OnSpaceLootFeedback(SpaceLootFeedbackEvent2A evt)
    {
        ShowMessage(evt.Message);
    }

    private void OnTravelCompleted(
        SystemTravelCompletedEvent evt)
    {
        if (evt.DestinationType != TravelDestinationType.SystemExit)
            return;

        if (_gameSessionService == null ||
            _gameSessionService.State == null ||
            _gameSessionService.State.Player == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "Player state is not available.");

            return;
        }

        string targetSystemId =
            string.IsNullOrWhiteSpace(evt.TargetSystemId)
                ? string.Empty
                : evt.TargetSystemId.Trim();

        if (IsDebug())
        {
            AppLog.Info(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "System exit reached. Target system: " + targetSystemId);
        }

        string currentSystemId =
            _gameSessionService
                .State
                .Player
                .CurrentSystemId;

        if (string.Equals(
                currentSystemId,
                targetSystemId,
                StringComparison.Ordinal))
        {
            _eventBus.Publish(
                new StarSystemEnteredEvent(
                    targetSystemId));

            return;
        }

        if (_travelService == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "Cannot perform travel: ITravelService is null.");

            return;
        }

        TravelFailReason failReason =
            _travelService.GetTravelFailReason(
                currentSystemId,
                targetSystemId);

        if (failReason != TravelFailReason.None)
        {
            ShowTravelFailReason(failReason);
            return;
        }

        if (_gameStateMachine == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                typeof(SystemTransitionController2),
                "Cannot enter target system: IGameStateMachine is null.");

            return;
        }

        LoadingSceneContext.SetSystemTravel(
            _gameSessionService.State);

        _gameStateMachine.Enter(
            new SystemState(targetSystemId));
    }

    // Проверка выбора выхода общая для карты и списка объектов.
    // Топливо здесь не списывается; фактический прыжок проверяет его повторно.
    public bool ValidateSystemExitSelection(string fromSystemId, string toSystemId)
    {
        IServiceRegistry registry = Bootstrapper.Instance != null
            ? Bootstrapper.Instance.ServiceRegistry
            : null;
        if (_travelService == null && registry != null)
            registry.TryGet(out _travelService);

        if (_travelService == null)
        {
            AppLog.Error(DebugLogChannel.Travel,
                "[SystemTransitionController2] Cannot validate exit: ITravelService is missing.");
            return false;
        }

        TravelFailReason failReason = _travelService.GetTravelFailReason(fromSystemId, toSystemId);
        if (failReason is TravelFailReason.FuelTankNotInstalled or TravelFailReason.EngineNotInstalled or TravelFailReason.BrokenFuelTank)
        {
            ShowTravelFailReason(failReason);
            return false;
        }

        if (failReason == TravelFailReason.NotEnoughFuel)
            ShowTravelFailReason(failReason);
        return true;
    }

    /// <summary>
    /// Показывает сообщение для причины отказа перелёта.
    ///
    /// Используется:
    /// - при выборе точки выхода;
    /// - при повторной проверке перед перелётом.
    /// </summary>
    public void ShowTravelFailReason(
        TravelFailReason failReason,
        MonoBehaviour runner = null)
    {
        switch (failReason)
        {
            case TravelFailReason.StartingBaseRequired:
                ShowMessage(StartingPathUi.BaseRequired, runner);
                break;

            case TravelFailReason.EngineNotInstalled:
                ShowMessage(ShipLoadoutRules.EngineNotInstalledMessage, runner);
                break;

            case TravelFailReason.BrokenFuelTank:
                ShowMessage(ShipLoadoutRules.BrokenFuelTankMessage, runner);
                break;

            case TravelFailReason.FuelTankNotInstalled:
                ShowMessage(ShipLoadoutRules.FuelTankNotInstalledMessage, runner);
                break;

            case TravelFailReason.NotEnoughFuel:
                ShowMessage(
                    "Для прыжка недостаточно топлива", runner);
                break;

            case TravelFailReason.SystemsAreNotNeighbors:
                ShowMessage(
                    "Перелёт в выбранную систему " +
                    "из текущей невозможен", runner);
                break;

            default:
                break;
        }
    }

    /// <summary>
    /// Показывает текст через существующий
    /// объект ошибки на SystemScene.
    /// </summary>
    public void ShowMessage(
        string text,
        MonoBehaviour runner = null,
        bool aboveDialogs = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        GameObject messageObject = errorImage != null ? errorImage.gameObject :
            errorText != null ? errorText.gameObject : null;
        if (messageObject == null) return;
        var bannerCanvas = messageObject.GetComponent<Canvas>();
        if (aboveDialogs && bannerCanvas == null)
        {
            var rootCanvas = messageObject.transform.parent?.GetComponentInParent<Canvas>()?.rootCanvas;
            bannerCanvas = messageObject.AddComponent<Canvas>();
            if (rootCanvas != null) bannerCanvas.sortingLayerID = rootCanvas.sortingLayerID;
            bannerCanvas.sortingOrder = 110; // Equipment dialogs use sorting order 100.
        }
        if (bannerCanvas != null) bannerCanvas.overrideSorting = aboveDialogs;
        if (errorText != null) errorText.text = text;
        TimedErrorImage2A timer = messageObject.GetComponent<TimedErrorImage2A>();
        if (timer == null) timer = messageObject.AddComponent<TimedErrorImage2A>();
        timer.ShowFor(showDuration);
        messageObject.SetActive(true);
    }
}
