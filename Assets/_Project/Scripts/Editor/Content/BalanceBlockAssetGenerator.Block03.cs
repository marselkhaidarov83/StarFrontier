using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

public static partial class BalanceBlockAssetGenerator
{
    const string Block03SourceCommit = "00ffeca93b3c39a9d64ccacfff5c8a2546d97558";
    const string InvasionGroupsSheet = "EnemyInvasionGroupSpawnRule";
    static readonly string[] WarFactions = { "ai", "ancients", "infected" };

    static void RunBlock03(Operation mode, Report report)
    {
        if (mode == Operation.Block03_DryRun)
            EditorPrefs.DeleteKey(Block03DryKey);
        try
        {
            PrepareBlock03(mode, report);
        }
        catch
        {
            if (mode != Operation.Block03_Validate)
                EditorPrefs.DeleteKey(Block03DryKey);
            throw;
        }
    }

    static void PrepareBlock03(Operation mode, Report report)
    {
        string source = FindSource("Block03", report);
        string systemsSource = FindSource("Block02", report);
        if (source == null || systemsSource == null)
            return;

        string head = Head(report);
        GitCheck("merge-base", "--is-ancestor", Block03SourceCommit, "HEAD");
        string sourceHash = Hash(source);
        string systemsHash = Hash(systemsSource);
        var snapshot = new Dictionary<string, string>(StringComparer.Ordinal);
        using var book = new Book(source);
        using var systemsBook = new Book(systemsSource);
        var registry = book.Read("09 Реестр Assets").ToDictionary(row => row.Need("assetPath"), StringComparer.Ordinal);
        var enemies = IndexBalanceConfigs<EnemyConfig>();
        var groups = new Dictionary<string, EnemyInvasionGroupSpawnRuleConfig>(StringComparer.Ordinal);
        var garrisons = new Dictionary<EnemyFaction2A, EnemySpawnRuleConfig>();
        var sourceRows = new Dictionary<BaseConfig, Row[]>();
        var groupBounds = new Dictionary<int, (int Min, int Max)>();
        var groupShares = new Dictionary<(int Tier, int EnemyTier), float>();
        InvasionSpawnRuleSetConfig invasionRules = null;
        var tables = new (string Name, string Type, int Rows, int Assets)[]
        {
            (InvasionGroupsSheet, nameof(EnemyInvasionGroupSpawnRuleConfig), 312, 4),
            (EnemyRulesSheet, nameof(EnemySpawnRuleConfig), 78, 3),
            (nameof(InvasionScheduleConfig), nameof(InvasionScheduleConfig), 47, 1),
            (nameof(StationTypeConfig), nameof(StationTypeConfig), 500, 5),
            (nameof(InvasionSpawnRuleSetConfig), nameof(InvasionSpawnRuleSetConfig), 1, 1)
        };
        var visited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            var rows = book.Read(table.Name);
            var byPath = rows.GroupBy(row => row.Need("assetPath")).ToArray();
            if (rows.Count != table.Rows || byPath.Length != table.Assets)
                throw new InvalidDataException("Block03 row or asset count differs: " + table.Name);

            foreach (var group in byPath)
            {
                string path = group.Key;
                CheckPath(path);
                var data = group.ToArray();
                if (!visited.Add(path) || !registry.TryGetValue(path, out var entry) ||
                    entry.Need("configType") != table.Type || entry.Int("dataRows") != data.Length ||
                    entry.Need("sourceCommit") != Block03SourceCommit)
                    throw new InvalidDataException("Block03 manifest differs: " + path);
                string id = entry.Need("id");
                string operation = entry.Need("operation");
                if (data.Any(row => row.Need("id") != id || row.Need("action").Split(';')[0] != operation))
                    throw new InvalidDataException("Block03 identity or operation differs: " + path);
                if ((table.Name == nameof(InvasionSpawnRuleSetConfig) && operation != "KEEP_EXISTING") ||
                    (table.Name != nameof(InvasionSpawnRuleSetConfig) &&
                        operation != "HOLD_RUNTIME" && !(table.Name == InvasionGroupsSheet && operation == "HOLD_BINDING_AUDIT")))
                    throw new InvalidDataException("Block03 live asset has an unsupported operation: " + operation);

                var asset = LoadBalanceAsset<BaseConfig>(path, id);
                if (asset.GetType().Name != table.Type)
                    throw new InvalidDataException("Incorrect Block03 asset type: " + path);
                ValidateRefs(asset, path, report);
                Capture(path, snapshot);
                sourceRows.Add(asset, data);

                switch (asset)
                {
                    case EnemyInvasionGroupSpawnRuleConfig groupRule:
                        CheckBlock03Group(data, enemies, groupBounds, groupShares);
                        groups.Add(id, groupRule);
                        break;
                    case EnemySpawnRuleConfig garrisonRule:
                        CheckBlock03Garrison(garrisonRule, data, enemies);
                        garrisons.Add(garrisonRule.Faction, garrisonRule);
                        break;
                    case InvasionScheduleConfig schedule:
                        CheckBlock03Schedule(schedule, data);
                        break;
                    case StationTypeConfig station:
                        CheckBlock03Station(station, data, report);
                        break;
                    case InvasionSpawnRuleSetConfig ruleSet:
                        invasionRules = ruleSet;
                        break;
                }

                if (operation == "KEEP_EXISTING")
                    report.Same++;
                else
                    report.Held++;
                report.Add($"{operation} {path} ({data.Length} строк)");
            }
        }

        if (registry.Count != 14 || visited.Count != registry.Count)
            throw new InvalidDataException("Block03 manifest must cover exactly 14 asset paths.");
        CheckBlock03GroupMatrix(book, groupBounds, groupShares);
        CheckBlock03WarBindings(systemsBook, snapshot, report, invasionRules, groups, garrisons);
        CompareSnapshot(snapshot, report);
        if (sourceHash != Hash(source) || systemsHash != Hash(systemsSource) ||
            head != GitCheck("rev-parse", "HEAD").Trim())
            report.Error("Исходные книги или HEAD изменились во время проверки блока 03.");
        report.Add("BLOCK03: 14 существующих ассетов проверены. Модель формируется в отдельном пакете.");
        report.Add("BLOCK03: проверены 45 составов групп, 47 строк расписания и 500 строк прочности станций.");
        if (report.Errors == 0)
            ProcessBlock03Package(mode, book, sourceRows, enemies, snapshot, source, systemsSource,
                head, sourceHash, systemsHash, report);
    }

    static EnemyConfig Block03Enemy(Row row, IReadOnlyDictionary<string, EnemyConfig> enemies)
    {
        int tier = ReadBalanceLevel(row, "galaxyLevel");
        int enemyTier = ReadBalanceLevel(row, "enemyLevel");
        string faction = row.Need("faction");
        if (!WarFactions.Contains(faction) || tier < 2 || enemyTier < Math.Max(1, tier - 2) || enemyTier > tier ||
            !enemies.TryGetValue(row.Need("EnemyConfigID"), out var enemy) || enemy.Level != enemyTier ||
            !string.Equals(enemy.LootSpecies.ToString(), faction, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(row.Context + ": invalid faction, enemy config or tier");
        return enemy;
    }

    static void CheckBlock03Group(Row[] data, IReadOnlyDictionary<string, EnemyConfig> enemies,
        Dictionary<int, (int Min, int Max)> bounds, Dictionary<(int, int), float> shares)
    {
        var keys = new HashSet<(int, string)>();
        foreach (var row in data)
        {
            var enemy = Block03Enemy(row, enemies);
            int tier = row.Int("galaxyLevel");
            var size = (Min: row.Int("Proposed_TotalMin"), Max: row.Int("Proposed_TotalMax"));
            float share = NonnegativeFloat(row, "Proposed_MixShare");
            if (!keys.Add((tier, enemy.Id)) || row.Int("factionEnum") != (int)enemy.LootSpecies ||
                size.Min < 1 || size.Max < size.Min || share <= 0f || share > 1f)
                throw new InvalidDataException(row.Context + ": invalid invasion group candidate");
            if (bounds.TryGetValue(tier, out var previousSize) && previousSize != size ||
                shares.TryGetValue((tier, enemy.Level), out var previousShare) && previousShare != share)
                throw new InvalidDataException(row.Context + ": model differs across factions or group assets");
            bounds[tier] = size;
            shares[(tier, enemy.Level)] = share;
        }

        foreach (int tier in Enumerable.Range(2, 9))
        foreach (string faction in WarFactions)
        {
            var tiers = data.Where(row => row.Int("galaxyLevel") == tier && row.Need("faction") == faction)
                .Select(row => row.Int("enemyLevel")).OrderBy(level => level);
            int first = Math.Max(1, tier - 2);
            if (!tiers.SequenceEqual(Enumerable.Range(first, tier - first + 1)))
                throw new InvalidDataException(data[0].Context + ": missing group faction or enemy tier");
        }
    }

    static void CheckBlock03Garrison(EnemySpawnRuleConfig rule, Row[] data, IReadOnlyDictionary<string, EnemyConfig> enemies)
    {
        var keys = new HashSet<(int, string)>();
        foreach (var row in data)
        {
            var enemy = Block03Enemy(row, enemies);
            int min = row.Int("initialMin");
            int max = row.Int("maxCount");
            if (enemy.LootSpecies != rule.Faction || !keys.Add((row.Int("galaxyLevel"), enemy.Id)) ||
                min < 0 || max < 1 || max < min || row.Int("weight") < 1 ||
                NonnegativeFloat(row, "spawnIntervalSeconds") <= 0f)
                throw new InvalidDataException(row.Context + ": invalid garrison candidate");
        }
        foreach (var rows in data.GroupBy(row => row.Int("galaxyLevel")))
        {
            int first = Math.Max(1, rows.Key - 2);
            if (!rows.Select(row => row.Int("enemyLevel")).OrderBy(level => level)
                    .SequenceEqual(Enumerable.Range(first, rows.Key - first + 1)) ||
                rows.Select(row => NonnegativeFloat(row, "spawnIntervalSeconds")).Distinct().Count() != 1)
                throw new InvalidDataException(rows.First().Context + ": inconsistent shared garrison source");
        }
    }

    static void CheckBlock03Schedule(InvasionScheduleConfig schedule, Row[] rows)
    {
        var byCount = rows.ToDictionary(row => row.Int("Proposed_AlliedCount"));
        float previousPeriod = float.PositiveInfinity;
        for (int count = 0; count <= 46; count++)
        {
            var row = byCount[count];
            if (row.Int("Proposed_MaxActive") != (count + 7) / 8 ||
                row.Int("minimumCaptureDelayTicks") != schedule.MinimumCaptureDelayTicks)
                throw new InvalidDataException(row.Context + ": invalid invasion cap or capture delay");
            if (count == 0)
            {
                if (row.Get("Proposed_PeriodSeconds") != "")
                    throw new InvalidDataException(row.Context + ": expected disabled invasions for 0 systems");
                continue;
            }

            float period = NonnegativeFloat(row, "Proposed_PeriodSeconds");
            if (period <= 0f || period >= previousPeriod)
                throw new InvalidDataException(row.Context + ": invasion period must be positive and decrease");
            previousPeriod = period;
        }
    }

    static void CheckBlock03Station(StationTypeConfig station, Row[] rows, Report report)
    {
        string stationName = station.StationType switch
        {
            StationType.Trade => "Торговая",
            StationType.RangerBase => "Рейнджерская",
            StationType.Military => "Военная",
            StationType.Science => "Научная",
            StationType.Medical => "Медицинская",
            _ => throw new InvalidDataException("Unknown station type: " + station.Id)
        };
        var keys = new HashSet<(int, int)>();
        var liveDifferences = new HashSet<int>();
        foreach (var row in rows)
        {
            int galaxy = ReadBalanceLevel(row, "galaxyLevel");
            int level = ReadBalanceLevel(row, "stationLevel");
            int current = row.Int("Current_MaxHealth");
            int proposed = row.Int("Proposed_MaxHealth");
            int repair = row.Int("HealthPerTick_KEEP");
            var live = station.GetLevel(level);
            if (row.Need("stationType") != stationName || !keys.Add((galaxy, level)) || live == null ||
                current < 1 || proposed < 1 ||
                (galaxy == 1 && current != proposed) || repair < 0 ||
                row.Need("Availability") != (level <= galaxy ? "AVAILABLE" : "THEORETICAL"))
                throw new InvalidDataException(row.Context + ": invalid station health candidate");
            if (live.EffectiveMaxHealth != current || live.HealthPerTick != repair)
                liveDifferences.Add(level);
        }
        if (liveDifferences.Count > 0)
            report.Add($"HOLD {station.Id}: действующие HP или саморемонт отличаются от базы Excel на уровнях " +
                string.Join(", ", liveDifferences.OrderBy(level => level)) + ". Значения сохранены.");
    }

    static void CheckBlock03GroupMatrix(Book book, Dictionary<int, (int Min, int Max)> bounds,
        Dictionary<(int, int), float> shares)
    {
        var matrix = book.Read("03 Состав групп")
            .GroupBy(row => (Tier: ReadBalanceLevel(row, "L галактики"), Size: row.Int("Общий N")))
            .ToDictionary(group => group.Key, group => group.ToDictionary(row => ReadBalanceLevel(row, "L врага")));
        if (matrix.Count != 45)
            throw new InvalidDataException("Block03 matrix must contain 45 group sizes.");
        foreach (var tier in bounds)
        {
            int first = Math.Max(1, tier.Key - 2);
            var levels = Enumerable.Range(first, tier.Key - first + 1).ToArray();
            for (int size = tier.Value.Min; size <= tier.Value.Max; size++)
            {
                var rows = matrix[(tier.Key, size)];
                var parts = levels.Select(level => (Level: level, Units: shares[(tier.Key, level)] * size)).ToArray();
                int remaining = size - parts.Sum(part => (int)Math.Floor(part.Units));
                if (rows.Count != parts.Length || remaining < 0 || remaining > parts.Length ||
                    rows.Values.Sum(row => row.Int("Точное число")) != size)
                    throw new InvalidDataException($"Invalid Block03 group sum: L{tier.Key}, N={size}");
                var order = parts.OrderByDescending(part => part.Units - Math.Floor(part.Units))
                    .ThenBy(part => part.Level).ToArray();
                for (int i = 0; i < order.Length; i++)
                {
                    var part = order[i];
                    var row = rows[part.Level];
                    if (Math.Abs(NonnegativeFloat(row, "Доля") - shares[(tier.Key, part.Level)]) > 0.00001f ||
                        row.Int("Точное число") != (int)Math.Floor(part.Units) + (i < remaining ? 1 : 0))
                        throw new InvalidDataException(row.Context + ": invalid largest-remainder allocation");
                }
            }
        }
    }

    static void CheckBlock03WarBindings(Book book, Dictionary<string, string> snapshot, Report report,
        InvasionSpawnRuleSetConfig ruleSet, IReadOnlyDictionary<string, EnemyInvasionGroupSpawnRuleConfig> groups,
        IReadOnlyDictionary<EnemyFaction2A, EnemySpawnRuleConfig> garrisons)
    {
        var expected = new HashSet<EnemyInvasionGroupSpawnRuleConfig>(
            WarFactions.Select(faction => groups[$"enemy_group_spawn_{faction}_01"]));
        if (ruleSet?.Entries == null || ruleSet.Entries.Length != 3 ||
            ruleSet.Entries.Any(entry => entry == null || !entry.IsValid() || entry.Weight != 1) ||
            !expected.SetEquals(ruleSet.Entries.Select(entry => entry.EnemyGroupSpawnRule)))
            throw new InvalidDataException("The live invasion rule set must retain its three faction bindings with weight 1.");

        var systems = CheckSystemBindings(book, snapshot, report);
        if (systems.Count(entry => entry.Sector == 1) != 5)
            throw new InvalidDataException("Sector 1 must contain exactly five protected systems.");
        var expectedGarrisons = new HashSet<EnemySpawnRuleConfig>(garrisons.Values);
        foreach (var entry in systems)
        {
            var population = entry.System.Population;
            if (entry.Sector != 1 &&
                (entry.System.InvasionSpawnRuleSet != ruleSet || population.EnemySpawnRules.Length != 3 ||
                    !expectedGarrisons.SetEquals(population.EnemySpawnRules)))
                throw new InvalidDataException("War bindings differ from the live faction set: " + entry.System.Id);
            string path = AssetDatabase.GetAssetPath(population);
            if (EditorUtility.IsDirty(population))
                throw new InvalidOperationException("Unsaved system population: " + path);
            if (!snapshot.ContainsKey(path))
                Capture(path, snapshot);
        }
    }
}
