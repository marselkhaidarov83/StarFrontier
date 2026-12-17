using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Config = ProductiveBalanceBlockConfig;

public static partial class BalanceBlockAssetGenerator
{
    sealed class ProductiveTable
    {
        public readonly string Name;
        public readonly int Count;
        public readonly string[] Keys;
        public string[] CachedColumns;
        public bool AllowsBlankPriceCache;
        public bool Audit;
        public Type TargetType;

        public ProductiveTable(string name, int count, params string[] keys)
        {
            Name = name;
            Count = count;
            Keys = keys;
        }
    }

    static ProductiveTable[] ProductiveTables(int block) => block switch
    {
        4 => new[]
        {
            new ProductiveTable("Параметры", 28, "Параметр"),
            new ProductiveTable("HullConfig", 82, "id")
                { TargetType = typeof(HullConfig), CachedColumns = new[] { "sale_100_cr", "repair_100_cr" }, AllowsBlankPriceCache = true },
            new ProductiveTable("WeaponConfig", 200, "id")
                { TargetType = typeof(WeaponConfig), CachedColumns = new[] { "sale_100_cr", "repair_100_cr" } },
            new ProductiveTable("ShipEquipmentConfig", 280, "id")
                { TargetType = typeof(ShipEquipmentConfig), CachedColumns = new[] { "sale_100_cr", "repair_100_cr" } },
            new ProductiveTable("StationTypeConfig", 500, "id", "galaxy_level", "station_level")
                { TargetType = typeof(StationTypeConfig) },
            new ProductiveTable("ResearchNodes", 57, "branch", "name"),
            new ProductiveTable("ResearchPrices", 555, "branch", "name", "target_level")
                { CachedColumns = new[] { "base_min", "accel_full_base_diamond" } },
            new ProductiveTable("SectorPrices", 10, "sector"),
            new ProductiveTable("MarketGoods", 12, "name"),
            new ProductiveTable("EventRates", 10, "level"),
            new ProductiveTable("LootRules", 13, "rule"),
            new ProductiveTable("WearRules", 9, "type"),
            new ProductiveTable("WearLevel", 10, "level"),
            new ProductiveTable("SciencePower", 10, "galaxy_level"),
            new ProductiveTable("Coverage", 6, "style", "vip") { Audit = true },
            new ProductiveTable("StressRuns", 24, "style", "vip", "pattern", "mode") { Audit = true },
            new ProductiveTable("Currency", 6, "style", "vip") { Audit = true },
            new ProductiveTable("Portfolio", 4, "article") { Audit = true },
            new ProductiveTable("LedgerPlan", 60, "style", "vip", "level") { Audit = true },
            new ProductiveTable("IntegrationHold", 11, "area") { Audit = true },
            new ProductiveTable("Sources", 20, "table") { Audit = true }
        },
        5 => new[]
        {
            new ProductiveTable("B05 Параметры", 24, "Параметр"),
            new ProductiveTable("B05 Награды", 10, "Уровень")
                { CachedColumns = new[] { "Delivery", "Recon", "Defense / NPC", "Liberation / NPC", "RouteOpen", "RouteUpgrade" } },
            new ProductiveTable("B05 Исследования", 8, "ID"),
            new ProductiveTable("B05 Ассеты", 7, "Тип конфига", "Назначение") { Audit = true },
            new ProductiveTable("B05 Техзадачи", 11, "ID") { Audit = true },
            new ProductiveTable("B05 Hold", 6, "ID") { Audit = true },
            new ProductiveTable("B05 Ledger", 60, "style", "vip", "level")
                { Audit = true, CachedColumns = new[] { "missions RC", "combat RC", "gross RC", "net RC", "cumulative net", "coverage" } },
            new ProductiveTable("B05 Результаты", 3, "Стиль")
                { Audit = true, CachedColumns = new[] { "Коррекция", "Gross RC", "VIP gross RC", "Net RC", "Покрытие", "VIP прирост" } },
            new ProductiveTable("B05 Источники", 5, "Источник") { Audit = true }
        },
        6 => new[]
        {
            new ProductiveTable("B06 Parameters", 7, "Параметр"),
            new ProductiveTable("B06 StationTypeConfig", 500, "id", "galaxy_level", "station_level")
                { TargetType = typeof(StationTypeConfig) },
            new ProductiveTable("B06 StationPaymentOptions", 500, "id", "galaxy_level", "station_level")
                { TargetType = typeof(StationTypeConfig) },
            new ProductiveTable("B06 StationPopulation", 10, "Уровень"),
            new ProductiveTable("B06 StationRecovery", 10, "Уровень"),
            new ProductiveTable("B06 ResearchNodes", 57, "branch", "name"),
            new ProductiveTable("B06 ResearchPrices", 555, "branch", "name", "target_level"),
            new ProductiveTable("B06 ResearchDuration", 555, "Название", "Уровень"),
            new ProductiveTable("B06 ResearchEffects", 557, "Название", "Уровень"),
            new ProductiveTable("B06 ResearchDependencies", 57, "Название"),
            new ProductiveTable("B06 ResearchVIP", 5, "Слоты"),
            new ProductiveTable("B06 Simulation", 3, "Сценарий") { Audit = true },
            new ProductiveTable("B06 StressTests", 5, "Сценарий") { Audit = true },
            new ProductiveTable("B06 Validation", 5, "Проверка") { Audit = true },
            new ProductiveTable("B06 IntegrationHold", 5, "Область") { Audit = true },
            new ProductiveTable("B06 Sources", 4, "Данные") { Audit = true }
        },
        7 => new[]
        {
            new ProductiveTable("NewGameConfig", 18, "Параметр"),
            new ProductiveTable("TutorialEquipment", 9, "Предмет", "Момент"),
            new ProductiveTable("TutorialFunding", 9, "Параметр") { CachedColumns = new[] { "Значение" } },
            new ProductiveTable("TutorialCompletion", 22, "Параметр") { CachedColumns = new[] { "Значение" } },
            new ProductiveTable("TutorialRewards", 4, "Эпизод"),
            new ProductiveTable("TutorialPrices", 1, "Товар"),
            new ProductiveTable("ChangeRequests", 40, "ID") { Audit = true },
            new ProductiveTable("OpenIssues", 8, "ID") { Audit = true },
            new ProductiveTable("References", 7, "Источник") { Audit = true },
            new ProductiveTable("Validation", 5, "Проверка") { Audit = true }
        },
        _ => throw new ArgumentOutOfRangeException(nameof(block))
    };

    static void RunProductiveBalance(Operation operation, Report report)
    {
        string[] command = operation.ToString().Split('_');
        if (command.Length != 2 || !command[0].StartsWith("Block", StringComparison.Ordinal) ||
            !int.TryParse(command[0].Substring(5), out int block) || block < 4 || block > 7)
            throw new ArgumentOutOfRangeException(nameof(operation));

        string name = command[0];
        string dryKey = "SF.Balance." + name + ".Package.v1";
        bool preview = command[1] == "DryRun";
        bool validate = command[1] == "Validate";
        if (preview)
            EditorPrefs.DeleteKey(dryKey);

        var (folder, id, label, version) = block switch
        {
            4 => ("Market", "block04_economy_balance_01", "Экономика", "1.00 RC1"),
            5 => ("Mission", "block05_mission_balance_01", "Миссии", "v1.77 RC1"),
            6 => ("Research", "block06_research_station_balance_01", "Исследования и станции", "1.78 RC1"),
            _ => ("Game", "block07_new_game_balance_01", "Старт и обучение", "B07 v1.00 RC")
        };
        string source = FindSource(name, report);
        if (source == null)
            return;

        var draft = ScriptableObject.CreateInstance<Config>();
        try
        {
            string head = Head(report);
            draft.name = id;
            draft.Block = block;
            draft.SourceVersion = version;
            draft.SourceHash = Hash(source);
            using (var serialized = new SerializedObject(draft))
            {
                Prop(serialized, "id").stringValue = id;
                Prop(serialized, "displayName").stringValue = $"Блок {block:00} — {label}";
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            var snapshot = new Dictionary<string, string>(StringComparer.Ordinal);
            draft.RuntimeTarget = ProductiveRuntimeTarget(block, snapshot);
            var linked = new Dictionary<string, BaseConfig>(StringComparer.Ordinal);
            var sourceRows = new Dictionary<string, List<Row>>(StringComparer.Ordinal);
            using (var book = new Book(source))
            {
                draft.Tables = ProductiveTables(block)
                    .Select(table =>
                    {
                        var rows = book.Read(table.Name, cachedColumns: table.CachedColumns,
                            allowBlankFormulaCache: table.AllowsBlankPriceCache);
                        sourceRows.Add(table.Name, rows);
                        return BuildProductiveTable(table, rows, linked, snapshot);
                    }).ToArray();
            }
            if (block == 4 || block == 6)
                CheckProductiveResearch(block, sourceRows, report);
            if (block == 6)
                CheckStationPayments(sourceRows);

            int modelRows = draft.Tables.Where(table => table.Purpose == Config.TablePurpose.Model).Sum(table => table.Rows.Length);
            int auditRows = draft.Tables.Where(table => table.Purpose == Config.TablePurpose.Audit).Sum(table => table.Rows.Length);
            report.Add($"PACKAGE {name}: строк модели {modelRows}, строк аудита {auditRows}, " +
                $"проверенных ссылок из Excel {linked.Count}.");
            if (draft.RuntimeTarget != null)
                report.Add("PACKAGE Точка подключения: " + AssetDatabase.GetAssetPath(draft.RuntimeTarget));
            ManageGeneratedPackage(draft, name, Root + folder + "/" + id + ".asset", dryKey, preview, validate, head,
                new Dictionary<string, string>(StringComparer.Ordinal) { [source] = draft.SourceHash }, snapshot, report);
        }
        catch
        {
            if (!validate)
                EditorPrefs.DeleteKey(dryKey);
            throw;
        }
        finally
        {
            if (draft != null && !EditorUtility.IsPersistent(draft))
                UnityEngine.Object.DestroyImmediate(draft);
        }
    }

    static BaseConfig ProductiveRuntimeTarget(int block, Dictionary<string, string> snapshot)
    {
        if (block == 4)
            return null;

        var loaded = SceneManager.GetSceneByPath(BootstrapScenePath);
        if (loaded.IsValid() && loaded.isDirty)
            throw new InvalidOperationException("Сохраните изменения BootstrapScene и повторите предпросмотр.");

        Capture(BootstrapScenePath, snapshot);
        var scene = EditorSceneManager.OpenPreviewScene(BootstrapScenePath);
        try
        {
            var bootstrapper = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Bootstrapper>(true)).Single();
            using var data = new SerializedObject(bootstrapper);
            BaseConfig target = block switch
            {
                5 => Prop(data, "missionGameplay").objectReferenceValue as MissionGameplayConfig,
                6 => Prop(data, "researchTree").objectReferenceValue as ResearchTreeConfig,
                7 => Prop(data, "newGameConfig").objectReferenceValue as NewGameConfig,
                _ => null
            };
            if (target == null)
                throw new InvalidOperationException($"Нет стартовой привязки блока {block:00} в BootstrapScene.");
            string path = AssetDatabase.GetAssetPath(target);
            LoadBalanceAsset<BaseConfig>(path, target.Id);
            Capture(path, snapshot);
            return target;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static Config.Table BuildProductiveTable(ProductiveTable spec, List<Row> rows,
        Dictionary<string, BaseConfig> linked, Dictionary<string, string> snapshot)
    {
        if (rows.Count != spec.Count)
            throw new InvalidDataException($"{spec.Name}: ожидалось {spec.Count} строк, найдено {rows.Count}.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var columns = rows[0].Cells.Keys.ToArray();
        return new Config.Table
        {
            Name = spec.Name,
            Purpose = spec.Audit ? Config.TablePurpose.Audit : Config.TablePurpose.Model,
            KeyColumns = spec.Keys,
            Columns = columns,
            Rows = rows.Select(row =>
            {
                string key = string.Join("|", spec.Keys.Select(column => Uri.EscapeDataString(row.Need(column))));
                if (!keys.Add(key))
                    throw new InvalidDataException(row.Context + ": повтор ключа " + key);
                BaseConfig target = spec.TargetType == null ? null : ResolveProductiveTarget(row, spec.TargetType, linked, snapshot);
                if (spec.CachedColumns != null &&
                    !(spec.AllowsBlankPriceCache && row.Need("availability") == "PRESERVE_L0"))
                    foreach (string column in spec.CachedColumns)
                        row.Need(column);
                return new Config.Entry
                {
                    Key = key,
                    Target = target,
                    Values = columns.Select(column => ReadProductiveValue(column, row.Get(column))).ToArray()
                };
            }).ToArray()
        };
    }

    static BaseConfig ResolveProductiveTarget(Row row, Type type, Dictionary<string, BaseConfig> linked,
        Dictionary<string, string> snapshot)
    {
        string path = row.Need("assetPath");
        string id = row.Need("id");
        CheckPath(path);
        if (!linked.TryGetValue(path, out var asset))
        {
            asset = LoadBalanceAsset<BaseConfig>(path, id);
            linked.Add(path, asset);
            if (!snapshot.ContainsKey(path))
                Capture(path, snapshot);
        }
        if (asset.Id != id || asset.GetType() != type)
            throw new InvalidDataException(row.Context + ": не совпала привязка ассета " + path);
        return asset;
    }

    static Config.Value ReadProductiveValue(string column, string text)
    {
        if (text.Length == 0)
            return new Config.Value { Kind = Config.ValueKind.Empty, SourceText = "" };
        bool identity = column.Equals("id", StringComparison.OrdinalIgnoreCase) ||
            column.EndsWith("_id", StringComparison.OrdinalIgnoreCase) || column == "Требуемый ID";
        if (!identity && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) &&
            !double.IsNaN(number) && !double.IsInfinity(number))
            return new Config.Value { Kind = Config.ValueKind.Number, SourceText = text, Number = number };
        return new Config.Value { Kind = Config.ValueKind.Text, SourceText = text };
    }

    static void CheckProductiveResearch(int block, Dictionary<string, List<Row>> tables, Report report)
    {
        string prefix = block == 6 ? "B06 " : "";
        var nodes = tables[prefix + "ResearchNodes"].ToDictionary(row => (row.Need("branch"), row.Need("name")));
        var prices = tables[prefix + "ResearchPrices"].ToDictionary(
            row => (row.Need("branch"), row.Need("name"), row.Int("target_level")));
        foreach (var price in prices)
        {
            var row = price.Value;
            if (!nodes.TryGetValue((price.Key.Item1, price.Key.Item2), out var node) ||
                node.Get("source_id") != row.Get("source_id") || price.Key.Item3 < 1 ||
                price.Key.Item3 > node.Int("max_level") ||
                row.Int("credits") < 0 || row.Int("astralites") < 0 || row.Int("diamond_only") < 0)
                throw new InvalidDataException(row.Context + ": цена не соответствует узлу исследования.");
        }
        foreach (var node in nodes)
        {
            int paid = node.Value.Int("paid_levels");
            if (prices.Keys.Count(price => (price.Item1, price.Item2) == node.Key) != paid)
                throw new InvalidDataException(node.Value.Context + ": неполный набор цен по уровням.");
        }
        if (block == 6)
        {
            var expected = new HashSet<(string, string, int)>(prices.Values
                .Select(row => (row.Get("source_id"), row.Need("name"), row.Int("target_level"))));
            if (!expected.SetEquals(tables["B06 ResearchDuration"].Select(
                    row => (row.Get("ID"), row.Need("Название"), row.Int("Уровень")))))
                throw new InvalidDataException("B06: цены и длительности относятся к разным уровням исследований.");
        }
        int unbound = nodes.Values.Count(row => row.Get("source_id").Length == 0);
        report.Add($"PACKAGE Исследования: {nodes.Count} узлов, {prices.Count} цен. Без исходного ID: {unbound}.");
    }

    static void CheckStationPayments(Dictionary<string, List<Row>> tables)
    {
        var stationRows = tables["B06 StationTypeConfig"].ToDictionary(row =>
            (row.Need("id"), row.Int("galaxy_level"), row.Int("station_level")));
        foreach (var payment in tables["B06 StationPaymentOptions"])
        {
            var key = (payment.Need("id"), payment.Int("galaxy_level"), payment.Int("station_level"));
            if (!stationRows.TryGetValue(key, out var station) ||
                station.Cells.Any(column => payment.Get(column.Key) != column.Value))
                throw new InvalidDataException(payment.Context + ": матрица платежей расходится с таблицей станций.");
        }
    }
}
