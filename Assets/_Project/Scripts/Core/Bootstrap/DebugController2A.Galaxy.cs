using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class DebugController2A
{
    [SerializeField, InspectorName("Исследование для отладки")]
    private ResearchUpgrade debugResearchUpgrade = ResearchUpgrade.TradeNewGoods;

    [ContextMenu("STAR FRONTIER/Galaxy/Уровень галактики +1")]
    private void DebugIncreaseGalaxyLevel() => DebugChangeGalaxyLevel(increase: true);

    [ContextMenu("STAR FRONTIER/Galaxy/Уровень галактики -1")]
    private void DebugDecreaseGalaxyLevel() => DebugChangeGalaxyLevel(increase: false);

    [ContextMenu("STAR FRONTIER/War/Освободить систему")]
    private void DebugLiberateOpenSystem() => DebugChangeOpenSystemControl(liberate: true);

    [ContextMenu("STAR FRONTIER/War/Потерять систему")]
    private void DebugLoseOpenSystem() => DebugChangeOpenSystemControl(liberate: false);

    private void DebugChangeOpenSystemControl(bool liberate)
    {
        if (!DeveloperModeGate.CanRunExplicitCommand(Application.isPlaying, Application.isEditor, DeveloperModeGate.IsEnabled))
            return;

        var registry = ServiceRegistry;
        if (registry == null || !registry.TryGet<IGameSessionService>(out var session) ||
            !registry.TryGet<IConfigService>(out var config) || !registry.TryGet<ISystemSecurityService>(out var security) ||
            !registry.TryGet<ISystemNpcRuntimeService>(out var npcs) || !registry.TryGet<ISystemNpcPopulationService>(out var population) ||
            !registry.TryGet<IEnemyFactionService>(out var factions) || !registry.TryGet<IInvasionService>(out var invasions) ||
            !registry.TryGet<SimpleEventBus>(out var events) || session.State?.Galaxy?.Sectors == null ||
            session.State.Galaxy.Systems == null)
        {
            AppLog.Warning(DebugLogChannel.DebugTools, "Смена контроля системы недоступна.");
            return;
        }

        var galaxy = session.State.Galaxy;
        var bootstrapper = Bootstrapper.Instance;
        int enemyLevel = bootstrapper.OverrideEnemyGalaxyLevel ? bootstrapper.DebugEnemyGalaxyLevel : galaxy.GalaxyLevel;
        var openSystems = config.GetAllSectors()
            .Where(s => s?.Systems != null && galaxy.Sectors.Any(r => r?.SectorId == s.Id && r.IsUnlocked))
            .OrderByDescending(s => s.Order)
            .SelectMany(s => s.Systems);

        foreach (var system in openSystems)
        {
            if (system == null) continue;
            var runtime = galaxy.Systems.Find(r => r?.SystemId == system.Id);
            if (runtime == null || !runtime.IsDiscovered || runtime.ProtectedFromFactionWar) continue;

            var invasion = invasions.GetActiveInvasions().FirstOrDefault(i => i?.TargetSystemId == system.Id);
            if (liberate)
            {
                if (runtime.SystemStatus != StarSystemStatus.Captured && invasion == null) continue;
                foreach (var enemy in npcs.GetAliveNpcsInSystem(system.Id).Where(n => n.IsEnemy).ToArray())
                    npcs.DespawnNpc(enemy.RuntimeNpcId);

                bool liberated = invasion?.IsActive() == true
                    ? invasions.ResolveInvasion(invasion.InvasionId, capturedByEnemy: false)
                    : runtime.SystemStatus == StarSystemStatus.Liberated || security.LiberateSystemByPlayer(system.Id);
                if (!liberated) return;
            }
            else
            {
                var player = session.State.Player;
                bool playerDockedHere = system.Id == player?.CurrentSystemId &&
                    !string.IsNullOrEmpty(player.CurrentStationId);
                if (runtime.SystemStatus == StarSystemStatus.Captured || playerDockedHere ||
                    StationLifecycleRules.HasRecoveryOperation(runtime.Station)) continue;

                var rule = system.Population?.EnemySpawnRules?.FirstOrDefault(r => r != null &&
                    r.GetEnemiesForGalaxyLevel(enemyLevel)?.Any(e => e != null && e.IsValid() && e.EnemyConfig != null) == true);
                if (rule == null) continue;

                if (invasion != null && !invasions.CancelInvasion(invasion.InvasionId)) return;
                foreach (var ally in npcs.GetAliveNpcsInSystem(system.Id).Where(n => n.IsAlly).ToArray())
                    npcs.DespawnNpc(ally.RuntimeNpcId);

                StationLifecycleRules.NormalizeSerializedPlaceholders(runtime);
                if (runtime.Station?.Level > 0) runtime.ApplyInfrastructureDamageFromWar(100, forceDestroyed: true);
                if (!security.CaptureSystem(system.Id)) return;
                factions.AddOwnedSystem(rule.Faction.ToString().ToLowerInvariant(), system.Id);
                if (!population.DebugSpawnEnemiesInSystem(system, 1))
                    AppLog.Warning(DebugLogChannel.DebugTools, "Не удалось запустить спавн врагов в системе " + system.Id);
            }

            events.PublishSafely(new SaveNeedEvent(liberate ? "debug_liberate_system" : "debug_lose_system"),
                e => AppLog.Warning(DebugLogChannel.DebugTools, "Ошибка запроса сохранения: " + e.Message));
            AppLog.Info(DebugLogChannel.DebugTools, (liberate ? "Система освобождена: " : "Система потеряна: ") + system.Id);
            return;
        }

        AppLog.Warning(DebugLogChannel.DebugTools, "Нет подходящей открытой системы для смены контроля.");
    }

    [ContextMenu("STAR FRONTIER/Research/Расширение рынка +1")]
    private void DebugIncreaseMarketResearch() => DebugChangeResearch(ResearchUpgrade.TradeNewGoods, 1);

    [ContextMenu("STAR FRONTIER/Research/Расширение рынка -1")]
    private void DebugDecreaseMarketResearch() => DebugChangeResearch(ResearchUpgrade.TradeNewGoods, -1);

    [ContextMenu("STAR FRONTIER/Research/Выбранное исследование +1")]
    private void DebugIncreaseSelectedResearch() => DebugChangeResearch(debugResearchUpgrade, 1);

    [ContextMenu("STAR FRONTIER/Research/Выбранное исследование -1")]
    private void DebugDecreaseSelectedResearch() => DebugChangeResearch(debugResearchUpgrade, -1);

    private void DebugChangeResearch(ResearchUpgrade upgrade, int delta)
    {
        if (!DeveloperModeGate.CanRunExplicitCommand(Application.isPlaying, Application.isEditor, DeveloperModeGate.IsEnabled))
        {
            AppLog.Warning(DebugLogChannel.DebugTools, "Запусти игру в редакторе или включи режим разработчика в сборке.");
            return;
        }

        var registry = ServiceRegistry;
        if (registry == null || !registry.TryGet<IResearchService>(out var research) || research is not ResearchService service)
        {
            AppLog.Warning(DebugLogChannel.DebugTools, "Сервис исследований недоступен.");
            return;
        }

        if (service.TryDebugChangeLevel(upgrade, delta, out string message))
            AppLog.Info(DebugLogChannel.DebugTools, message);
        else
            AppLog.Warning(DebugLogChannel.DebugTools, message);
    }

    private void DebugChangeGalaxyLevel(bool increase)
    {
        if (!DeveloperModeGate.CanRunExplicitCommand(Application.isPlaying, Application.isEditor, DeveloperModeGate.IsEnabled))
        {
            AppLog.Warning(DebugLogChannel.DebugTools, typeof(DebugController2A),
                "[GalaxyDebug] Rejected | Reason=PlayModeOrDeveloperModeRequired");
            return;
        }
        var registry = ServiceRegistry;
        if (registry == null || !registry.TryGet<IGameSessionService>(out var session) ||
            !registry.TryGet<IConfigService>(out var config) || !registry.TryGet<SimpleEventBus>(out var events))
        {
            AppLog.Warning(DebugLogChannel.DebugTools, typeof(DebugController2A),
                "[GalaxyDebug] Rejected | Reason=ServicesUnavailable");
            return;
        }
        var sectors = config.GetAllSectors();
        string reason;
        bool changed = increase
            ? GalaxyDebugCommands2A.TryIncreaseLevel(session, sectors, events, out reason)
            : GalaxyDebugCommands2A.TryDecreaseLevel(session, sectors, events, out reason);
        if (!changed)
            AppLog.Warning(DebugLogChannel.DebugTools, typeof(DebugController2A), "[GalaxyDebug] Rejected | Reason=" + reason);
    }
}

/// <summary>The real galaxy level is the number of unlocked runtime sectors, not an NPC level override.</summary>
public static class GalaxyDebugCommands2A
{
    public static bool TryDecreaseLevel(IGameSessionService session, IReadOnlyList<SectorConfig> configs,
        SimpleEventBus events, out string reason)
    {
        reason = "SessionUnavailable";
        var state = session?.State;
        var sectors = state?.Galaxy?.Sectors;
        if (sectors == null || configs == null || events == null) return false;
        int before = sectors.Count(x => x != null && x.IsUnlocked);
        if (before <= 1) { reason = "MinimumGalaxyLevel"; return false; }

        var last = configs.Where(config => config != null && !string.IsNullOrWhiteSpace(config.Id) &&
                sectors.Any(sector => sector?.SectorId == config.Id && sector.IsUnlocked))
            .OrderByDescending(config => config.Order).ThenByDescending(config => config.Id, System.StringComparer.Ordinal)
            .FirstOrDefault();
        if (last == null || last.Order <= 1) { reason = "NoSectorToLock"; return false; }
        if (last.Systems?.Any(system => system != null &&
                (system.Id == state.Player?.CurrentSystemId || system.Id == state.Galaxy.CurrentSystemId)) == true)
        {
            reason = "Сначала покинь сектор, который будет закрыт.";
            return false;
        }

        sectors.Find(sector => sector?.SectorId == last.Id && sector.IsUnlocked).IsUnlocked = false;
        events.PublishSafely(new SectorLockedEvent(last.Id),
            e => AppLog.Warning(DebugLogChannel.DebugTools, "[GalaxyDebug] Sector observer failed | " + e.Message));
        events.PublishSafely(new SaveNeedEvent("debug_galaxy_level_decreased"),
            e => AppLog.Warning(DebugLogChannel.DebugTools, "[GalaxyDebug] Save observer failed | " + e.Message));
        AppLog.Info(DebugLogChannel.DebugTools, "[GalaxyDebug] LEVEL_DECREASED | Before=" + before +
            " | After=" + state.Galaxy.GalaxyLevel + " | Sector=" + last.Id);
        reason = string.Empty;
        return true;
    }

    public static bool TryIncreaseLevel(IGameSessionService session, IReadOnlyList<SectorConfig> configs,
        SimpleEventBus events, out string reason)
    {
        reason = "SessionUnavailable";
        var sectors = session?.State?.Galaxy?.Sectors;
        if (sectors == null || configs == null || events == null) return false;
        int before = sectors.Count(x => x != null && x.IsUnlocked);
        if (before <= 0) { reason = "UnlockedSectorMissing"; return false; }
        if (before >= 10) { reason = "MaximumGalaxyLevel"; return false; }
        var next = configs.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Id))
            .OrderBy(x => x.Order).ThenBy(x => x.Id, System.StringComparer.Ordinal)
            .Select(x => sectors.FirstOrDefault(s => s != null && s.SectorId == x.Id && !s.IsUnlocked))
            .FirstOrDefault(x => x != null);
        if (next == null) { reason = "NoLockedSector"; return false; }
        next.IsUnlocked = true;
        events.PublishSafely(new SectorUnlockedEvent(next.SectorId),
            e => AppLog.Warning(DebugLogChannel.DebugTools, "[GalaxyDebug] Sector observer failed | " + e.Message));
        events.PublishSafely(new SaveNeedEvent("debug_galaxy_level_increased"),
            e => AppLog.Warning(DebugLogChannel.DebugTools, "[GalaxyDebug] Save observer failed | " + e.Message));
        AppLog.Info(DebugLogChannel.DebugTools, "[GalaxyDebug] LEVEL_INCREASED | Before=" + before +
            " | After=" + (before + 1) + " | Sector=" + next.SectorId);
        reason = string.Empty; return true;
    }
}
