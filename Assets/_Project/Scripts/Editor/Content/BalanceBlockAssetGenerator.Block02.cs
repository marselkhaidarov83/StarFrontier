using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

public static partial class BalanceBlockAssetGenerator
{
    const string Block02DryKey = "SF.Balance.Block02.v100.DryRun";
    const string Block02SourceCommit = "00ffeca93b3c39a9d64ccacfff5c8a2546d97558";
    const string SystemWithoutStation = "s10_system_void_heart_02";
    const string AllyRulesSheet = nameof(AllySpawnRuleConfig);
    const string EnemyRulesSheet = nameof(EnemySpawnRuleConfig);
    const string BehaviorSheet = nameof(NpcBehaviourScenarioConfig);
    const string PopulationSheet = nameof(PopulationConfig);
    const string RouteSheet = nameof(RouteConfig);
    static readonly Regex BehaviorWeights = new Regex(@"^\{(?:""[0-9]+"":[0-9]+(?:,""[0-9]+"":[0-9]+)*)?\}$");

    static void RunBlock02(Operation operation, Report report)
    {
        string file = FindSource("Block02", report);
        string keep = FindSource("Block00", report);
        if (file == null || keep == null)
        {
            if (operation != Operation.Block02_Validate)
                EditorPrefs.DeleteKey(Block02DryKey);
            return;
        }

        var plans = new List<Plan>();
        var protectedFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        var snapshot = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            string input = Hash(file);
            string manifest = Hash(keep);
            string head = Head(report);
            GitCheck("merge-base", "--is-ancestor", Block02SourceCommit, "HEAD");
            var protectedReport = new Report();
            Block00(keep, protectedReport, protectedFiles);
            report.Errors += protectedReport.Errors;
            report.Lines.AddRange(protectedReport.Lines);
            report.Add($"Block00 validated={protectedReport.Same}, errors={protectedReport.Errors}");

            using (var book = new Book(file))
                BuildBlock02(book, plans, protectedFiles, snapshot, report);
            CheckBlock02Sources(file, input, keep, manifest);

            var toCreate = plans.Where(plan => plan.Create).Select(plan => plan.Path).ToArray();
            string FingerprintForBlock02() => Fingerprint(new[]
            {
                CreateFingerprintFromHashes(head, input, manifest, snapshot, protectedFiles)
            }.Concat(toCreate.OrderBy(path => path, StringComparer.Ordinal)));

            if (operation == Operation.Block02_DryRun)
            {
                EditorPrefs.SetString(Block02DryKey, report.Errors == 0 ? FingerprintForBlock02() : "");
                return;
            }

            if (operation == Operation.Block02_Validate)
            {
                foreach (var plan in plans.Where(plan => plan.Changed))
                    report.Error((plan.Create ? "Missing Block02 asset: " : "Block02 differs from workbook: ") + plan.Path);
                CompareSnapshot(snapshot, report);
                CompareSnapshot(protectedFiles, report);
                return;
            }

            if (!CanApply(report, EditorPrefs.GetString(Block02DryKey, ""), FingerprintForBlock02()))
                return;
            if (!EditorUtility.DisplayDialog("Применить блок 02",
                $"Создать ассетов: {report.Created}. Обновить конфигов: {report.Updated}. " +
                $"Обновить файлов привязок станций: {report.BindingUpdates}.\n\n" +
                "Книга содержит кандидатные значения. Применить их для проверки в Unity?",
                "Применить", "Отмена"))
            {
                report.Add("CANCELLED — Block02");
                return;
            }

            CheckBlock02Sources(file, input, keep, manifest);
            if (head != GitCheck("rev-parse", "HEAD").Trim())
                throw new InvalidOperationException("HEAD changed; run Block02 preview again.");
            CompareSnapshot(snapshot, report);
            CompareSnapshot(protectedFiles, report);
            foreach (string path in toCreate)
                EnsureNewAssetPath(path);
            if (report.Errors != 0)
                return;

            EditorPrefs.DeleteKey(Block02DryKey);
            string backup = Full("Library/StarFrontierBalanceReports/backup_Block02_" +
                DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            ApplyPlans(plans, snapshot, protectedFiles, backup, report, AssetDatabase.SaveAssetIfDirty);
        }
        catch (Exception exception)
        {
            report.Error(exception.ToString());
            if (operation != Operation.Block02_Validate)
                EditorPrefs.DeleteKey(Block02DryKey);
        }
        finally
        {
            foreach (var plan in plans)
                plan.Dispose();
        }
    }

    static void CheckBlock02Sources(string file, string input, string keep, string manifest)
    {
        if (Hash(file) != input || Hash(keep) != manifest)
            throw new IOException("Block02 source changed; run the preview again.");
    }

    static void EnsureNewAssetPath(string path)
    {
        if (!AssetDatabase.IsValidFolder(Path.GetDirectoryName(path)?.Replace('\\', '/')) ||
            File.Exists(Full(path)) || File.Exists(Full(path + ".meta")) ||
            !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets)))
            throw new InvalidOperationException("Invalid or occupied new asset path: " + path);
    }

    static void BuildBlock02(Book book, List<Plan> plans, Dictionary<string, string> protectedFiles,
        Dictionary<string, string> snapshot, Report report)
    {
        var registry = book.Read("11 Реестр Assets").ToDictionary(row => row.Need("assetPath"), StringComparer.Ordinal);
        if (registry.Count != 397)
            throw new InvalidDataException("Block02 manifest must contain 397 asset paths.");

        var allies = IndexBalanceConfigs<AllyConfig>();
        var enemies = IndexBalanceConfigs<EnemyConfig>();
        var allyRules = IndexBalanceConfigs<AllySpawnRuleConfig>();
        var stationRules = new Dictionary<(string Profile, int Level), AllySpawnRuleConfig>();
        var usedPaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (string sheet in new[] { AllyRulesSheet, BehaviorSheet, PopulationSheet, EnemyRulesSheet, RouteSheet })
        {
            foreach (var group in book.Read(sheet).GroupBy(row => row.Need("assetPath")))
            {
                var rows = group.ToArray();
                string path = group.Key;
                string id = rows[0].Need("id");
                CheckPath(path);
                if (!usedPaths.Add(path) || !registry.TryGetValue(path, out var entry) ||
                    entry.Need("configType") != sheet || entry.Need("id") != id ||
                    entry.Need("sourceCommit") != Block02SourceCommit || entry.Int("dataRows") != rows.Length ||
                    rows.Any(row => row.Need("id") != id))
                    throw new InvalidDataException("Block02 data do not match the manifest: " + path);

                switch (sheet)
                {
                    case AllyRulesSheet:
                        BuildAllyRule(path, id, entry, rows, allies, allyRules, stationRules, plans, snapshot, report);
                        break;
                    case BehaviorSheet:
                        BuildBehavior(path, id, rows.Single(), plans, snapshot, report);
                        break;
                    case PopulationSheet:
                        BuildPopulation(path, id, rows, stationRules, plans, snapshot, report);
                        break;
                    case EnemyRulesSheet:
                        BuildNormalEnemyRule(path, id, rows, enemies, plans, report);
                        break;
                    case RouteSheet:
                        BuildRouteFuel(path, id, entry, rows.Single(), plans, snapshot, report);
                        break;
                }
            }
        }

        if (usedPaths.Count != registry.Count)
            throw new InvalidDataException("Block02 manifest contains paths without source rows.");
        CheckSystemBindings(book, snapshot, report);
        var galaxy = (GalaxyConfig)ProductiveRuntimeTarget(2, snapshot);
        string galaxyPath = AssetDatabase.GetAssetPath(galaxy);
        snapshot.Remove(galaxyPath);
        snapshot.Remove(galaxyPath + ".meta");
        protectedFiles.Remove(galaxyPath);
        protectedFiles.Remove(galaxyPath + ".meta");
        var modeledParameters = book.Read(ModeledParametersSheet);
        const string modelField = nameof(GalaxyConfig.PopulationModelParameters);
        AddBlock02Plan(plans, galaxy, galaxyPath, galaxy.Id, false, new[] { modelField },
            (plan, output) => WriteModeledParameters(plan, modelField, modeledParameters, 607, output), report);
        foreach (var plan in plans)
        {
            if (plan.Changed && protectedFiles.ContainsKey(plan.Path))
                throw new InvalidOperationException("Block00 protects " + plan.Path);
            if (!plan.Create)
                Capture(plan.Path, snapshot);
        }

        report.Add($"BLOCK02: {report.Created} новых правил, {report.Updated} обновлений, " +
            $"{report.BindingUpdates} файлов привязок станций. Отложено {report.Held} ассетов.");
        int routeFuelChanges = plans.Count(plan => plan.Asset is RouteConfig && plan.Changed);
        report.Add($"BLOCK02: маршрутов с изменением расхода топлива: {routeFuelChanges}.");
        report.Add("Блок 02: обычный спавн записывается в normalLevelEntries каждой фракции. Гарнизон блока 03 использует levelEntries.");
    }

    static void BuildRouteFuel(string path, string id, Row entry, Row row, List<Plan> plans,
        Dictionary<string, string> snapshot, Report report)
    {
        var route = LoadBalanceAsset<RouteConfig>(path, id);
        string operation = entry.Need("operation");
        string action = row.Need("action").Split(';')[0].Trim();
        if (operation != action)
            throw new InvalidDataException(row.Context + ": операция маршрута отличается от реестра.");
        if (operation == "HOLD_B08")
        {
            Capture(path, snapshot);
            report.Held++;
            return;
        }
        if (operation != "UPDATE_FUEL")
            throw new InvalidDataException(row.Context + ": неизвестная операция маршрута.");
        if (route.FromSystem == null || route.ToSystem == null ||
            route.FromSystem.Id != row.Need("FromSystemID") || route.ToSystem.Id != row.Need("ToSystemID") ||
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(route.FromSystem)) != row.Need("FromGUID") ||
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(route.ToSystem)) != row.Need("ToGUID"))
            throw new InvalidDataException(row.Context + ": конечные системы маршрута отличаются от книги.");

        var levels = Enumerable.Range(1, RouteConfig.MaxDevelopmentLevel)
            .Select(level => row.Int($"Fuel_D{level}")).ToArray();
        if (levels.Any(cost => cost < 1))
            throw new InvalidDataException(row.Context + ": расход топлива должен быть положительным.");

        const string field = "fuelByDevelopmentLevel";
        AddBlock02Plan(plans, route, path, id, false, new[] { field }, (plan, result) =>
        {
            using var costs = Prop(plan.SO, field);
            Size(plan, costs, levels.Length, result);
            for (int i = 0; i < levels.Length; i++)
                SetInt(plan, costs.GetArrayElementAtIndex(i), levels[i], result);
        }, report);
    }

    static Dictionary<string, T> IndexBalanceConfigs<T>() where T : BaseConfig =>
        AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { Root.TrimEnd('/') })
            .Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(asset => asset != null && !string.IsNullOrWhiteSpace(asset.Id))
            .ToDictionary(asset => asset.Id, StringComparer.Ordinal);

    static T LoadBalanceAsset<T>(string path, string id) where T : BaseConfig
    {
        var asset = AssetDatabase.LoadMainAssetAtPath(path) as T;
        if (asset == null || asset.Id != id || EditorUtility.IsDirty(asset))
            throw new InvalidOperationException("Missing, renamed or unsaved " + typeof(T).Name + ": " + path);
        string guid = AssetDatabase.AssetPathToGUID(path);
        if (string.IsNullOrEmpty(guid) || AssetDatabase.GUIDToAssetPath(guid) != path || !File.Exists(Full(path + ".meta")))
            throw new InvalidOperationException("Invalid asset GUID: " + path);
        return asset;
    }

    static void AddBlock02Plan(List<Plan> plans, BaseConfig asset, string path, string id, bool create,
        string[] fields, Action<Plan, Report> prepare, Report report)
    {
        var plan = new Plan
        {
            Asset = asset, Path = path, Id = id, Create = create,
            Type = asset.GetType().Name, SO = new SerializedObject(asset),
            BindingFields = fields, PrepareBinding = prepare
        };
        plans.Add(plan);
        if (create)
        {
            plan.SO.FindProperty("id").stringValue = id;
            plan.SO.FindProperty("displayName").stringValue = id;
        }
        prepare(plan, report);
        if (create)
        {
            plan.Changed = true;
            report.Created++;
            report.Add("CREATE " + path);
        }
        else if (!plan.Changed)
            report.Same++;
        else if (asset is PopulationConfig)
            report.BindingUpdates++;
        else
            report.Updated++;
    }

    static int ReadBalanceLevel(Row row, string field)
    {
        int level = row.Int(field);
        if (level < 1 || level > 10)
            throw new InvalidDataException(row.Context + ": invalid level " + field);
        return level;
    }

    static float NonnegativeFloat(Row row, string field)
    {
        if (!float.TryParse(row.Need(field), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
            !float.IsFinite(value) || value < 0f)
            throw new InvalidDataException(row.Context + ": invalid " + field);
        return value;
    }

    static void SetFloat(Plan plan, SerializedProperty property, float value, Report report)
    {
        if (property.propertyType != SerializedPropertyType.Float)
            throw new InvalidDataException("Expected float: " + property.propertyPath);
        if (property.floatValue == value)
            return;
        report.Add($"UPDATE {plan.Path} {property.propertyPath}: {property.floatValue} -> {value}");
        property.floatValue = value;
        plan.Changed = true;
    }

    static void BuildAllyRule(string path, string id, Row entry, Row[] rows, Dictionary<string, AllyConfig> allies,
        Dictionary<string, AllySpawnRuleConfig> allyRules,
        Dictionary<(string Profile, int Level), AllySpawnRuleConfig> stationRules, List<Plan> plans,
        Dictionary<string, string> snapshot, Report report)
    {
        var levels = rows.GroupBy(row => ReadBalanceLevel(row, "galaxyLevel")).OrderBy(group => group.Key).ToArray();
        if (levels.Length != 10)
            throw new InvalidDataException("Ally rule must cover galaxy levels 1–10: " + path);
        bool station = rows[0].Need("sourceType") == "station";
        string profile = rows[0].Need("profile");
        int stationLevel = station ? ReadBalanceLevel(rows[0], "stationLevel") : 0;
        bool proposed = entry.Need("operation") == "CREATE_PROPOSED";
        if (rows.Any(row => row.Need("sourceType") != (station ? "station" : "planet") ||
            row.Need("profile") != profile || row.Get("stationLevel") != rows[0].Get("stationLevel")) ||
            (proposed && !station))
            throw new InvalidDataException("Inconsistent ally source: " + path);

        foreach (var level in levels)
        {
            string expectedAction = station ? (proposed ? "CREATE_PROPOSED" : "UPDATE") :
                level.Key == 1 ? "KEEP_L1" : "CANDIDATE";
            if (level.Any(row => row.Need("action") != expectedAction) ||
                level.Select(row => row.Need("AllyConfigID")).Distinct().Count() != level.Count() ||
                level.Select(row => NonnegativeFloat(row, "spawnIntervalSeconds")).Distinct().Count() != 1 ||
                level.Select(row => NonnegativeFloat(row, "offlineIntervalHours")).Distinct().Count() != 1)
                throw new InvalidDataException("Invalid ally source at galaxy level " + level.Key + ": " + path);
            foreach (var row in level)
            {
                int min = row.Int("initialMin");
                int max = row.Int("maxCount");
                if (min < 0 || max < 1 || max < min || !allies.ContainsKey(row.Need("AllyConfigID")))
                    throw new InvalidDataException(row.Context + ": invalid limits or unknown ally ID");
                var ally = allies[row.Need("AllyConfigID")];
                string allyPath = AssetDatabase.GetAssetPath(ally);
                if (!snapshot.ContainsKey(allyPath))
                {
                    LoadBalanceAsset<AllyConfig>(allyPath, ally.Id);
                    Capture(allyPath, snapshot);
                }
            }
        }

        bool create = proposed && !File.Exists(Full(path));
        if (create && allyRules.ContainsKey(id))
            throw new InvalidOperationException("Ally rule ID already belongs to another path: " + id);
        if (create)
            EnsureNewAssetPath(path);
        var asset = create ? ScriptableObject.CreateInstance<AllySpawnRuleConfig>() :
            LoadBalanceAsset<AllySpawnRuleConfig>(path, id);
        if (create)
            asset.name = id;
        uint? preservedL1 = null;
        AddBlock02Plan(plans, asset, path, id, create, new[] { "levelEntries" }, (plan, result) =>
        {
            using var entries = Prop(plan.SO, "levelEntries");
            if (!station)
            {
                if (entries.arraySize == 0)
                    throw new InvalidDataException("Cannot preserve the existing galaxy L1 rule: " + path);
                using var first = entries.GetArrayElementAtIndex(0);
                if (ReadInt(first.FindPropertyRelative("galaxyLevel")) != 1 ||
                    (preservedL1.HasValue && preservedL1.Value != first.contentHash))
                    throw new InvalidDataException("Preserved galaxy L1 rule differs: " + path);
                preservedL1 = first.contentHash;
            }
            Size(plan, entries, 10, result);
            foreach (var level in levels)
            {
                if (!station && level.Key == 1)
                    continue;
                using var item = entries.GetArrayElementAtIndex(level.Key - 1);
                SetInt(plan, item.FindPropertyRelative("galaxyLevel"), level.Key, result);
                SetFloat(plan, item.FindPropertyRelative("spawnIntervalSeconds"),
                    NonnegativeFloat(level.First(), "spawnIntervalSeconds"), result);
                SetFloat(plan, item.FindPropertyRelative("offlineSpawnIntervalHours"),
                    NonnegativeFloat(level.First(), "offlineIntervalHours"), result);
                using var group = item.FindPropertyRelative("allies");
                Size(plan, group, level.Count(), result);
                int index = 0;
                foreach (var row in level)
                {
                    using var member = group.GetArrayElementAtIndex(index++);
                    SetRef(plan, member.FindPropertyRelative("allyConfig"), allies[row.Need("AllyConfigID")], result);
                    SetInt(plan, member.FindPropertyRelative("minCount"), row.Int("initialMin"), result);
                    SetInt(plan, member.FindPropertyRelative("maxCount"), row.Int("maxCount"), result);
                }
            }
        }, report);
        if (station)
            stationRules.Add((profile, stationLevel), asset);
    }

    static void BuildBehavior(string path, string id, Row row, List<Plan> plans,
        Dictionary<string, string> snapshot, Report report)
    {
        var asset = LoadBalanceAsset<NpcBehaviourScenarioConfig>(path, id);
        ReadBalanceLevel(row, "npcLevel");
        string json = row.Need("behaviorWeights_json");
        string action = row.Need("action");
        if (!BehaviorWeights.IsMatch(json))
            throw new InvalidDataException(row.Context + ": invalid behavior weights");
        var weights = Regex.Matches(json, @"""([0-9]+)"":([0-9]+)").Cast<Match>()
            .Select(match => (Type: int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                Weight: int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture))).ToArray();
        if (action == "PRESERVE_OTHER_WEIGHTS" && row.Need("roleOrFaction") == "ranger" && weights.Length == 0)
        {
            Capture(path, snapshot);
            report.Held++;
            return;
        }
        if (action != "REPLACE_WEIGHTS" || weights.Length == 0 ||
            weights.Select(weight => weight.Type).Distinct().Count() != weights.Length ||
            weights.Any(weight => !Enum.IsDefined(typeof(SystemNpcBehaviorType), weight.Type) ||
                weight.Weight < 0 || weight.Weight > 1000) || weights.All(weight => weight.Weight == 0))
            throw new InvalidDataException(row.Context + ": invalid behavior action or weights");
        AddBlock02Plan(plans, asset, path, id, false, new[] { "behaviorWeights" }, (plan, result) =>
        {
            using var list = Prop(plan.SO, "behaviorWeights");
            Size(plan, list, weights.Length, result);
            for (int i = 0; i < weights.Length; i++)
            {
                using var item = list.GetArrayElementAtIndex(i);
                SetInt(plan, item.FindPropertyRelative("behaviorType"), weights[i].Type, result);
                SetInt(plan, item.FindPropertyRelative("weight"), weights[i].Weight, result);
            }
        }, report);
    }

    static void BuildPopulation(string path, string id, Row[] rows,
        Dictionary<(string Profile, int Level), AllySpawnRuleConfig> stationRules, List<Plan> plans,
        Dictionary<string, string> snapshot, Report report)
    {
        var asset = LoadBalanceAsset<PopulationConfig>(path, id);
        if (rows.Length == 1 && rows[0].Need("action") == "KEEP_BINDINGS")
        {
            if (asset.AllySpawnRules.Length != 1 ||
                AssetDatabase.GetAssetPath(asset.AllySpawnRules[0]) != rows[0].Need("allySpawnRulePath") ||
                rows[0].Get("enemySpawnRules") == "EMPTY" && asset.EnemySpawnRules.Length != 0)
                throw new InvalidDataException("System population binding differs: " + path);
            Capture(path, snapshot);
            report.Same++;
            return;
        }

        var levels = rows.ToDictionary(row => ReadBalanceLevel(row, "stationLevel"));
        if (levels.Count != 10 || rows.Any(row => row.Need("action") != "UPDATE_LEVEL_BINDING") ||
            asset.EnemySpawnRules.Length != 0)
            throw new InvalidDataException("Invalid station population table: " + path);
        var bindings = levels.ToDictionary(pair => pair.Key, pair =>
        {
            var row = pair.Value;
            if (!stationRules.TryGetValue((row.Need("profile"), pair.Key), out var rule) ||
                row.Need("allySpawnRulePath") != (EditorUtility.IsPersistent(rule)
                    ? AssetDatabase.GetAssetPath(rule)
                    : Path.GetDirectoryName(path).Replace('\\', '/') + "/" + rule.name + ".asset"))
                throw new InvalidDataException(row.Context + ": invalid station rule binding");
            return rule;
        });
        AddBlock02Plan(plans, asset, path, id, false, new[] { nameof(PopulationConfig.StationLevels) }, (plan, result) =>
        {
            using var entries = Prop(plan.SO, nameof(PopulationConfig.StationLevels));
            if (entries.arraySize != 10)
                throw new InvalidDataException("Missing existing station levels: " + path);
            var seen = new HashSet<int>();
            for (int i = 0; i < entries.arraySize; i++)
            {
                using var entry = entries.GetArrayElementAtIndex(i);
                int level = ReadInt(entry.FindPropertyRelative(nameof(StationPopulationLevel.Level)));
                if (!seen.Add(level) || !bindings.TryGetValue(level, out var rule))
                    throw new InvalidDataException("Invalid station level: " + path);
                using var refs = entry.FindPropertyRelative(nameof(StationPopulationLevel.AllySpawnRules));
                Size(plan, refs, 1, result);
                SetRef(plan, refs.GetArrayElementAtIndex(0), rule, result);
            }
        }, report);
    }

    static void BuildNormalEnemyRule(string path, string id, Row[] rows, Dictionary<string, EnemyConfig> enemies,
        List<Plan> plans, Report report)
    {
        var asset = LoadBalanceAsset<EnemySpawnRuleConfig>(path, id);
        if (rows.Any(row => !row.Need("action").StartsWith("HOLD_RUNTIME;", StringComparison.Ordinal) ||
            !string.Equals(row.Need("faction"), asset.Faction.ToString(), StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Enemy spawn HOLD or faction is invalid: " + path);
        var levels = rows.GroupBy(row => ReadBalanceLevel(row, "galaxyLevel")).OrderBy(level => level.Key).ToArray();
        if (levels.Length != 10)
            throw new InvalidDataException("Enemy rule must cover galaxy levels 1–10: " + path);
        foreach (var level in levels)
        {
            if (level.Key == 1)
            {
                var row = level.Single();
                if (row.Get("EnemyConfigID") != "" || row.Int("initialMin") != 0 || row.Int("maxCount") != 0)
                    throw new InvalidDataException(row.Context + ": model level 1 must be empty");
                continue;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in level)
            {
                string enemyId = row.Need("EnemyConfigID");
                if (!seen.Add(enemyId) || !enemies.TryGetValue(enemyId, out var enemy) ||
                    enemy.LootSpecies != asset.Faction || enemy.Level != row.Int("enemyLevel") ||
                    row.Int("initialMin") < 0 || row.Int("maxCount") < row.Int("initialMin") || row.Int("weight") < 1)
                    throw new InvalidDataException(row.Context + ": invalid enemy source");
            }
        }
        const string field = "normalLevelEntries";
        AddBlock02Plan(plans, asset, path, id, false, new[] { field }, (plan, output) =>
        {
            var entries = Prop(plan.SO, field);
            Size(plan, entries, levels.Length, output);
            for (int i = 0; i < levels.Length; i++)
            {
                var tier = levels[i];
                var source = tier.First();
                var entry = entries.GetArrayElementAtIndex(i);
                var candidates = tier.Key == 1 ? Array.Empty<Row>() : tier.OrderBy(row => row.Int("enemyLevel")).ToArray();
                float online = tier.Key == 1 ? 0f : NonnegativeFloat(source, "spawnIntervalSeconds");
                float offline = tier.Key == 1 ? 0f : NonnegativeFloat(source, "Proposed_OfflineSec");
                int quota = source.Int("Audit_Quota45min");
                if (quota < 0 || candidates.Any(row => NonnegativeFloat(row, "spawnIntervalSeconds") != online ||
                        NonnegativeFloat(row, "Proposed_OfflineSec") != offline || row.Int("Audit_Quota45min") != quota))
                    throw new InvalidDataException(source.Context + ": несовместимые интервалы или квота обычного спавна.");
                SetInt(plan, entry.FindPropertyRelative("galaxyLevel"), tier.Key, output);
                SetFloat(plan, entry.FindPropertyRelative("spawnIntervalSeconds"), online, output);
                SetFloat(plan, entry.FindPropertyRelative("offlineSpawnIntervalSeconds"), offline, output);
                SetInt(plan, entry.FindPropertyRelative("spawnQuotaPer45Minutes"), quota, output);
                var members = entry.FindPropertyRelative("enemies");
                Size(plan, members, candidates.Length, output);
                for (int j = 0; j < candidates.Length; j++)
                {
                    var row = candidates[j];
                    SetBlock03Member(plan, members.GetArrayElementAtIndex(j), enemies[row.Need("EnemyConfigID")],
                        row.Int("initialMin"), row.Int("maxCount"), row.Int("weight"), output);
                }
            }
        }, report);
        foreach (var enemy in rows.Select(row => row.Get("EnemyConfigID")).Where(enemyId => enemyId.Length != 0).Distinct())
            report.Add($"SOURCE {path}: {enemy}");
    }

    static List<(StarSystemConfig System, int Sector)> CheckSystemBindings(Book book,
        Dictionary<string, string> snapshot, Report report)
    {
        var rows = book.Read("08 System bindings");
        var systemIds = new HashSet<string>(StringComparer.Ordinal);
        var systems = new List<(StarSystemConfig, int)>();
        foreach (var row in rows)
        {
            string id = row.Need("System ID");
            string path = AssetDatabase.GUIDToAssetPath(row.Need("GUID"));
            var system = LoadBalanceAsset<StarSystemConfig>(path, id);
            var stationType = system.Station?.StationTypeConfig;
            string expectedStationPopulation = row.Get("Station population path").Trim();
            bool requiresStation = id != SystemWithoutStation;
            if (requiresStation != (system.Station != null) ||
                requiresStation != (expectedStationPopulation.Length > 0) ||
                (requiresStation && stationType == null))
                throw new InvalidDataException(row.Context + ": invalid station or station population entry: " + id);

            string actualStationPopulation = stationType?.Population == null
                ? string.Empty
                : AssetDatabase.GetAssetPath(stationType.Population);
            if (!systemIds.Add(id) ||
                AssetDatabase.GetAssetPath(system.Population) != row.Need("PopulationConfig path") ||
                actualStationPopulation != expectedStationPopulation)
                throw new InvalidDataException(row.Context + ": system or station population binding differs: " + id);
            int sector = ReadBalanceLevel(row, "Сектор");
            if (sector == 1 && (row.Need("Враги") != "NEVER" ||
                system.Population.EnemySpawnRules.Length != 0 || system.Population.InvasionSpawnRuleSet != null))
                throw new InvalidDataException("Sector 1 must have no enemy or invasion rules: " + id);
            systems.Add((system, sector));
            foreach (var config in new BaseConfig[] { system, system.Station, stationType })
            {
                if (config == null)
                    continue;

                string configPath = AssetDatabase.GetAssetPath(config);
                if (EditorUtility.IsDirty(config))
                    throw new InvalidOperationException("Unsaved system binding: " + configPath);
                if (!snapshot.ContainsKey(configPath))
                    Capture(configPath, snapshot);
            }
        }
        if (systemIds.Count != 51 || !systemIds.Contains(SystemWithoutStation))
            throw new InvalidDataException("Block02 must cover 51 systems, including " + SystemWithoutStation);
        report.Add("SYSTEM BINDINGS: 50 систем со станциями, Сердце Пустоты без станции. Сектор 1 без врагов и вторжений.");
        return systems;
    }
}
