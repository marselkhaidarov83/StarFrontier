public sealed class GameTimePauseScopeService : CustomService, IGameTimePauseScopeService
{
    private enum PauseScope
    {
        None,
        Galaxy,
        Planet,
        Station
    }

    private readonly IGameTimeService _gameTimeService;
    private readonly SimpleEventBus _eventBus;

    private PauseScope _activeScope = PauseScope.None;

    private bool _savedPauseState;
    private bool _hasSavedPauseState;

    private bool _planetSelectedPauseState;
    private bool _pauseWasManuallyChangedInsidePlanetScope;
    private bool _journalPauseActive;
    private bool _pauseBeforeJournal;

    public GameTimePauseScopeService() : this(
        Bootstrapper.Instance.ServiceRegistry.Get<IGameTimeService>(),
        Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>()) { }

    public GameTimePauseScopeService(IGameTimeService time, SimpleEventBus events)
    {
        _gameTimeService = time;
        _eventBus = events;
        SubscribeToEvents();
    }

    public void BeginJournalPause()
    {
        if (_journalPauseActive || _gameTimeService == null) return;
        _pauseBeforeJournal = _gameTimeService is GameTimeService time
            ? time.IsPauseRequested
            : _gameTimeService.IsPaused;
        _journalPauseActive = true;
        SetPausedInternally(true);
    }

    public void EndJournalPause(bool restore)
    {
        if (!_journalPauseActive) return;
        _journalPauseActive = false;
        if (restore && _activeScope == PauseScope.None)
            SetPausedInternally(_pauseBeforeJournal);
    }

    private void SubscribeToEvents()
    {
        if (_eventBus == null)
            return;

        _eventBus.Subscribe<StationVisitChangedEvent>(OnStationVisitChanged);
        _eventBus.Subscribe<GalaxyEnteredEvent>(OnGalaxyEntered);
        _eventBus.Subscribe<PlanetEnteredEvent>(OnPlanetEntered);
        _eventBus.Subscribe<StarSystemEnteredEvent>(OnSystemEntered);
        _eventBus.Subscribe<GameTimePauseModeSelectedEvent>(OnGameTimePauseModeSelected);
    }

    private void OnGalaxyEntered(GalaxyEnteredEvent evt)
    {
        BeginPauseScope(PauseScope.Galaxy);
    }

    private void OnPlanetEntered(PlanetEnteredEvent evt)
    {
        BeginPauseScope(PauseScope.Planet);
    }

    private void OnStationVisitChanged(StationVisitChangedEvent evt)
    {
        if (evt.Inside)
        {
            if (_activeScope != PauseScope.Station) BeginPauseScope(PauseScope.Station);
        }
        else if (_activeScope == PauseScope.Station) RestorePauseScopeIfNeeded();
    }

    private void OnSystemEntered(StarSystemEnteredEvent evt)
    {
        RestorePauseScopeIfNeeded();
    }

    private void OnGameTimePauseModeSelected(GameTimePauseModeSelectedEvent evt)
    {
        if (_activeScope != PauseScope.Planet && _activeScope != PauseScope.Station)
            return;

        _pauseWasManuallyChangedInsidePlanetScope = true;
        _planetSelectedPauseState = evt.IsPaused;

        LogCustom(
            "[GameTimePauseScopeService] Player changed Play/Pause inside planet scope. " +
            "SelectedPauseState = " + _planetSelectedPauseState
        );
    }

    private void BeginPauseScope(PauseScope scope)
    {
        if (_gameTimeService == null)
            return;

        if (!_hasSavedPauseState)
        {
            _savedPauseState = _journalPauseActive ? _pauseBeforeJournal : _gameTimeService.IsPaused;
            _hasSavedPauseState = true;
        }

        _activeScope = scope;

        if (scope == PauseScope.Planet || scope == PauseScope.Station)
            _pauseWasManuallyChangedInsidePlanetScope = false;

        SetPausedInternally(true);

        LogCustom(
            "[GameTimePauseScopeService] Pause scope started. " +
            "Scope = " + scope +
            " | SavedPauseState = " + _savedPauseState
        );
    }

    private void RestorePauseScopeIfNeeded()
    {
        if (_gameTimeService == null)
            return;

        if (_activeScope == PauseScope.None)
            return;

        if (!_hasSavedPauseState)
            return;

        PauseScope restoredScope = _activeScope;

        bool pauseStateToRestore = GetPauseStateToRestore();

        if (_journalPauseActive)
            _pauseBeforeJournal = pauseStateToRestore;
        SetPausedInternally(_journalPauseActive || pauseStateToRestore);

        ResetScopeState();

        LogCustom(
            "[GameTimePauseScopeService] Pause scope restored. " +
            "Scope = " + restoredScope +
            " | SavedPauseState = " + _savedPauseState +
            " | RestoredPauseState = " + pauseStateToRestore
        );
    }

    private bool GetPauseStateToRestore()
    {
        if (_activeScope == PauseScope.Planet || _activeScope == PauseScope.Station)
            return GetPlanetPauseStateToRestore();

        return _savedPauseState;
    }

    private bool GetPlanetPauseStateToRestore()
    {
        if (_pauseWasManuallyChangedInsidePlanetScope)
            return _planetSelectedPauseState;

        return _savedPauseState;
    }

    private void SetPausedInternally(bool paused)
    {
        _gameTimeService.SetPaused(paused);
    }

    private void ResetScopeState()
    {
        _activeScope = PauseScope.None;
        _hasSavedPauseState = false;
        _pauseWasManuallyChangedInsidePlanetScope = false;
        _planetSelectedPauseState = false;
    }
}
