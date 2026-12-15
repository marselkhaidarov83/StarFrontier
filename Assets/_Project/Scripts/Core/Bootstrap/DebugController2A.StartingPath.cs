using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class DebugController2A
{
    [ContextMenu("STAR FRONTIER/Обучение/E01 — Пробуждение")]
    private void DebugStartEpisode01() => DebugStartEpisode(1);

    [ContextMenu("STAR FRONTIER/Обучение/E02 — Первый контакт")]
    private void DebugStartEpisode02() => DebugStartEpisode(2);

    [ContextMenu("STAR FRONTIER/Обучение/E03 — Первые заработанные деньги")]
    private void DebugStartEpisode03() => DebugStartEpisode(3);

    [ContextMenu("STAR FRONTIER/Обучение/E04 — К другой звезде")]
    private void DebugStartEpisode04() => DebugStartEpisode(4);

    [ContextMenu("STAR FRONTIER/Обучение/E05 — Неизвестный объект")]
    private void DebugStartEpisode05() => DebugStartEpisode(5);

    [ContextMenu("STAR FRONTIER/Обучение/E06 — Первый бой")]
    private void DebugStartEpisode06() => DebugStartEpisode(6);

    [ContextMenu("STAR FRONTIER/Обучение/E07 — Обслуживание и улучшение")]
    private void DebugStartEpisode07() => DebugStartEpisode(7);

    [ContextMenu("STAR FRONTIER/Обучение/E08 — Возвращение на базу")]
    private void DebugStartEpisode08() => DebugStartEpisode(8);

    [ContextMenu("STAR FRONTIER/Обучение/E08а — Прибытие на Пост Первопроходцев")]
    private void DebugStartEpisode08A() => DebugStartEpisode(8, atBase: true);

    [ContextMenu("STAR FRONTIER/Обучение/Пропустить обучение")]
    private void DebugSkipTutorial() =>
        StartTutorialDebugSession(path => path.CreateSkippedTutorialDebugState(), "tutorial_debug_skipped");

    private void DebugStartEpisode(int episode, bool atBase = false) =>
        StartTutorialDebugSession(path => path.CreateEpisodeDebugState(episode, atBase),
            atBase ? "tutorial_debug_e08a" : $"tutorial_debug_e{episode:00}");

    private void StartTutorialDebugSession(Func<StartingPathService, GameRuntimeState> createState, string saveReason)
    {
        var registry = ServiceRegistry;
        if (!CanStartTutorialDebugSession() || registry == null ||
            !registry.TryGet<ISaveService>(out var saves))
            return;

        var path = registry.Get<StartingPathService>();
        GameRuntimeState state;
        try
        {
            state = createState(path);
        }
        catch (InvalidOperationException exception)
        {
            AppLog.Warning(DebugLogChannel.DebugTools, $"Не удалось открыть тестовую сессию {saveReason}. {exception.Message}");
            return;
        }

        var session = registry.Get<IGameSessionService>();

        registry.Get<ISystemTravelService>().CancelTravel();
        registry.Get<IGameTimeService>().RestoreTimeFromSave(state);
        registry.Get<ISystemEncounterSaveService>().Restore(state.SystemEncounter);
        registry.Get<ISystemNpcSimulationSaveService>().Restore(state.SystemNpcSimulation);
        registry.Get<IPlayerShipSaveSyncService>().InitializeMovementFromSave(state);
        session.LoadSession(state);

        saves.Save(saveReason);
        registry.Get<IGameStateMachine>().Enter(new SystemState());
    }

    private static bool CanStartTutorialDebugSession() =>
        DeveloperModeGate.CanRunExplicitCommand(Application.isPlaying, Application.isEditor, DeveloperModeGate.IsEnabled) &&
        SceneManager.GetActiveScene().name != "LoadingScene";
}
