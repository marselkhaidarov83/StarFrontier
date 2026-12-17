using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static partial class BalanceBlockAssetGenerator
{
    const string Block03DryKey = "SF.Balance.Block03.v100.Package";
    const string Block03PackageId = "block03_war_balance_01";
    const string Block03PackagePath = Root + "Combat/" + Block03PackageId + ".asset";

    static void ProcessBlock03Package(Operation operation, Book book, Dictionary<BaseConfig, Row[]> rows,
        IReadOnlyDictionary<string, EnemyConfig> enemies, Dictionary<string, string> snapshot,
        string source, string systemsSource, string head, string sourceHash, string systemsHash, Report report)
    {
        var draft = ScriptableObject.CreateInstance<Block03WarBalanceConfig>();
        try
        {
            PrepareBlock03Draft(draft, book, rows, enemies, sourceHash, systemsHash);
            foreach (var enemy in draft.InvasionGroups.SelectMany(group => group.Rows).Select(row => row.Enemy).Distinct())
            {
                string path = AssetDatabase.GetAssetPath(enemy);
                LoadBalanceAsset<EnemyConfig>(path, enemy.Id);
                Capture(path, snapshot);
            }

            ManageGeneratedPackage(draft, "Block03", Block03PackagePath, Block03DryKey,
                operation == Operation.Block03_DryRun, operation == Operation.Block03_Validate, head,
                new Dictionary<string, string>(StringComparer.Ordinal) { [source] = sourceHash, [systemsSource] = systemsHash },
                snapshot, report);
        }
        finally
        {
            if (draft != null && !EditorUtility.IsPersistent(draft))
                UnityEngine.Object.DestroyImmediate(draft);
        }
    }

    static void PrepareBlock03Draft(Block03WarBalanceConfig draft, Book book, Dictionary<BaseConfig, Row[]> rows,
        IReadOnlyDictionary<string, EnemyConfig> enemies, string sourceHash, string systemsHash)
    {
        draft.name = Block03PackageId;
        using (var serialized = new SerializedObject(draft))
        {
            Prop(serialized, "id").stringValue = Block03PackageId;
            Prop(serialized, "displayName").stringValue = "Блок 03 — баланс войны";
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        draft.SourceHash = sourceHash;
        draft.SystemBindingsHash = systemsHash;
        draft.ScheduleTarget = rows.Keys.OfType<InvasionScheduleConfig>().Single();
        draft.InvasionRuleSet = rows.Keys.OfType<InvasionSpawnRuleSetConfig>().Single();
        draft.MinimumCaptureDelayTicks = rows[draft.ScheduleTarget][0].Int("minimumCaptureDelayTicks");
        draft.Schedule = rows[draft.ScheduleTarget].OrderBy(row => row.Int("Proposed_AlliedCount"))
            .Select(row => new Block03WarBalanceConfig.ScheduleRow
            {
                OpenAlliedSystems = row.Int("Proposed_AlliedCount"),
                PeriodSeconds = row.Get("Proposed_PeriodSeconds") == "" ? 0 : Block03Number(row, "Proposed_PeriodSeconds"),
                MaxActiveInvasions = row.Int("Proposed_MaxActive")
            }).ToArray();
        draft.InvasionGroups = rows.Keys.OfType<EnemyInvasionGroupSpawnRuleConfig>()
            .OrderBy(asset => asset.Id, StringComparer.Ordinal).Select(asset => new Block03WarBalanceConfig.InvasionGroupProfile
            {
                Target = asset,
                Rows = rows[asset].Select(row => new Block03WarBalanceConfig.InvasionGroupRow
                {
                    GalaxyLevel = row.Int("galaxyLevel"),
                    Enemy = enemies[row.Need("EnemyConfigID")],
                    TotalMin = row.Int("Proposed_TotalMin"),
                    TotalMax = row.Int("Proposed_TotalMax"),
                    MixShare = Block03Number(row, "Proposed_MixShare")
                }).ToArray()
            }).ToArray();
        draft.GroupSizes = book.Read("03 Состав групп")
            .GroupBy(row => (Tier: row.Int("L галактики"), Size: row.Int("Общий N")))
            .OrderBy(group => group.Key.Tier).ThenBy(group => group.Key.Size)
            .Select(group => new Block03WarBalanceConfig.GroupComposition
            {
                GalaxyLevel = group.Key.Tier,
                GroupSize = group.Key.Size,
                Members = group.OrderBy(row => row.Int("L врага")).Select(row => new Block03WarBalanceConfig.GroupMemberCount
                {
                    EnemyLevel = row.Int("L врага"),
                    Count = row.Int("Точное число")
                }).ToArray()
            }).ToArray();
        draft.Garrisons = rows.Keys.OfType<EnemySpawnRuleConfig>()
            .OrderBy(asset => asset.Faction).Select(asset => new Block03WarBalanceConfig.GarrisonProfile
            {
                Target = asset,
                Rows = rows[asset].Select(row => new Block03WarBalanceConfig.GarrisonRow
                {
                    GalaxyLevel = row.Int("galaxyLevel"),
                    Enemy = enemies[row.Need("EnemyConfigID")],
                    InitialMin = row.Int("initialMin"),
                    MaxCount = row.Int("maxCount"),
                    Weight = row.Int("weight"),
                    SpawnIntervalSeconds = Block03Number(row, "spawnIntervalSeconds"),
                    QuotaPer45Minutes = row.Int("Audit_Quota45min"),
                    OfflineIntervalSeconds = Block03Number(row, "Proposed_OfflineSec")
                }).ToArray()
            }).ToArray();
        draft.Stations = rows.Keys.OfType<StationTypeConfig>()
            .OrderBy(asset => asset.StationType).Select(asset => new Block03WarBalanceConfig.StationProfile
            {
                Target = asset,
                Health = rows[asset].Select(row => new Block03WarBalanceConfig.StationHealthRow
                {
                    GalaxyLevel = row.Int("galaxyLevel"),
                    StationLevel = row.Int("stationLevel"),
                    MaxHealth = row.Int("Proposed_MaxHealth"),
                    ExistingHealthPerTick = row.Int("HealthPerTick_KEEP"),
                    Available = row.Need("Availability") == "AVAILABLE"
                }).ToArray()
            }).ToArray();
    }

    static double Block03Number(Row row, string field)
    {
        if (!double.TryParse(row.Need(field), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
            !double.IsFinite(value) || value < 0)
            throw new InvalidDataException(row.Context + ": invalid " + field);
        return value;
    }

}
