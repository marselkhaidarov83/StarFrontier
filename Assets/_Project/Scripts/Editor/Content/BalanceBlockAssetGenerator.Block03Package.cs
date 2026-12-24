using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

public static partial class BalanceBlockAssetGenerator
{
    const string Block03DryKey = "SF.Balance.Block03.Runtime.v1";

    static void ApplyBlock03Model(Operation operation, Book book, Dictionary<BaseConfig, Row[]> rows,
        IReadOnlyDictionary<string, EnemyConfig> enemies, Dictionary<string, string> protectedFiles,
        string source, string systemsSource, string head, string sourceHash, string systemsHash, Report report)
    {
        var sources = new Dictionary<string, string> { [source] = sourceHash, [systemsSource] = systemsHash };
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        var plans = new List<Plan>();
        if (operation == Operation.Block03_DryRun)
            EditorPrefs.DeleteKey(Block03DryKey);

        var compositions = book.Read(Block03ExactGroupsSheet)
            .GroupBy(row => row.Int("L галактики")).ToDictionary(tier => tier.Key,
                tier => tier.GroupBy(row => row.Int("Общий N")).OrderBy(size => size.Key)
                    .Select(size => size.ToDictionary(row => row.Int("L врага"), row => row.Int("Точное число")))
                    .ToArray());

        try
        {
            foreach (var pair in rows)
            {
                string operationInBook = pair.Value[0].Need("action").Split(';')[0];
                if (operationInBook == "KEEP_EXISTING")
                    continue;

                string path = AssetDatabase.GetAssetPath(pair.Key);
                targets.Add(path, protectedFiles[path]);
                targets.Add(path + ".meta", protectedFiles[path + ".meta"]);
                protectedFiles.Remove(path);
                protectedFiles.Remove(path + ".meta");

                string field = pair.Key is InvasionScheduleConfig ? "alliedSystemCountEntries" :
                    pair.Key is StationTypeConfig ? nameof(StationTypeConfig.Levels) : "levelEntries";
                var plan = new Plan
                {
                    Asset = pair.Key, Id = pair.Key.Id, Path = path, SO = new SerializedObject(pair.Key),
                    BindingFields = pair.Key is InvasionScheduleConfig
                        ? new[] { field, "minimumCaptureDelayTicks" }
                        : new[] { field },
                    PrepareBinding = (entry, output) =>
                    {
                        var property = Prop(entry.SO, field);
                        switch (entry.Asset)
                        {
                            case InvasionScheduleConfig:
                                PrepareBlock03Schedule(entry, property, pair.Value, output);
                                break;
                            case StationTypeConfig:
                                PrepareBlock03Health(entry, property, pair.Value, output);
                                break;
                            case EnemySpawnRuleConfig:
                                PrepareBlock03Garrison(entry, property, pair.Value, enemies, output);
                                break;
                            case EnemyInvasionGroupSpawnRuleConfig:
                                PrepareBlock03Groups(entry, property, pair.Value, compositions, enemies, output);
                                break;
                        }
                    }
                };
                plans.Add(plan);
                Prepare(plan, null, report);
            }

            foreach (var enemy in rows.Where(pair => pair.Key is EnemyInvasionGroupSpawnRuleConfig || pair.Key is EnemySpawnRuleConfig)
                .SelectMany(pair => pair.Value).Select(row => enemies[row.Need("EnemyConfigID")]).Distinct())
            {
                string path = AssetDatabase.GetAssetPath(enemy);
                LoadBalanceAsset<EnemyConfig>(path, enemy.Id);
                Capture(path, protectedFiles);
            }

            report.Held = rows.Keys.Count - plans.Count - 1;
            var geography = book.Read("04 Правила войны").Single(row => row.Need("ID") == "B03-01");
            if (geography.Need("Статус") != "Согласовано" ||
                !geography.Need("Правило").StartsWith("Первый сектор (5 систем) всегда безопасен;", StringComparison.Ordinal))
                throw new InvalidDataException(geography.Context + ": изменилось правило безопасности первого сектора.");
            var galaxy = (GalaxyConfig)ProductiveRuntimeTarget(3, protectedFiles);
            if (!galaxy.Sectors.Select(sector => sector.Order).OrderBy(order => order).SequenceEqual(Enumerable.Range(1, 10)))
                throw new InvalidDataException("Блок 03: ожидаются сектора 1–10.");
            foreach (var sector in galaxy.Sectors)
            {
                string path = AssetDatabase.GetAssetPath(sector);
                LoadBalanceAsset<SectorConfig>(path, sector.Id);
                Capture(path, targets);
                var plan = new Plan
                {
                    Asset = sector, Id = sector.Id, Path = path, SO = new SerializedObject(sector),
                    BindingFields = sector.Order == 1
                        ? new[] { "protectedFromFactionWar", "isEnemyAtStart" }
                        : new[] { "protectedFromFactionWar" },
                    PrepareBinding = (entry, output) =>
                    {
                        SetInt(entry, Prop(entry.SO, "protectedFromFactionWar"), sector.Order == 1 ? 1 : 0, output);
                        if (sector.Order == 1)
                            SetInt(entry, Prop(entry.SO, "isEnemyAtStart"), 0, output);
                    }
                };
                plans.Add(plan);
                Prepare(plan, null, report);
            }

            report.Updated = plans.Count(plan => plan.Changed);
            report.Same += plans.Count - report.Updated;
            report.Add("Баланс гарнизона: квота за 45 минут и интервал офлайн-пополнения сохраняются в конфиге.");
            report.Add("Блок 03: для секторов 2–10 в книге отсутствует начальный владелец, используются действующие значения.");
            string fingerprint = CreateFingerprintFromHashes(head, Fingerprint(new[] { sourceHash, systemsHash }),
                "Block03", targets, protectedFiles);
            ComparePackageSources(sources, head, report);
            CompareSnapshot(targets, report);
            CompareSnapshot(protectedFiles, report);
            if (report.Errors != 0)
                return;

            if (operation == Operation.Block03_DryRun)
            {
                EditorPrefs.SetString(Block03DryKey, fingerprint);
                return;
            }
            if (operation == Operation.Block03_Validate)
            {
                foreach (var plan in plans.Where(plan => plan.Changed))
                    report.Error("Игровой конфиг отличается от Excel: " + plan.Path);
                return;
            }
            if (!CanApply(report, EditorPrefs.GetString(Block03DryKey, ""), fingerprint) || report.Updated == 0)
                return;
            if (!EditorUtility.DisplayDialog("Применить блок 03",
                $"Обновить существующие игровые конфиги: {report.Updated}?", "Применить", "Отмена"))
            {
                report.Add("CANCELLED — Block03");
                return;
            }

            ComparePackageSources(sources, head, report);
            CompareSnapshot(targets, report);
            CompareSnapshot(protectedFiles, report);
            foreach (var plan in plans.Where(plan => EditorUtility.IsDirty(plan.Asset)))
                report.Error("Несохранённые изменения: " + plan.Path);
            if (report.Errors != 0)
                return;

            EditorPrefs.DeleteKey(Block03DryKey);
            string backup = Full("Library/StarFrontierBalanceReports/backup_Block03_" +
                DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            ApplyPlans(plans, targets, protectedFiles, backup, report, AssetDatabase.SaveAssetIfDirty);
        }
        finally
        {
            foreach (var plan in plans)
                plan.Dispose();
        }
    }

    static void PrepareBlock03Schedule(Plan plan, SerializedProperty entries, Row[] rows, Report report)
    {
        var schedule = rows.OrderBy(row => row.Int("Proposed_AlliedCount")).ToArray();
        SetInt(plan, Prop(plan.SO, "minimumCaptureDelayTicks"), schedule[0].Int("minimumCaptureDelayTicks"), report);
        Size(plan, entries, schedule.Length, report);
        for (int i = 0; i < schedule.Length; i++)
        {
            var entry = entries.GetArrayElementAtIndex(i);
            SetInt(plan, entry.FindPropertyRelative("galaxyLevel"), 1, report);
            SetInt(plan, entry.FindPropertyRelative("maxActiveInvasions"), schedule[i].Int("Proposed_MaxActive"), report);
            SetFloat(plan, entry.FindPropertyRelative("invasionPeriodSeconds"),
                i == 0 ? 1f : NonnegativeFloat(schedule[i], "Proposed_PeriodSeconds"), report);
        }
    }

    static void PrepareBlock03Health(Plan plan, SerializedProperty levels, Row[] rows, Report report)
    {
        var byLevel = rows.ToLookup(row => row.Int("stationLevel"));
        for (int i = 0; i < levels.arraySize; i++)
        {
            var entry = levels.GetArrayElementAtIndex(i);
            int level = entry.FindPropertyRelative(nameof(StationLevelEffectsSettings.Level)).intValue;
            var values = byLevel[level].OrderBy(row => row.Int("galaxyLevel")).ToArray();
            if (values.Length != 10)
                throw new InvalidDataException("Нет ряда прочности станции для уровня " + level + ": " + plan.Path);
            var health = entry.FindPropertyRelative("maxHealthByGalaxyLevel");
            Size(plan, health, values.Length, report);
            for (int galaxy = 0; galaxy < values.Length; galaxy++)
                SetInt(plan, health.GetArrayElementAtIndex(galaxy), values[galaxy].Int("Proposed_MaxHealth"), report);
        }
    }

    static void PrepareBlock03Garrison(Plan plan, SerializedProperty levels, Row[] rows,
        IReadOnlyDictionary<string, EnemyConfig> enemies, Report report)
    {
        foreach (var tier in rows.GroupBy(row => row.Int("galaxyLevel")))
        {
            var entry = Block03Level(levels, tier.Key);
            SetFloat(plan, entry.FindPropertyRelative("spawnIntervalSeconds"),
                NonnegativeFloat(tier.First(), "spawnIntervalSeconds"), report);
            SetFloat(plan, entry.FindPropertyRelative("offlineSpawnIntervalSeconds"),
                NonnegativeFloat(tier.First(), "Proposed_OfflineSec"), report);
            SetInt(plan, entry.FindPropertyRelative("spawnQuotaPer45Minutes"),
                tier.First().Int("Audit_Quota45min"), report);
            var members = entry.FindPropertyRelative("enemies");
            var ordered = tier.OrderByDescending(row => row.Int("enemyLevel")).ToArray();
            Size(plan, members, ordered.Length, report);
            for (int i = 0; i < ordered.Length; i++)
            {
                var row = ordered[i];
                SetBlock03Member(plan, members.GetArrayElementAtIndex(i), enemies[row.Need("EnemyConfigID")],
                    row.Int("initialMin"), row.Int("maxCount"), row.Int("weight"), report);
            }
        }
    }

    static void PrepareBlock03Groups(Plan plan, SerializedProperty levels, Row[] rows,
        Dictionary<int, Dictionary<int, int>[]> compositions, IReadOnlyDictionary<string, EnemyConfig> enemies, Report report)
    {
        foreach (var tier in rows.GroupBy(row => row.Int("galaxyLevel")))
        {
            var entry = Block03Level(levels, tier.Key);
            var groups = entry.FindPropertyRelative("enemyGroups");
            var variants = tier.GroupBy(row => row.Int("factionEnum")).OrderBy(faction => faction.Key)
                .SelectMany(faction => compositions[tier.Key].Select(size => (Faction: faction.Key,
                    Members: faction.OrderByDescending(row => row.Int("enemyLevel"))
                        .Select(row => (Enemy: enemies[row.Need("EnemyConfigID")], Count: size[row.Int("enemyLevel")]))
                        .Where(member => member.Count > 0).ToArray()))).ToArray();
            Size(plan, groups, variants.Length, report);
            for (int i = 0; i < variants.Length; i++)
            {
                var group = groups.GetArrayElementAtIndex(i);
                SetInt(plan, group.FindPropertyRelative("faction"), variants[i].Faction, report);
                SetInt(plan, group.FindPropertyRelative("weight"), 1, report);
                var members = group.FindPropertyRelative("enemies");
                Size(plan, members, variants[i].Members.Length, report);
                for (int j = 0; j < variants[i].Members.Length; j++)
                {
                    var member = variants[i].Members[j];
                    SetBlock03Member(plan, members.GetArrayElementAtIndex(j), member.Enemy,
                        member.Count, member.Count, 1, report);
                }
            }
        }
    }

    static SerializedProperty Block03Level(SerializedProperty levels, int galaxyLevel) =>
        Enumerable.Range(0, levels.arraySize).Select(levels.GetArrayElementAtIndex)
            .Single(entry => entry.FindPropertyRelative("galaxyLevel").intValue == galaxyLevel);

    static void SetBlock03Member(Plan plan, SerializedProperty member, EnemyConfig enemy, int min, int max,
        int weight, Report report)
    {
        SetRef(plan, member.FindPropertyRelative("enemyConfig"), enemy, report);
        SetInt(plan, member.FindPropertyRelative("minCount"), min, report);
        SetInt(plan, member.FindPropertyRelative("maxCount"), max, report);
        SetInt(plan, member.FindPropertyRelative("weight"), weight, report);
    }
}
