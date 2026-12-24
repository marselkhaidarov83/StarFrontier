using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class BalanceBlockAssetGenerator
{
    const string ModeledParametersSheet = "Параметры для ассетов";

    static void WriteModeledParameters(Plan plan, string field, IReadOnlyList<Row> rows, int expectedCount, Report report)
    {
        if (rows.Count != expectedCount)
            throw new InvalidDataException($"{ModeledParametersSheet}: ожидалось {expectedCount} значений, найдено {rows.Count}.");
        var keys = new HashSet<(string Table, string Key, string Parameter)>();
        var entries = Prop(plan.SO, field);
        int originalSize = entries.arraySize;
        int matched = 0;
        int changed = 0;
        Size(plan, entries, rows.Count, report);
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            string table = row.Need("Таблица");
            string key = row.Need("Ключ");
            string parameter = row.Need("Параметр");
            string kind = row.Need("Тип");
            string value = row.Need("Значение");
            bool validValue = kind switch
            {
                "Text" => true,
                "Integer" => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
                "Number" => decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
                _ => false
            };
            if (!validValue || !keys.Add((table, key, parameter)))
                throw new InvalidDataException(row.Context + ": неизвестный тип, неверное значение или повтор параметра.");
            var entry = entries.GetArrayElementAtIndex(i);
            bool rowChanged = false;
            Write(nameof(ModeledAssetParameter.Table), table);
            Write(nameof(ModeledAssetParameter.Key), key);
            Write(nameof(ModeledAssetParameter.Parameter), parameter);
            Write(nameof(ModeledAssetParameter.Kind), kind);
            Write(nameof(ModeledAssetParameter.Value), value);
            if (i < originalSize)
            {
                if (rowChanged)
                    changed++;
                else
                    matched++;
            }

            void Write(string property, string text)
            {
                var target = entry.FindPropertyRelative(property);
                if (target.stringValue == text)
                    return;
                target.stringValue = text;
                rowChanged = true;
                plan.Changed = true;
                report.Add($"UPDATE {plan.Path} {row.Context} {table}/{key}/{parameter} ({property})");
            }
        }
        report.Add($"ПАРАМЕТРЫ {plan.Path} {field}: задано={rows.Count}, совпало={matched}, " +
            $"отличается={changed}, отсутствует={Math.Max(0, rows.Count - originalSize)}, " +
            $"лишних={Math.Max(0, originalSize - rows.Count)}.");
        report.ModelRows += rows.Count;
        report.ModelMatches += matched;
        report.ModelDifferences += changed;
        report.ModelMissing += Math.Max(0, rows.Count - originalSize);
        report.ModelExtra += Math.Max(0, originalSize - rows.Count);
    }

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
            new ProductiveTable("Рынок по профилям", 1200, "id", "level", "item_id"),
            new ProductiveTable("Лут оснащения NPC", 700, "id", "damage_percent", "component", "slot"),
            new ProductiveTable("Создаваемый лут NPC", 230, "id", "damage_percent", "kind", "item_id"),
            new ProductiveTable("Правила экономики", 15, "parameter"),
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
            new ProductiveTable("B06 StationTypeConfig", 500, "id", "galaxy_level", "station_level"),
            new ProductiveTable("B06 StationRecovery", 10, "Уровень"),
            new ProductiveTable("B06 StationPopulation", 10, "Уровень"),
            new ProductiveTable("B06 ResearchNodes", 57, "branch", "name"),
            new ProductiveTable("B06 ResearchPrices", 555, "branch", "name", "target_level"),
            new ProductiveTable("Алмазы за ускорение", 555, "branch", "name", "target_level"),
            new ProductiveTable("B06 ResearchDuration", 555, "Название", "Уровень"),
            new ProductiveTable("B06 ResearchEffects", 557, "Название", "Уровень"),
            new ProductiveTable("B06 ResearchDependencies", 57, "Название")
        },
        7 => new[]
        {
            new ProductiveTable("NewGameConfig", 18, "Параметр"),
            new ProductiveTable("TutorialEquipment", 9, "Предмет", "Момент"),
            new ProductiveTable("TutorialFunding", 9, "Параметр") { CachedColumns = new[] { "Значение" } },
            new ProductiveTable("TutorialCompletion", 22, "Параметр") { CachedColumns = new[] { "Значение" } },
            new ProductiveTable("TutorialRewards", 4, "Эпизод"),
            new ProductiveTable("TutorialPrices", 1, "Товар"),
            new ProductiveTable("B07 Комплектация", 10, "Предмет"),
            new ProductiveTable("Условия старта и завершения", 22, "phase", "parameter"),
            new ProductiveTable("Привязки учебного комплекта", 9, "item"),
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
        if (block == 6)
        {
            if (preview)
                EditorPrefs.DeleteKey(dryKey);
            RunResearchBalance(name, dryKey, preview, validate, report);
            return;
        }

        if (preview)
            EditorPrefs.DeleteKey(dryKey);
        string source = FindSource(name, report);
        if (source == null)
            return;

        string head = Head(report);
        string sourceHash = Hash(source);
        var sources = new Dictionary<string, string>(StringComparer.Ordinal) { [source] = sourceHash };
        var snapshot = new Dictionary<string, string>(StringComparer.Ordinal);
        var linked = new Dictionary<string, BaseConfig>(StringComparer.Ordinal);
        var sourceRows = new Dictionary<string, List<Row>>(StringComparer.Ordinal);
        using (var book = new Book(source))
        {
            sourceRows.Add(ModeledParametersSheet, book.Read(ModeledParametersSheet));
            foreach (var table in ProductiveTables(block))
            {
                var rows = book.Read(table.Name, cachedColumns: table.CachedColumns,
                    allowBlankFormulaCache: table.AllowsBlankPriceCache);
                sourceRows.Add(table.Name, rows);
                CheckProductiveTable(table, rows, linked, snapshot);
            }
        }
        if (block == 4)
            CheckProductiveResearch(block, sourceRows, report);
        if (block == 5)
        {
            string economySource = FindSource("Block04", report);
            if (economySource == null)
                return;
            sources.Add(economySource, Hash(economySource));
            using var economyBook = new Book(economySource);
            CheckMissionRewardBasis(economyBook.Read("EventRates"), sourceRows["B05 Награды"], report);
        }

        var plans = new List<Plan>();
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            void PlanFor(BaseConfig asset, string[] fields, Action<Plan, Report> prepare)
            {
                if (asset == null)
                    throw new InvalidDataException("Нет действующего ассета для импорта блока " + name);
                string path = AssetDatabase.GetAssetPath(asset);
                CheckPath(path);
                LoadBalanceAsset<BaseConfig>(path, asset.Id);
                if (snapshot.TryGetValue(path, out string hash))
                {
                    targets.Add(path, hash);
                    targets.Add(path + ".meta", snapshot[path + ".meta"]);
                    snapshot.Remove(path);
                    snapshot.Remove(path + ".meta");
                }
                else
                    Capture(path, targets);
                var plan = new Plan { Asset = asset, Path = path, Id = asset.Id,
                    SO = new SerializedObject(asset), BindingFields = fields, PrepareBinding = prepare };
                plans.Add(plan);
                Prepare(plan, null, report);
            }

            switch (block)
            {
                case 4:
                    BuildEconomyPlans(sourceRows, linked, snapshot, PlanFor, report);
                    break;
                case 5:
                    BuildMissionPlans(sourceRows, snapshot, PlanFor, report);
                    break;
                case 7:
                    BuildOpeningPlans(sourceRows, snapshot, PlanFor, report);
                    break;
            }
            RunProductivePlans(operation, dryKey, preview, validate, head, sources, plans, targets, snapshot, report);
        }
        finally
        {
            foreach (var plan in plans)
                plan.Dispose();
        }
    }

    static void RunProductivePlans(Operation operation, string dryKey, bool preview, bool validate,
        string head, Dictionary<string, string> sources, List<Plan> plans, Dictionary<string, string> targets,
        Dictionary<string, string> protectedFiles, Report report)
    {
        string block = operation.ToString().Split('_')[0];
        report.Updated = plans.Count(plan => plan.Changed);
        report.Same = plans.Count - report.Updated;
        string sourceFingerprint = Fingerprint(sources.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Key + "=" + pair.Value));
        string fingerprint = CreateFingerprintFromHashes(head, sourceFingerprint, block, targets, protectedFiles);
        ComparePackageSources(sources, head, report);
        CompareSnapshot(targets, report);
        CompareSnapshot(protectedFiles, report);
        if (report.Errors != 0)
            return;
        if (preview)
        {
            EditorPrefs.SetString(dryKey, fingerprint);
            return;
        }
        if (validate)
        {
            foreach (var plan in plans.Where(plan => plan.Changed))
                report.Error("Игровой конфиг отличается от Excel: " + plan.Path);
            return;
        }
        if (!CanApply(report, EditorPrefs.GetString(dryKey, ""), fingerprint) || report.Updated == 0)
            return;
        if (!EditorUtility.DisplayDialog("Применить " + block,
            $"Обновить существующие игровые ассеты: {report.Updated}?", "Применить", "Отмена"))
        {
            report.Add("CANCELLED — " + block);
            return;
        }
        ComparePackageSources(sources, head, report);
        CompareSnapshot(targets, report);
        CompareSnapshot(protectedFiles, report);
        foreach (var plan in plans.Where(plan => EditorUtility.IsDirty(plan.Asset)))
            report.Error("Несохранённые изменения: " + plan.Path);
        if (report.Errors != 0)
            return;
        EditorPrefs.DeleteKey(dryKey);
        string backup = Full("Library/StarFrontierBalanceReports/backup_" + block + "_" +
            DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
        ApplyPlans(plans, targets, protectedFiles, backup, report, AssetDatabase.SaveAssetIfDirty);
    }

    static void BuildEconomyPlans(Dictionary<string, List<Row>> tables, Dictionary<string, BaseConfig> linked,
        Dictionary<string, string> snapshot, Action<BaseConfig, string[], Action<Plan, Report>> add, Report report)
    {
        foreach (string table in new[] { "HullConfig", "WeaponConfig", "ShipEquipmentConfig" })
        foreach (var row in tables[table])
        {
            if (row.Need("availability") == "PRESERVE_L0")
                continue;
            int purchase = BalanceInteger(row, "candidate_price_cr");
            int sale = BalanceInteger(row, "sale_100_cr");
            int repair = BalanceInteger(row, "repair_100_cr");
            if (purchase <= 0 || sale <= 0 || sale > purchase || repair <= 0)
                throw new InvalidDataException(row.Context + ": некорректные цены оснащения.");
            add(linked[row.Need("assetPath")], new[] { "BalancePrice" }, (plan, output) =>
            {
                var price = Prop(plan.SO, "BalancePrice");
                SetInt(plan, price.FindPropertyRelative(nameof(EquipmentBalancePrice.Purchase)), purchase, output);
                SetInt(plan, price.FindPropertyRelative(nameof(EquipmentBalancePrice.Sale)), sale, output);
                SetInt(plan, price.FindPropertyRelative(nameof(EquipmentBalancePrice.Repair)), repair, output);
            });
        }

        var fuel = LoadBalanceAsset<ItemConfig>(Root + "Market/Items/item_fuel_cells_01.asset", LocationServicePrices.FuelItemId);
        int fuelPrice = BalanceInteger(tables["Параметры"].Single(row => row.Need("Параметр") == "fuel"), "Значение");
        if (fuelPrice <= 0)
            throw new InvalidDataException("Цена топлива должна быть положительной.");
        add(fuel, new[] { "basePrice" }, (plan, output) => SetInt(plan, Prop(plan.SO, "basePrice"), fuelPrice, output));

        foreach (var row in tables["MarketGoods"])
        {
            string itemId = row.Need("item_id");
            var item = LoadBalanceAsset<ItemConfig>(Root + $"Market/Items/{itemId}.asset", itemId);
            var fields = new Dictionary<string, int>
            {
                [nameof(ItemConfig.ModeledUnlockLevel)] = ReadBalanceLevel(row, "unlock_proxy"),
                [nameof(ItemConfig.ModeledMinPrice)] = BalanceInteger(row, "lo_cr"),
                [nameof(ItemConfig.ModeledMaxPrice)] = BalanceInteger(row, "hi_cr"),
                [nameof(ItemConfig.ModeledStockCapacity)] = BalanceInteger(row, "capacity_candidate"),
                [nameof(ItemConfig.ModeledNetFlowPer20Minutes)] = BalanceInteger(row, "net_flow_20min")
            };
            if (fields[nameof(ItemConfig.ModeledMaxPrice)] < fields[nameof(ItemConfig.ModeledMinPrice)])
                throw new InvalidDataException(row.Context + ": верхняя цена ниже нижней.");
            add(item, fields.Keys.ToArray(), (plan, output) =>
            {
                foreach (var field in fields)
                    SetInt(plan, Prop(plan.SO, field.Key), field.Value, output);
            });
        }

        var galaxy = (GalaxyConfig)ProductiveRuntimeTarget(4, snapshot);
        const string modelField = nameof(GalaxyConfig.EconomyModelParameters);
        add(galaxy, new[] { modelField, nameof(GalaxyConfig.ModeledWearRules),
            nameof(GalaxyConfig.ModeledWearResourceByLevel), nameof(GalaxyConfig.ModeledLootRules),
            nameof(GalaxyConfig.ModeledScienceByGalaxyLevel), nameof(GalaxyConfig.ModeledEconomyRules) }, (plan, output) =>
        {
            WriteModeledParameters(plan, modelField, tables[ModeledParametersSheet], 195, output);
            WriteWearAndLootRules(plan, tables, output);
            WriteScienceLevels(plan, tables["SciencePower"], output);
            WriteModeledScalars(plan, nameof(GalaxyConfig.ModeledEconomyRules), tables["Правила экономики"], output);
        });
        BuildMarketAndNpcLootPlans(tables, add, report);
        var sectors = galaxy.Sectors.ToDictionary(sector => sector.Order);
        foreach (var row in tables["SectorPrices"])
        {
            var fields = SectorMapPriceFields;
            add(sectors[row.Int("sector")], fields, (plan, output) =>
            {
                SetInt(plan, Prop(plan.SO, fields[0]), 1, output);
                SetInt(plan, Prop(plan.SO, fields[1]), BalanceInteger(row, "credits"), output);
                SetInt(plan, Prop(plan.SO, fields[2]), BalanceInteger(row, "astralites"), output);
                SetInt(plan, Prop(plan.SO, fields[3]), BalanceInteger(row, "diamond_only"), output);
            });
        }

        foreach (var group in tables["StationTypeConfig"].GroupBy(row => (row.Need("assetPath"), row.Int("station_level"))))
        {
            var station = (StationTypeConfig)linked[group.Key.Item1];
            int level = group.Key.Item2;
            AddStationPaymentPlan(station.GetLevel(level)?.RecoveryPayment, group, "restore", add);
            if (level > 1)
                AddStationPaymentPlan(station.GetUpgradePayment(level), group, "upgrade", add);
        }
        report.Add("Блок 04: параметры товаров, износа, лута и VIP записываются в GalaxyConfig для подключения к игровым системам.");
    }

    static void WriteModeledScalars(Plan plan, string field, IEnumerable<Row> rows, Report report)
    {
        var target = Prop(plan.SO, field);
        foreach (var row in rows)
        {
            string key = row.Need("parameter");
            var property = target.FindPropertyRelative(key);
            if (property == null)
                throw new InvalidDataException(row.Context + ": неизвестное поле " + field + "." + key);
            if (property.propertyType == SerializedPropertyType.Float)
                SetFloat(plan, property, NonnegativeFloat(row, "value"), report);
            else
            {
                int value = row.Int("value");
                if (value < 0 || property.propertyType == SerializedPropertyType.Boolean && value > 1)
                    throw new InvalidDataException(row.Context + ": недопустимое значение " + key);
                SetInt(plan, property, value, report);
            }
        }
    }

    static void BuildMarketAndNpcLootPlans(Dictionary<string, List<Row>> tables,
        Action<BaseConfig, string[], Action<Plan, Report>> add, Report report)
    {
        var commodities = new Dictionary<string, ItemConfig>(StringComparer.Ordinal);
        ItemConfig ResolveItem(string id)
        {
            if (!commodities.TryGetValue(id, out var item))
            {
                string path = Root + $"Market/Items/{id}.asset";
                CheckPath(path);
                item = LoadBalanceAsset<ItemConfig>(path, id);
                commodities.Add(id, item);
            }
            return item;
        }

        var markets = tables["Рынок по профилям"].GroupBy(row => row.Need("assetPath")).ToArray();
        if (markets.Length != 10)
            throw new InvalidDataException("Ожидаются 10 профилей рынка в таблице кандидатов.");
        foreach (var group in markets)
        {
            CheckPath(group.Key);
            var rows = group.OrderBy(row => ReadBalanceLevel(row, "level"))
                .ThenBy(row => row.Need("item_id"), StringComparer.Ordinal).ToArray();
            string id = rows[0].Need("id");
            if (rows.Any(row => row.Need("id") != id) ||
                rows.GroupBy(row => row.Int("level")).Count(level => level.Count() == 12) != 10)
                throw new InvalidDataException(rows[0].Context + ": неполный или неоднозначный профиль рынка.");
            var profile = LoadBalanceAsset<MarketProfileConfig>(group.Key, id);
            var items = rows.Select(row => ResolveItem(row.Need("item_id"))).ToArray();
            const string field = nameof(MarketProfileConfig.ModeledCommodities);
            add(profile, new[] { field }, (plan, output) =>
            {
                var entries = Prop(plan.SO, field);
                Size(plan, entries, rows.Length, output);
                for (int i = 0; i < rows.Length; i++)
                {
                    var row = rows[i];
                    var entry = entries.GetArrayElementAtIndex(i);
                    int minimum = row.Int("base_price");
                    int maximum = row.Int("max_price");
                    int quantity = row.Int("quantity");
                    int stock = row.Int("max_stock");
                    if (minimum < 0 || maximum < minimum || quantity < 0 || stock < quantity)
                        throw new InvalidDataException(row.Context + ": недопустимый диапазон цены или запаса.");
                    bool hasItemAssumptions = row.Get("unlock_level").Length != 0;
                    SetRef(plan, entry.FindPropertyRelative(nameof(MarketProfileConfig.ModeledCommodity.Item)), items[i], output);
                    Write(nameof(MarketProfileConfig.ModeledCommodity.MarketLevel), row.Int("level"));
                    Write(nameof(MarketProfileConfig.ModeledCommodity.BasePrice), minimum);
                    Write(nameof(MarketProfileConfig.ModeledCommodity.MaximumPrice), maximum);
                    Write(nameof(MarketProfileConfig.ModeledCommodity.Quantity), quantity);
                    Write(nameof(MarketProfileConfig.ModeledCommodity.StockChange), row.Int("stock_change"));
                    Write(nameof(MarketProfileConfig.ModeledCommodity.MaximumStock), stock);
                    Write(nameof(MarketProfileConfig.ModeledCommodity.HasItemAssumptions), hasItemAssumptions ? 1 : 0);
                    Write(nameof(MarketProfileConfig.ModeledCommodity.UnlockLevel), hasItemAssumptions ? ReadBalanceLevel(row, "unlock_level") : 0);
                    Write(nameof(MarketProfileConfig.ModeledCommodity.Mass), hasItemAssumptions ? row.Int("mass") : 0);
                    Write(nameof(MarketProfileConfig.ModeledCommodity.Legal), hasItemAssumptions ? row.Int("legal") : 0);
                    SetFloat(plan, entry.FindPropertyRelative(nameof(MarketProfileConfig.ModeledCommodity.Scale)),
                        hasItemAssumptions ? NonnegativeFloat(row, "scale") : 0f, output);

                    void Write(string property, int value) =>
                        SetInt(plan, entry.FindPropertyRelative(property), value, output);
                }
            });
        }

        var equipment = tables["Лут оснащения NPC"].ToLookup(row => row.Need("assetPath"), StringComparer.Ordinal);
        var generated = tables["Создаваемый лут NPC"].ToLookup(row => row.Need("assetPath"), StringComparer.Ordinal);
        var lootPaths = equipment.Select(group => group.Key).Union(generated.Select(group => group.Key), StringComparer.Ordinal).ToArray();
        if (lootPaths.Length != 80)
            throw new InvalidDataException("Ожидаются 80 таблиц лута NPC.");
        foreach (string path in lootPaths)
        {
            CheckPath(path);
            var equipmentRows = equipment[path].OrderBy(row => row.Int("component")).ThenBy(row => row.Int("slot")).ToArray();
            var generatedRows = generated[path].OrderBy(row => row.Int("kind"))
                .ThenBy(row => row.Need("item_id"), StringComparer.Ordinal).ToArray();
            var rows = equipmentRows.Concat(generatedRows).ToArray();
            string id = rows[0].Need("id");
            if (rows.Any(row => row.Need("id") != id || row.Need("actor_id") + "_loot" != id || row.Int("damage_percent") != 100))
                throw new InvalidDataException(rows[0].Context + ": неверный ID или порог смертельного лута.");
            var asset = LoadBalanceAsset<NpcLootTableConfig>(path, id);
            var items = generatedRows.Select(row => row.Need("item_id") == "-" ? null : ResolveItem(row.Need("item_id"))).ToArray();
            const string field = nameof(NpcLootTableConfig.ModeledDeathLoot);
            add(asset, new[] { field }, (plan, output) =>
            {
                var rule = Prop(plan.SO, field);
                SetInt(plan, rule.FindPropertyRelative(nameof(NpcLootTriggerRule.DamageThresholdPercent)), 100, output);
                var chances = rule.FindPropertyRelative(nameof(NpcLootTriggerRule.Equipment));
                Size(plan, chances, equipmentRows.Length, output);
                for (int i = 0; i < equipmentRows.Length; i++)
                {
                    var row = equipmentRows[i];
                    var entry = chances.GetArrayElementAtIndex(i);
                    int component = row.Int("component");
                    int slot = row.Int("slot");
                    if (component < 0 || component > 1 || slot < 0 ||
                        slot >= (component == 1 ? ShipLoadoutRules.ComponentSlots : ShipLoadoutRules.WeaponSlots))
                        throw new InvalidDataException(row.Context + ": недопустимый слот лута.");
                    SetInt(plan, entry.FindPropertyRelative(nameof(NpcLootEquipmentChance.IsComponent)), component, output);
                    SetInt(plan, entry.FindPropertyRelative(nameof(NpcLootEquipmentChance.SlotIndex)), slot, output);
                    SetFloat(plan, entry.FindPropertyRelative(nameof(NpcLootEquipmentChance.ChancePercent)), Chance(row), output);
                }
                var drops = rule.FindPropertyRelative(nameof(NpcLootTriggerRule.Generated));
                Size(plan, drops, generatedRows.Length, output);
                for (int i = 0; i < generatedRows.Length; i++)
                {
                    var row = generatedRows[i];
                    var entry = drops.GetArrayElementAtIndex(i);
                    int kind = row.Int("kind");
                    int minimum = row.Int("min");
                    int maximum = row.Int("max");
                    if (minimum < 1 || maximum < minimum ||
                        kind != (int)NpcLootGeneratedKind.Item && kind != (int)NpcLootGeneratedKind.Credits &&
                        kind != (int)NpcLootGeneratedKind.Diamonds ||
                        (kind == (int)NpcLootGeneratedKind.Item) != (items[i] != null))
                        throw new InvalidDataException(row.Context + ": недопустимый тип, количество или ссылка лута.");
                    SetInt(plan, entry.FindPropertyRelative(nameof(NpcLootGeneratedEntry.Kind)), kind, output);
                    SetRef(plan, entry.FindPropertyRelative(nameof(NpcLootGeneratedEntry.Item)), items[i], output);
                    SetInt(plan, entry.FindPropertyRelative(nameof(NpcLootGeneratedEntry.MinAmount)), minimum, output);
                    SetInt(plan, entry.FindPropertyRelative(nameof(NpcLootGeneratedEntry.MaxAmount)), maximum, output);
                    SetFloat(plan, entry.FindPropertyRelative(nameof(NpcLootGeneratedEntry.ChancePercent)), Chance(row), output);
                }
            });
        }
        report.Add("BLOCK04: 1200 строк кандидатов рынка и 930 строк кандидатов добычи привязаны к существующим профилям и таблицам NPC.");

        float Chance(Row row)
        {
            float value = NonnegativeFloat(row, "chance_percent");
            if (value > 100f)
                throw new InvalidDataException(row.Context + ": шанс превышает 100%.");
            return value;
        }
    }

    static void WriteScienceLevels(Plan plan, List<Row> rows, Report report)
    {
        var source = rows.ToDictionary(row => ReadBalanceLevel(row, "galaxy_level"));
        var entries = Prop(plan.SO, nameof(GalaxyConfig.ModeledScienceByGalaxyLevel));
        Size(plan, entries, source.Count, report);
        for (int level = 1; level <= source.Count; level++)
        {
            var row = source[level];
            var entry = entries.GetArrayElementAtIndex(level - 1);
            float reduction = NonnegativeFloat(row, "duration_reduction");
            if (reduction > 1f)
                throw new InvalidDataException(row.Context + ": сокращение времени превышает 100%.");
            SetInt(plan, entry.FindPropertyRelative(nameof(GalaxyConfig.ScienceBalanceLevel.GalaxyLevel)), level, report);
            SetFloat(plan, entry.FindPropertyRelative(nameof(GalaxyConfig.ScienceBalanceLevel.PowerProxy)),
                NonnegativeFloat(row, "power_proxy"), report);
            SetFloat(plan, entry.FindPropertyRelative(nameof(GalaxyConfig.ScienceBalanceLevel.DurationReduction)), reduction, report);
        }
    }

    static void WriteWearAndLootRules(Plan plan, Dictionary<string, List<Row>> tables, Report report)
    {
        var wear = Prop(plan.SO, nameof(GalaxyConfig.ModeledWearRules));
        var wearRows = tables["WearRules"];
        Size(plan, wear, wearRows.Count, report);
        for (int i = 0; i < wearRows.Count; i++)
        {
            var row = wearRows[i];
            var entry = wear.GetArrayElementAtIndex(i);
            WriteText(entry.FindPropertyRelative(nameof(GalaxyConfig.WearBalanceRule.EquipmentType)), row.Need("type"));
            WriteText(entry.FindPropertyRelative(nameof(GalaxyConfig.WearBalanceRule.Unit)), row.Need("unit"));
            WriteText(entry.FindPropertyRelative(nameof(GalaxyConfig.WearBalanceRule.Trigger)), row.Need("trigger"));
            bool hasBase = row.Get("base_L1").Length != 0;
            SetInt(plan, entry.FindPropertyRelative(nameof(GalaxyConfig.WearBalanceRule.HasBaseResource)), hasBase ? 1 : 0, report);
            SetFloat(plan, entry.FindPropertyRelative(nameof(GalaxyConfig.WearBalanceRule.BaseResource)),
                hasBase ? NonnegativeFloat(row, "base_L1") : 0f, report);
        }

        var levels = tables["WearLevel"].ToDictionary(row => ReadBalanceLevel(row, "level"));
        var multipliers = Prop(plan.SO, nameof(GalaxyConfig.ModeledWearResourceByLevel));
        Size(plan, multipliers, levels.Count, report);
        for (int level = 1; level <= levels.Count; level++)
            SetFloat(plan, multipliers.GetArrayElementAtIndex(level - 1), NonnegativeFloat(levels[level], "resource_multiplier"), report);

        var loot = Prop(plan.SO, nameof(GalaxyConfig.ModeledLootRules));
        var lootRows = tables["LootRules"];
        Size(plan, loot, lootRows.Count, report);
        for (int i = 0; i < lootRows.Count; i++)
        {
            var row = lootRows[i];
            var entry = loot.GetArrayElementAtIndex(i);
            WriteText(entry.FindPropertyRelative(nameof(GalaxyConfig.LootBalanceRule.Rule)), row.Need("rule"));
            var values = entry.FindPropertyRelative(nameof(GalaxyConfig.LootBalanceRule.Values));
            int count = row.Get("value_3").Length != 0 ? 3 : row.Get("value_2").Length != 0 ? 2 : 1;
            Size(plan, values, count, report);
            for (int j = 0; j < count; j++)
                SetFloat(plan, values.GetArrayElementAtIndex(j), NonnegativeFloat(row, $"value_{j + 1}"), report);
        }

        void WriteText(SerializedProperty target, string value)
        {
            if (target.stringValue == value)
                return;
            plan.Changed = true;
            report.Add($"UPDATE {plan.Path} {target.propertyPath}: {target.stringValue} -> {value}");
            target.stringValue = value;
        }
    }

    static void AddStationPaymentPlan(StationPaymentOptionsConfig asset, IEnumerable<Row> rows,
        string prefix, Action<BaseConfig, string[], Action<Plan, Report>> add)
    {
        var amounts = rows.Select(row => new[] { BalanceInteger(row, prefix + "_cr"),
            BalanceInteger(row, prefix + "_astr"), BalanceInteger(row, prefix + "_diamond") }).ToArray();
        if (amounts.Any(row => !row.SequenceEqual(amounts[0])) || amounts[0].Any(amount => amount <= 0))
            throw new InvalidDataException("Разные или нулевые суммы в тарифе станции: " + rows.First().Context);
        add(asset, new[] { nameof(StationPaymentOptionsConfig.Options) }, (plan, output) =>
        {
            var options = Prop(plan.SO, nameof(StationPaymentOptionsConfig.Options));
            var resources = new HashSet<int>();
            for (int i = 0; i < options.arraySize; i++)
            {
                var costs = options.GetArrayElementAtIndex(i).FindPropertyRelative(nameof(StationPaymentOption.Costs));
                for (int j = 0; j < costs.arraySize; j++)
                {
                    var cost = costs.GetArrayElementAtIndex(j);
                    int resource = cost.FindPropertyRelative(nameof(StationPaymentCost.Resource)).intValue;
                    if (resource < 0 || resource >= amounts[0].Length || !resources.Add(resource))
                        throw new InvalidDataException("Неоднозначный тариф станции: " + plan.Path);
                    SetInt(plan, cost.FindPropertyRelative(nameof(StationPaymentCost.Amount)), amounts[0][resource], output);
                }
            }
            if (resources.Count != amounts[0].Length)
                throw new InvalidDataException("В тарифе отсутствуют ожидаемые валюты: " + plan.Path);
        });
    }

    static void CheckMissionRewardBasis(List<Row> eventRates, List<Row> rewards, Report report)
    {
        var byLevel = eventRates.ToDictionary(row => ReadBalanceLevel(row, "level"));
        if (byLevel.Count != 10)
            throw new InvalidDataException("EventRates блока 04 должен содержать уровни 1–10.");
        var columns = new (string Rate, string Reward)[]
        {
            ("mission_cr", "B04 mission"), ("exploration_cr", "B04 exploration"), ("kill_cr", "B04 kill")
        };
        int matched = 0;
        foreach (var row in rewards)
        {
            int level = ReadBalanceLevel(row, "Уровень");
            var rate = byLevel[level];
            foreach (var column in columns)
            {
                var input = decimal.Parse(rate.Need(column.Rate), NumberStyles.Float, CultureInfo.InvariantCulture);
                var derivedInput = decimal.Parse(row.Need(column.Reward), NumberStyles.Float, CultureInfo.InvariantCulture);
                if (input != derivedInput)
                    report.Error($"{row.Context} ({column.Reward}): {derivedInput} отличается от {rate.Context} ({column.Rate}): {input}.");
                else
                    matched++;
            }
        }
        report.Add($"Блок 05: исходные нормы наград из EventRates совпали: {matched}/{rewards.Count * columns.Length}.");
    }

    static void BuildMissionPlans(Dictionary<string, List<Row>> tables, Dictionary<string, string> snapshot,
        Action<BaseConfig, string[], Action<Plan, Report>> add, Report report)
    {
        var asset = (MissionGameplayConfig)ProductiveRuntimeTarget(5, snapshot);
        var parameters = tables["B05 Параметры"].ToDictionary(row => row.Need("Параметр"));
        var levels = tables["B05 Награды"].OrderBy(row => row.Int("Уровень")).ToArray();
        if (!levels.Select(row => row.Int("Уровень")).SequenceEqual(Enumerable.Range(1, 10)))
            throw new InvalidDataException("Награды миссий должны покрывать L1–L10.");
        var columns = new (string Field, string Column)[]
        {
            (nameof(MissionLevelRewards.Delivery), "Delivery"),
            (nameof(MissionLevelRewards.Recon), "Recon"),
            (nameof(MissionLevelRewards.DefensePerEnemy), "Defense / NPC"),
            (nameof(MissionLevelRewards.LiberationPerEnemy), "Liberation / NPC"),
            (nameof(MissionLevelRewards.RouteOpen), "RouteOpen"),
            (nameof(MissionLevelRewards.RouteUpgrade), "RouteUpgrade")
        };
        var scalarFields = new Dictionary<string, string>
        {
            [nameof(MissionGameplayConfig.RewardResearchPerLevel)] = "Research reward",
            [nameof(MissionGameplayConfig.RewardResearchCap)] = "Research cap",
            [nameof(MissionGameplayConfig.ModeledCargoBaseMultiplier)] = "Cargo base",
            [nameof(MissionGameplayConfig.ModeledCargoLoadMultiplier)] = "Cargo slope",
            [nameof(MissionGameplayConfig.ModeledVipMissionRewardMultiplier)] = "VIP missions/combat",
            [nameof(MissionGameplayConfig.ModeledVipRouteRewardMultiplier)] = "VIP routes",
            [nameof(MissionGameplayConfig.ModeledDefenseLootShare)] = "Defense loot",
            [nameof(MissionGameplayConfig.ModeledLiberationLootShare)] = "Liberation loot"
        };
        add(asset, scalarFields.Keys.Concat(new[] { nameof(MissionGameplayConfig.BalanceRewards),
            nameof(MissionGameplayConfig.MissionModelParameters) }).ToArray(), (plan, output) =>
        {
            var rewards = Prop(plan.SO, nameof(MissionGameplayConfig.BalanceRewards));
            Size(plan, rewards, levels.Length, output);
            for (int i = 0; i < levels.Length; i++)
            foreach (var column in columns)
                SetInt(plan, rewards.GetArrayElementAtIndex(i).FindPropertyRelative(column.Field),
                    BalanceInteger(levels[i], column.Column), output);
            foreach (var field in scalarFields)
                SetFloat(plan, Prop(plan.SO, field.Key), NonnegativeFloat(parameters[field.Value], "Значение"), output);
            WriteModeledParameters(plan, nameof(MissionGameplayConfig.MissionModelParameters),
                tables[ModeledParametersSheet], 80, output);
        });
        report.Add("Блок 05: дополнительные параметры миссий и исследований записываются в MissionGameplayConfig.");
    }

    static void BuildOpeningPlans(Dictionary<string, List<Row>> tables, Dictionary<string, string> snapshot,
        Action<BaseConfig, string[], Action<Plan, Report>> add, Report report)
    {
        var config = (NewGameConfig)ProductiveRuntimeTarget(7, snapshot);
        var start = tables["NewGameConfig"].ToDictionary(row => row.Need("Параметр"));
        var funding = tables["TutorialFunding"].ToDictionary(row => row.Need("Параметр"));
        var completion = tables["TutorialCompletion"].ToDictionary(row => row.Need("Параметр"));
        var values = new Dictionary<string, int>
        {
            [nameof(NewGameConfig.UseOpeningBalance)] = 1,
            [nameof(NewGameConfig.StartFuel)] = BalanceInteger(start["Fuel"], "Значение"),
            [nameof(NewGameConfig.StartCredit)] = BalanceInteger(start["Credits"], "Значение"),
            [nameof(NewGameConfig.StartDiamonds)] = BalanceInteger(start["Diamonds"], "Значение"),
            [nameof(NewGameConfig.RangerCreditReward)] = BalanceInteger(funding["E02"], "Значение"),
            [nameof(NewGameConfig.RangerDiamondReward)] = BalanceInteger(funding["Алмазы"], "Значение"),
            [nameof(NewGameConfig.RangerAstraliteReward)] = BalanceInteger(funding["Астралиты"], "Значение"),
            [nameof(NewGameConfig.TutorialCompletionCredits)] = BalanceInteger(completion["E08"], "Значение"),
            [nameof(NewGameConfig.TutorialCompletionDiamonds)] = BalanceInteger(completion["Алмазы"], "Значение"),
            [nameof(NewGameConfig.TutorialCompletionAstralites)] = BalanceInteger(completion["Астралиты"], "Значение"),
            [nameof(NewGameConfig.TutorialFoodPrice)] = BalanceInteger(tables["TutorialPrices"].Single(), "Цена")
        };
        if (values[nameof(NewGameConfig.TutorialFoodPrice)] <= 0 || config.TradeCommodity == null)
            throw new InvalidDataException("Нет действующей цены или товара для учебной сделки.");
        float hull = BalanceInteger(start["HullDurability"], "Значение") / 100f;
        if (hull <= 0f || hull > 1f)
            throw new InvalidDataException("Недопустимая стартовая прочность корпуса.");
        var tutorialEquipment = tables["TutorialEquipment"].ToDictionary(row =>
            row.Need("Предмет") == "Корпус" ? "Корпус рейнджера" : row.Need("Предмет"));
        var bindings = tables["Привязки учебного комплекта"].ToDictionary(row => row.Need("item"));
        if (!bindings.Keys.ToHashSet().SetEquals(tutorialEquipment.Keys))
            throw new InvalidDataException("Состав привязок учебного комплекта отличается от TutorialEquipment.");
        var knownEquipment = new Dictionary<string, BaseConfig>(StringComparer.Ordinal);
        foreach (var binding in bindings)
        {
            var row = binding.Value;
            string path = row.Need("assetPath");
            CheckPath(path);
            var asset = LoadBalanceAsset<BaseConfig>(path, row.Need("id"));
            string declaredStage = tutorialEquipment[binding.Key].Need("Момент");
            string stage = row.Need("stage");
            if (!(asset is HullConfig || asset is ShipEquipmentConfig || asset is WeaponConfig) ||
                (declaredStage == "Обучение" ? !System.Text.RegularExpressions.Regex.IsMatch(stage, "^E0[2-8]$") : stage != declaredStage))
                throw new InvalidDataException(row.Context + ": неизвестный этап выдачи или тип ассета.");
            if (!snapshot.ContainsKey(path))
                Capture(path, snapshot);
            knownEquipment.Add(binding.Key, asset);
        }
        var weaponSource = tutorialEquipment["Лазер"];
        var weaponBinding = bindings["Лазер"];
        const string rewardField = nameof(NewGameConfig.E02WeaponReward);
        if (!(knownEquipment["Лазер"] is WeaponConfig rewardWeapon) ||
            rewardWeapon.WeaponType != WeaponType.Laser || rewardWeapon.Level != weaponSource.Int("Уровень") ||
            weaponBinding.Need("stage") != "E02" || weaponSource.Need("Asset ID") != rewardWeapon.Id ||
            weaponSource.Need("Asset path") != weaponBinding.Need("assetPath") ||
            weaponSource.Need("Unity field") != nameof(NewGameConfig) + "." + rewardField)
            throw new InvalidDataException(weaponSource.Context + ": неверный ID, тип, уровень или назначение лазера E02.");
        var equipment = tables["B07 Комплектация"].Where(row => row.Need("Предмет") != "ИТОГО")
            .Select(row => new NewGameConfig.OpeningEquipmentBalance
            {
                ItemName = row.Need("Предмет"),
                EquipmentAsset = knownEquipment[row.Need("Предмет")],
                GrantStage = bindings[row.Need("Предмет")].Need("stage"),
                PriceCredits = BalanceInteger(row, "Цена L1, кр."),
                StartCount = BalanceInteger(row, "На старте"),
                TutorialCompletionCount = BalanceInteger(row, "После E08"),
                FullRepairCredits = BalanceInteger(row, "Ремонт 100%")
            }).ToArray();
        if (equipment.Length != 9)
            throw new InvalidDataException("Блок 07 должен содержать девять строк комплектации и строку ИТОГО.");
        var openingRules = tables["Условия старта и завершения"].ToLookup(row => row.Need("phase"), StringComparer.Ordinal);
        if (openingRules.Count != 2 || openingRules["Start"].Count() != 14 || openingRules["Completion"].Count() != 8)
            throw new InvalidDataException("Условия обучения должны содержать 14 параметров старта и восемь завершения.");
        add(config, values.Keys.Concat(new[] { nameof(NewGameConfig.OpeningHullFraction),
            nameof(NewGameConfig.OpeningEquipment), nameof(NewGameConfig.OpeningModelParameters),
            nameof(NewGameConfig.ModeledStart), nameof(NewGameConfig.ModeledCompletion), rewardField }).ToArray(), (plan, output) =>
        {
            SetRef(plan, Prop(plan.SO, rewardField), rewardWeapon, output);
            foreach (var value in values)
                SetInt(plan, Prop(plan.SO, value.Key), value.Value, output);
            SetFloat(plan, Prop(plan.SO, nameof(NewGameConfig.OpeningHullFraction)), hull, output);
            WriteModeledParameters(plan, nameof(NewGameConfig.OpeningModelParameters),
                tables[ModeledParametersSheet], 120, output);
            WriteModeledScalars(plan, nameof(NewGameConfig.ModeledStart), openingRules["Start"], output);
            WriteModeledScalars(plan, nameof(NewGameConfig.ModeledCompletion), openingRules["Completion"], output);
            var entries = Prop(plan.SO, nameof(NewGameConfig.OpeningEquipment));
            Size(plan, entries, equipment.Length, output);
            for (int i = 0; i < equipment.Length; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                var model = equipment[i];
                var name = entry.FindPropertyRelative(nameof(NewGameConfig.OpeningEquipmentBalance.ItemName));
                if (name.stringValue != model.ItemName)
                {
                    plan.Changed = true;
                    output.Add($"UPDATE {plan.Path} {name.propertyPath}: {name.stringValue} -> {model.ItemName}");
                    name.stringValue = model.ItemName;
                }
                SetInt(plan, entry.FindPropertyRelative(nameof(NewGameConfig.OpeningEquipmentBalance.PriceCredits)), model.PriceCredits, output);
                SetRef(plan, entry.FindPropertyRelative(nameof(NewGameConfig.OpeningEquipmentBalance.EquipmentAsset)), model.EquipmentAsset, output);
                var stage = entry.FindPropertyRelative(nameof(NewGameConfig.OpeningEquipmentBalance.GrantStage));
                if (stage.stringValue != model.GrantStage)
                {
                    plan.Changed = true;
                    output.Add($"UPDATE {plan.Path} {stage.propertyPath}: {stage.stringValue} -> {model.GrantStage}");
                    stage.stringValue = model.GrantStage;
                }
                SetInt(plan, entry.FindPropertyRelative(nameof(NewGameConfig.OpeningEquipmentBalance.StartCount)), model.StartCount, output);
                SetInt(plan, entry.FindPropertyRelative(nameof(NewGameConfig.OpeningEquipmentBalance.TutorialCompletionCount)), model.TutorialCompletionCount, output);
                SetInt(plan, entry.FindPropertyRelative(nameof(NewGameConfig.OpeningEquipmentBalance.FullRepairCredits)), model.FullRepairCredits, output);
            }
        });

        var reward = tables["TutorialRewards"].Single(row => row.Need("Эпизод") == "E03");
        string amount = reward.Need("Награда").Split(' ')[0];
        if (!int.TryParse(amount, NumberStyles.None, CultureInfo.InvariantCulture, out int credits) || credits <= 0)
            throw new InvalidDataException(reward.Context + ": не распознана награда E03.");
        add(config.FirstDeliveryTemplate, new[] { "creditRewardMin", "creditRewardMax" }, (plan, output) =>
        {
            SetInt(plan, Prop(plan.SO, "creditRewardMin"), credits, output);
            SetInt(plan, Prop(plan.SO, "creditRewardMax"), credits, output);
        });
        report.Add("Блок 07: параметры обучения и девять привязок комплекта записываются в NewGameConfig.");
    }

    static int BalanceInteger(Row row, string field)
    {
        if (!decimal.TryParse(row.Need(field), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal amount) ||
            amount < 0 || amount > int.MaxValue)
            throw new InvalidDataException(row.Context + ": недопустимое значение " + field);
        return (int)Math.Round(amount, MidpointRounding.AwayFromZero);
    }

    static readonly Dictionary<(string Branch, string Title), ResearchUpgrade> NewResearchIds = new()
    {
        [("Военные", "Манёвренность корабля")] = ResearchUpgrade.MilitaryShipManeuverability,
        [("Наука", "Форсирование двигателей")] = ResearchUpgrade.ScienceEngineBoost,
        [("Наука", "Дальность перелёта")] = ResearchUpgrade.ScienceJumpRange,
        [("Наука", "Вместимость топливных баков")] = ResearchUpgrade.ScienceFuelTankCapacity,
        [("Наука", "Усиление радаров")] = ResearchUpgrade.ScienceRadarBoost,
        [("Наука", "Эффективность ремонтных дроидов")] = ResearchUpgrade.ScienceRepairDroidEfficiency,
        [("Наука", "Усиление захвата")] = ResearchUpgrade.ScienceTractorCapacity,
        [("Наука", "Дальнобойность захвата")] = ResearchUpgrade.ScienceTractorRange,
        [("Наука", "Ускорение захвата")] = ResearchUpgrade.ScienceTractorSpeed
    };

    static readonly Dictionary<string, string> ResearchBranchIds = new(StringComparer.Ordinal)
    {
        ["Военные"] = "research_branch_military",
        ["Наука"] = "research_branch_science",
        ["Торговля"] = "research_branch_trade",
        ["Миссии"] = "research_branch_missions",
        ["Рейнджеры"] = "research_branch_ranger_base"
    };

    static void RunResearchBalance(string name, string dryKey, bool preview, bool validate, Report report)
    {
        string source = FindSource(name, report);
        if (source == null)
            return;

        string head = Head(report);
        string sourceHash = Hash(source);
        var sources = new Dictionary<string, string> { [source] = sourceHash };
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        var protectedFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        var tree = (ResearchTreeConfig)ProductiveRuntimeTarget(6, protectedFiles);
        var branches = tree.Branches.ToDictionary(branch => branch.Id, StringComparer.Ordinal);
        var tables = new Dictionary<string, List<Row>>();
        using (var book = new Book(source))
        {
            tables.Add(ModeledParametersSheet, book.Read(ModeledParametersSheet));
            foreach (var table in ProductiveTables(6))
            {
                var rows = book.Read(table.Name, cachedColumns: table.CachedColumns);
                if (rows.Count != table.Count)
                    throw new InvalidDataException($"{table.Name}: ожидалось {table.Count} строк, найдено {rows.Count}.");
                tables.Add(table.Name, rows);
            }
        }
        CheckProductiveResearch(6, tables, report);

        var plans = new List<Plan>();
        var draftBranches = new List<ResearchBranchConfig>();
        ResearchTreeConfig draftTree = null;
        try
        {
            var rowsByBranch = tables["B06 ResearchNodes"].GroupBy(row => row.Need("branch"))
                .ToDictionary(group => ResearchBranchIds[group.Key], group => group.ToArray());
            if (!branches.Keys.ToHashSet().SetEquals(rowsByBranch.Keys))
                throw new InvalidDataException("Состав веток в дереве исследований отличается от книги блока 06.");

            var prices = tables["B06 ResearchPrices"].ToDictionary(
                row => (row.Need("branch"), row.Need("name"), row.Int("target_level")));
            var accelerationCosts = tables["Алмазы за ускорение"].ToDictionary(
                row => (row.Need("branch"), row.Need("name"), row.Int("target_level")));
            if (!prices.Keys.ToHashSet().SetEquals(accelerationCosts.Keys))
                throw new InvalidDataException("Стоимость ускорения должна быть задана для каждого оплачиваемого уровня исследования.");
            int mappedCosts = 0;
            var duration = tables["B06 ResearchDuration"].ToDictionary(
                row => (row.Need("Название"), row.Int("Уровень")));
            var effects = tables["B06 ResearchEffects"].ToDictionary(
                row => (row.Need("Название"), row.Int("Уровень")));
            var dependencies = tables["B06 ResearchDependencies"].ToDictionary(row => row.Need("Название"));

            foreach (var branch in tree.Branches)
            {
                string path = AssetDatabase.GetAssetPath(branch);
                CheckPath(path);
                if (EditorUtility.IsDirty(branch))
                    throw new InvalidOperationException("Сохраните изменения ветки перед импортом: " + path);
                Capture(path, targets);

                var draft = UnityEngine.Object.Instantiate(branch);
                draftBranches.Add(draft);
                var nodes = draft.Nodes.ToDictionary(node => node.Upgrade);
                var mapped = new HashSet<ResearchUpgrade>();
                foreach (var row in rowsByBranch[branch.Id])
                {
                    var key = (row.Need("branch"), row.Need("name"));
                    bool newBinding = row.Get("source_id").Length == 0;
                    var upgrade = newBinding ? NewResearchIds[key] : (ResearchUpgrade)row.Int("source_id");
                    if (!mapped.Add(upgrade))
                        throw new InvalidDataException(row.Context + ": повтор ID исследования.");

                    int max = row.Int("max_level");
                    int starting = row.Int("start_level");
                    if (max < 1 || max > 10 || starting < 0 || starting > max)
                        throw new InvalidDataException(row.Context + ": недопустимые уровни.");

                    if (!nodes.TryGetValue(upgrade, out var node))
                    {
                        if (!newBinding || nodes.Values.Any(existing => existing.Title == key.Item2))
                            throw new InvalidDataException(row.Context + ": не найден однозначный игровой узел.");
                        node = new ResearchNode { Upgrade = upgrade, Title = key.Item2, MaxLevel = max };
                        node.Levels = Enumerable.Range(1, max).Select(level => new ResearchNodeLevel { Level = level }).ToArray();
                        nodes.Add(upgrade, node);
                        report.Add($"ADD NODE {branch.Id}: {node.Title} ({(int)upgrade})");
                    }
                    if (node.Title != key.Item2 || node.MaxLevel != max)
                        throw new InvalidDataException(row.Context + ": название или максимальный уровень отличаются от игрового узла.");

                    node.StartingLevel = starting;
                    foreach (var level in node.Levels)
                    {
                        if (prices.TryGetValue((key.Item1, key.Item2, level.Level), out var price))
                        {
                            var time = duration[(node.Title, level.Level)];
                            var acceleration = accelerationCosts[(key.Item1, key.Item2, level.Level)];
                            int previous = level.FullAccelerationDiamondCost;
                            level.FullAccelerationDiamondCost = acceleration.Int("full_acceleration_diamonds");
                            if (level.FullAccelerationDiamondCost <= 0)
                                throw new InvalidDataException(acceleration.Context + ": стоимость полного ускорения должна быть положительной.");
                            if (previous != level.FullAccelerationDiamondCost)
                                report.Add($"UPDATE {path} {acceleration.Context}: {node.Title} L{level.Level}, алмазы за ускорение {previous} -> {level.FullAccelerationDiamondCost}.");
                            mappedCosts++;
                            level.PaymentOptions = ResearchBalancePayments(price, time);
                            level.ModeledDurationSecondsAtMaxAcceleration =
                                NonnegativeFloat(time, "Секунды при L10 ускорения");
                            if (level.ModeledDurationSecondsAtMaxAcceleration > NonnegativeFloat(time, "Секунды"))
                                throw new InvalidDataException(time.Context + ": ускорение увеличивает время исследования.");
                        }
                        else
                        {
                            level.PaymentOptions = Array.Empty<StationPaymentOption>();
                            level.ModeledDurationSecondsAtMaxAcceleration = 0f;
                            level.FullAccelerationDiamondCost = 0;
                        }
                        var effect = effects[(node.Title, level.Level)];
                        string fractionValue = effect.Get("Доля эффекта");
                        level.HasModeledEffectFraction = fractionValue.Length != 0;
                        if (level.HasModeledEffectFraction &&
                            (!float.TryParse(fractionValue, NumberStyles.Float, CultureInfo.InvariantCulture, out level.ModeledEffectFraction) ||
                             !float.IsFinite(level.ModeledEffectFraction)))
                            throw new InvalidDataException(effect.Context + ": недопустимая доля эффекта.");
                        if (!level.HasModeledEffectFraction)
                            level.ModeledEffectFraction = 0f;
                        var dependency = dependencies[node.Title];
                        level.HasModeledDependency = dependency.Get("Требуемый ID").Length != 0;
                        level.ModeledDependency = level.HasModeledDependency ? (ResearchUpgrade)dependency.Int("Требуемый ID") : default;
                        level.ModeledDependencyLevel = !level.HasModeledDependency ? 0 :
                            string.Equals(dependency.Get("Уровень"), "same", StringComparison.OrdinalIgnoreCase)
                                ? level.Level
                                : ReadBalanceLevel(dependency, "Уровень");
                        if (newBinding)
                        {
                            float fraction = level.ModeledEffectFraction;
                            level.EffectDescription = (fraction * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%";
                            level.Effects = new[] { new ResearchEffectValue
                            {
                                Parameter = upgrade.ToString(), Value = fraction, Unit = "доля"
                            } };
                            if (dependency.Get("Требуемый ID").Length != 0)
                                level.Dependencies = new[] { new ResearchDependency
                                {
                                    Upgrade = level.ModeledDependency,
                                    RequiredLevel = level.ModeledDependencyLevel
                                } };
                        }
                    }
                }
                if (!mapped.SetEquals(nodes.Keys))
                    throw new InvalidDataException("В ветке есть узлы без соответствия в Excel: " + branch.Id);
                draft.Nodes = nodes.Values.ToArray();
                var plan = new Plan
                {
                    Asset = branch, Id = branch.Id, Path = path, SO = new SerializedObject(branch),
                    BindingFields = new[] { nameof(ResearchBranchConfig.Nodes) },
                    PrepareBinding = (entry, output) =>
                    {
                        using var expected = new SerializedObject(draft);
                        var expectedNodes = Prop(expected, nameof(ResearchBranchConfig.Nodes));
                        var actualNodes = Prop(entry.SO, nameof(ResearchBranchConfig.Nodes));
                        entry.Changed = !SerializedProperty.DataEquals(actualNodes, expectedNodes);
                        if (!entry.Changed)
                            return;
                        output.Add("UPDATE " + entry.Path);
                        entry.SO.CopyFromSerializedProperty(expectedNodes);
                    }
                };
                plans.Add(plan);
                Prepare(plan, null, report);
            }
            if (mappedCosts != accelerationCosts.Count)
                throw new InvalidDataException($"Для стоимости ускорения сопоставлено {mappedCosts} из {accelerationCosts.Count} уровней.");
            report.Add($"BLOCK06: покрытие стоимости полного ускорения — {mappedCosts}/{accelerationCosts.Count} уровней.");

            draftTree = UnityEngine.Object.Instantiate(tree);
            draftTree.Branches = draftBranches.ToArray();
            foreach (string error in ResearchRules.Errors(draftTree).Distinct())
                report.Error(error);

            string treePath = AssetDatabase.GetAssetPath(tree);
            foreach (string path in new[] { treePath, treePath + ".meta" })
            {
                targets.Add(path, protectedFiles[path]);
                protectedFiles.Remove(path);
            }
            const string modelField = nameof(ResearchTreeConfig.ResearchModelParameters);
            var treePlan = new Plan
            {
                Asset = tree, Path = treePath, Id = tree.Id, SO = new SerializedObject(tree),
                BindingFields = new[] { modelField },
                PrepareBinding = (entry, output) =>
                    WriteModeledParameters(entry, modelField, tables[ModeledParametersSheet], 1057, output)
            };
            plans.Add(treePlan);
            Prepare(treePlan, null, report);
            BuildStationModelPlans(tables, plans, targets, report);

            report.Updated = plans.Count(plan => plan.Changed);
            report.Same = plans.Count - report.Updated;
            string fingerprint = CreateFingerprintFromHashes(head, sourceHash, name, targets, protectedFiles);
            ComparePackageSources(sources, head, report);
            CompareSnapshot(targets, report);
            CompareSnapshot(protectedFiles, report);
            if (report.Errors != 0)
                return;
            if (preview)
            {
                EditorPrefs.SetString(dryKey, fingerprint);
                return;
            }
            if (validate)
            {
                foreach (var plan in plans.Where(plan => plan.Changed))
                    report.Error("Конфиг блока 06 отличается от Excel: " + plan.Path);
                return;
            }
            if (!CanApply(report, EditorPrefs.GetString(dryKey, ""), fingerprint) || report.Updated == 0)
                return;
            if (!EditorUtility.DisplayDialog("Применить блок 06",
                $"Обновить существующие конфиги исследований и станций: {report.Updated}?", "Применить", "Отмена"))
            {
                report.Add("CANCELLED — " + name);
                return;
            }

            ComparePackageSources(sources, head, report);
            CompareSnapshot(targets, report);
            CompareSnapshot(protectedFiles, report);
            foreach (var plan in plans.Where(plan => EditorUtility.IsDirty(plan.Asset)))
                report.Error("В конфиге есть несохранённые изменения: " + plan.Path);
            if (report.Errors != 0)
                return;

            EditorPrefs.DeleteKey(dryKey);
            string backup = Full("Library/StarFrontierBalanceReports/backup_Block06_" +
                DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            ApplyPlans(plans, targets, protectedFiles, backup, report, AssetDatabase.SaveAssetIfDirty);
        }
        finally
        {
            foreach (var plan in plans)
                plan.Dispose();
            if (draftTree != null)
                UnityEngine.Object.DestroyImmediate(draftTree);
            foreach (var branch in draftBranches)
                UnityEngine.Object.DestroyImmediate(branch);
        }
    }

    static void BuildStationModelPlans(Dictionary<string, List<Row>> tables, List<Plan> plans,
        Dictionary<string, string> targets, Report report)
    {
        var minutesByLevel = tables["B06 StationRecovery"].ToDictionary(row => ReadBalanceLevel(row, "Уровень"), row =>
        {
            float minutes = NonnegativeFloat(row, "Минут на 1%");
            if (minutes <= 0f || !Mathf.Approximately(minutes * 50f, NonnegativeFloat(row, "Минут на 50%")) ||
                !Mathf.Approximately(minutes * 90f, NonnegativeFloat(row, "Минут на 90%")))
                throw new InvalidDataException(row.Context + ": время восстановления 50% или 90% не совпадает с базовой нормой.");
            return minutes;
        });
        var stationRows = tables["B06 StationTypeConfig"].GroupBy(row => row.Need("assetPath")).ToArray();
        var populationByLevel = tables["B06 StationPopulation"].ToDictionary(row => ReadBalanceLevel(row, "Уровень"));
        var populationFields = new (string Field, string Column)[]
        {
            (nameof(StationLevelEffectsSettings.ModeledCivilianPopulationMultiplier), "Гражданские"),
            (nameof(StationLevelEffectsSettings.ModeledRangerPopulationMultiplier), "Рейнджеры"),
            (nameof(StationLevelEffectsSettings.ModeledMilitaryPopulationMultiplier), "Военные"),
            (nameof(StationLevelEffectsSettings.ModeledMilitarySpawnIntervalMultiplier), "Интервал военных")
        };
        if (stationRows.Length != 5)
            throw new InvalidDataException("Для восстановления блока 06 ожидаются пять типов станций.");
        var stationTypes = new HashSet<StationType>();
        foreach (var rows in stationRows)
        {
            string path = rows.Key;
            string id = rows.First().Need("id");
            CheckPath(path);
            var station = LoadBalanceAsset<StationTypeConfig>(path, id);
            if (!stationTypes.Add(station.StationType) || rows.Count() != 100 ||
                rows.Any(row => row.Need("id") != id) ||
                rows.Select(row => (ReadBalanceLevel(row, "galaxy_level"), ReadBalanceLevel(row, "station_level")))
                    .Distinct().Count() != 100)
                throw new InvalidDataException("Некорректное покрытие уровней станции в книге блока 06: " + path);
            Capture(path, targets);
            const string levelsField = nameof(StationTypeConfig.Levels);
            var plan = new Plan
            {
                Asset = station, Id = id, Path = path, SO = new SerializedObject(station),
                BindingFields = new[] { levelsField },
                PrepareBinding = (entry, output) =>
                {
                    var levels = Prop(entry.SO, levelsField);
                    var seen = new HashSet<int>();
                    for (int i = 0; i < levels.arraySize; i++)
                    {
                        var level = levels.GetArrayElementAtIndex(i);
                        int number = level.FindPropertyRelative(nameof(StationLevelEffectsSettings.Level)).intValue;
                        if (!seen.Add(number) || !minutesByLevel.TryGetValue(number, out float minutes))
                            throw new InvalidDataException("Дублированный или неизвестный уровень станции: " + path);
                        SetFloat(entry, level.FindPropertyRelative(nameof(StationLevelEffectsSettings.ModeledRecoveryMinutesPerPercent)),
                            minutes, output);
                        var population = populationByLevel[number];
                        foreach (var field in populationFields)
                        {
                            float multiplier = NonnegativeFloat(population, field.Column);
                            if (multiplier <= 0f)
                                throw new InvalidDataException(population.Context + ": нулевой множитель популяции или интервала.");
                            SetFloat(entry, level.FindPropertyRelative(field.Field), multiplier, output);
                        }
                    }
                    if (seen.Count != minutesByLevel.Count)
                        throw new InvalidDataException("Для станции не хватает одного или нескольких уровней: " + path);
                }
            };
            plans.Add(plan);
            Prepare(plan, null, report);
        }
        report.Add("BLOCK06: время восстановления 1% и множители популяции включены в план для 50 уровней станций.");
    }

    static StationPaymentOption[] ResearchBalancePayments(Row price, Row duration)
    {
        float seconds = float.Parse(duration.Need("Секунды"), CultureInfo.InvariantCulture);
        var payments = new[]
        {
            new StationPaymentOption
            {
                Id = "standard", DurationSeconds = seconds,
                Costs = new[]
                {
                    new StationPaymentCost { Resource = StationPaymentResource.Credits, Amount = price.Int("credits") },
                    new StationPaymentCost { Resource = StationPaymentResource.Astralites, Amount = price.Int("astralites") }
                }
            },
            new StationPaymentOption
            {
                Id = "diamonds", DurationSeconds = seconds,
                Costs = new[] { new StationPaymentCost { Resource = StationPaymentResource.Diamonds, Amount = price.Int("diamond_only") } }
            }
        };
        if (payments.Any(option => !option.TryCreateSnapshot(StationOperationKind.Upgrade, price.Int("target_level"), out _)))
            throw new InvalidDataException(price.Context + ": недопустимая оплата исследования.");
        return payments;
    }

    static BaseConfig ProductiveRuntimeTarget(int block, Dictionary<string, string> snapshot)
    {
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
                2 or 3 or 4 => Prop(data, "galaxyConfig").objectReferenceValue as GalaxyConfig,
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

    static void CheckProductiveTable(ProductiveTable spec, List<Row> rows,
        Dictionary<string, BaseConfig> linked, Dictionary<string, string> snapshot)
    {
        if (rows.Count != spec.Count)
            throw new InvalidDataException($"{spec.Name}: ожидалось {spec.Count} строк, найдено {rows.Count}.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            string key = string.Join("|", spec.Keys.Select(column => Uri.EscapeDataString(row.Need(column))));
            if (!keys.Add(key))
                throw new InvalidDataException(row.Context + ": повтор ключа " + key);
            if (spec.TargetType != null)
                ResolveProductiveTarget(row, spec.TargetType, linked, snapshot);
            if (spec.CachedColumns != null &&
                !(spec.AllowsBlankPriceCache && row.Need("availability") == "PRESERVE_L0"))
                foreach (string column in spec.CachedColumns)
                    row.Need(column);
        }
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


}
