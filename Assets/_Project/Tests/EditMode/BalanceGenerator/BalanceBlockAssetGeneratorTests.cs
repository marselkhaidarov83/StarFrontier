using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using static BalanceBlockAssetGenerator;

public sealed class BalanceBlockAssetGeneratorTests
{
    static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    string workDirectory;
    string assetFolder;

    [SetUp]
    public void SetUp()
    {
        workDirectory = Path.Combine(Path.GetTempPath(), "SFBalanceTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDirectory);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (assetFolder != null)
                Assert.That(AssetDatabase.DeleteAsset(assetFolder), Is.True, assetFolder);
        }
        finally
        {
            assetFolder = null;
            Directory.Delete(workDirectory, true);
        }
    }

    [Test]
    public void WorkbookReadsSharedAndInlineStringsAndRejectsFormulasInImportRows()
    {
        string file = WriteWorkbook("HullConfig",
            XmlRow(1, Inline("A1", "id"), Inline("B1", "MaximumHullMin")),
            XmlRow(2, new XElement(Spreadsheet + "c", new XAttribute("r", "A2"),
                new XAttribute("t", "s"), new XElement(Spreadsheet + "v", "0")),
                new XElement(Spreadsheet + "c", new XAttribute("r", "B2"), new XElement(Spreadsheet + "v", "125"))));
        using (var book = new Book(file))
        {
            Row row = book.Read("HullConfig").Single();
            Assert.That(row.Need("id"), Is.EqualTo("test_hull"));
            Assert.That(row.Int("MaximumHullMin"), Is.EqualTo(125));
        }

        string withFormula = WriteWorkbook("HullConfig", XmlRow(1, Inline("A1", "id")),
            XmlRow(2, Formula("A2")));
        using (var book = new Book(withFormula))
            Assert.That(Assert.Throws<Exception>(() => book.Read("HullConfig")).Message,
                Does.Contain("HullConfig!A2: formula"));
    }

    [Test]
    public void Block00WorkbookAllowsFormulaOnlyInTotalsFooter()
    {
        string file = WriteWorkbook("01 Типы",
            XmlRow(1, Inline("C1", "Тип конфига"), Inline("D1", "В GitHub, шт.")),
            XmlRow(2, Inline("C2", "HullConfig"), Inline("D2", "82")),
            XmlRow(3, Inline("C3", "ИТОГО"), Formula("D3")));
        using var book = new Book(file);
        var rows = book.Read("01 Типы");
        Assert.That(rows[0].Int("В GitHub, шт."), Is.EqualTo(82));
        Assert.That(rows[1].Get("В GitHub, шт."), Is.Empty);
    }

    [Test]
    public void WorkbookRejectsDuplicateHeaders()
    {
        string file = WriteWorkbook("HullConfig", XmlRow(1, Inline("A1", "id"), Inline("B1", "id")));
        using var book = new Book(file);
        Assert.That(Assert.Throws<Exception>(() => book.Read("HullConfig")).Message, Does.Contain("Duplicate headers"));
    }

    [TestCase("workbook")]
    [TestCase("manifest")]
    [TestCase("head")]
    [TestCase("asset")]
    [TestCase("meta")]
    [TestCase("protected")]
    public void ChangedInputsInvalidateDryRun(string changedInput)
    {
        string file = Path.Combine(workDirectory, "input.xlsx");
        string keep = Path.Combine(workDirectory, "protected.xlsx");
        File.WriteAllText(file, "input");
        File.WriteAllText(keep, "manifest");
        string head = "head";
        var targets = new Dictionary<string, string> { ["target.asset"] = "asset", ["target.asset.meta"] = "meta" };
        var protection = new Dictionary<string, string> { ["protected.asset"] = "protected" };
        string approved = CreateFingerprint(head, file, keep, targets, protection);
        Assert.That(CanApply(new Report(), approved, approved), Is.True);
        Assert.That(CanApply(new Report(), "", approved), Is.False);
        switch (changedInput)
        {
            case "workbook": File.AppendAllText(file, "updated"); break;
            case "manifest": File.AppendAllText(keep, "updated"); break;
            case "head": head = "new-head"; break;
            case "asset": targets["target.asset"] = "updated"; break;
            case "meta": targets["target.asset.meta"] = "updated"; break;
            case "protected": protection["protected.asset"] = "updated"; break;
        }

        var report = new Report();
        Assert.That(CanApply(report, approved, CreateFingerprint(head, file, keep, targets, protection)), Is.False);
        Assert.That(report.Errors, Is.EqualTo(1));
    }

    [Test]
    public void InvalidRangeBlocksApplyEvenWithMatchingFingerprint()
    {
        using var hull = NewHullPlan("hull", 125);
        hull.Row.Cells["MaximumHullMax"] = "100";
        var before = Snapshot(hull.Path);
        var report = Prepare(hull);

        Assert.That(report.Errors, Is.EqualTo(1));
        Assert.That(string.Join("\n", report.Lines), Does.Contain("invalid range"));
        Assert.That(CanApply(report, "matching", "matching"), Is.False);
        AssertSnapshot(before, hull.Path);
    }

    [Test]
    public void MissingEquipmentReferenceBlocksApply()
    {
        string path = EnsureAssetFolder() + "/group.asset";
        var group = ScriptableObject.CreateInstance<EquipmentGroupConfig>();
        AssetDatabase.CreateAsset(group, path);
        using var plan = new Plan
        {
            Path = path, Id = "group", Type = nameof(EquipmentGroupConfig),
            Asset = group, SO = new SerializedObject(group),
            Row = new Row
            {
                Context = "EquipmentGroupConfig!2",
                Cells = new Dictionary<string, string>
                {
                    ["Level"] = "1", ["owner"] = "ally", ["Engine"] = "missing_engine",
                    ["FuelTank"] = "", ["Radar"] = "", ["Scanner"] = "", ["RepairDroid"] = "",
                    ["Grabber"] = "", ["ShieldGenerator"] = ""
                }
            }
        };
        var before = Snapshot(path);
        var report = Prepare(plan);

        Assert.That(report.Errors, Is.EqualTo(1));
        Assert.That(string.Join("\n", report.Lines), Does.Contain("Unresolved exact ShipEquipmentConfig ID: missing_engine"));
        Assert.That(CanApply(report, "matching", "matching"), Is.False);
        string backupDirectory = Path.Combine(workDirectory, "invalid-plan-backup");
        ApplyPlans(new List<Plan> { plan }, before, new Dictionary<string, string>(), backupDirectory,
            report, _ => Assert.Fail("Invalid plan attempted to save an asset"));
        Assert.That(Directory.Exists(backupDirectory), Is.False);
        AssertSnapshot(before, path);
    }

    [Test]
    public void ValidateReportsDifferenceAndLeavesAssetAndMetaUnchanged()
    {
        using var hull = NewHullPlan("hull", 125);
        var before = Snapshot(hull.Path);
        var report = Prepare(hull);
        Assert.That(report.Updated, Is.EqualTo(1));
        Assert.That(((HullConfig)hull.Asset).MaximumHullMin, Is.EqualTo(100));
        AssertSnapshot(before, hull.Path);

        ValidatePlans(new List<Plan> { hull }, 1, report);

        Assert.That(report.Errors, Is.EqualTo(1));
        Assert.That(report.Lines.Any(line => line.StartsWith("DIFF ", StringComparison.Ordinal)), Is.True);
        Assert.That(EditorUtility.IsDirty(hull.Asset), Is.False);
        AssertSnapshot(before, hull.Path);
    }

    [Test]
    public void ApplyPreservesIdVisualSizeMetaAndProtectedAssetsAndIsIdempotent()
    {
        using var hull = NewHullPlan("hull", 125);
        using var protectedHull = NewHullPlan("protected", 999);
        using var starter = NewHullPlan("starter", 999, 0);
        var targets = Snapshot(hull.Path, starter.Path);
        var protectedSnapshot = Snapshot(protectedHull.Path);
        var report = Prepare(hull, starter);
        Assert.That(report.Errors, Is.Zero);
        Assert.That(report.Updated, Is.EqualTo(1));
        Assert.That(report.Same, Is.EqualTo(1));

        ApplyPlans(new List<Plan> { hull, starter }, targets, protectedSnapshot,
            Path.Combine(workDirectory, "backup"), report, AssetDatabase.SaveAssetIfDirty);

        Assert.That(report.Errors, Is.Zero, string.Join("\n", report.Lines));
        AssetDatabase.ImportAsset(hull.Path, ImportAssetOptions.ForceUpdate);
        using var savedHull = Reopen(hull);
        var saved = (HullConfig)savedHull.Asset;
        Assert.That(saved.MaximumHullMin, Is.EqualTo(125));
        Assert.That(saved.MaximumHullMax, Is.EqualTo(126));
        Assert.That(saved.Id, Is.EqualTo("hull"));
        Assert.That(saved.VisualSize, Is.EqualTo(73f));
        Assert.That(Snapshot(hull.Path)[hull.Path + ".meta"], Is.EqualTo(targets[hull.Path + ".meta"]));
        AssertSnapshot(targets, starter.Path);
        AssertSnapshot(protectedSnapshot, protectedHull.Path);

        var recheck = Prepare(savedHull, starter);
        ValidatePlans(new List<Plan> { savedHull, starter }, 2, recheck);
        Assert.That(recheck.Updated, Is.Zero);
        Assert.That(recheck.Same, Is.EqualTo(2));
        Assert.That(recheck.Errors, Is.Zero);
        var savedSnapshot = Snapshot(hull.Path, starter.Path);
        ApplyPlans(new List<Plan> { savedHull, starter }, savedSnapshot, protectedSnapshot,
            Path.Combine(workDirectory, "repeat-backup"), recheck, _ => Assert.Fail("Matching plan attempted a save"));
        Assert.That(recheck.Errors, Is.Zero);
        AssertSnapshot(savedSnapshot, hull.Path);
        AssertSnapshot(savedSnapshot, starter.Path);
    }

    [Test]
    public void FailureAfterFirstSaveRestoresBothTargetFilesAndMeta()
    {
        using var first = NewHullPlan("first", 125);
        using var second = NewHullPlan("second", 150);
        using var protectedHull = NewHullPlan("protected", 999);
        var targets = Snapshot(first.Path, second.Path);
        var protectedSnapshot = Snapshot(protectedHull.Path);
        var report = Prepare(first, second);
        Assert.That(report.Errors, Is.Zero);
        int saves = 0;
        bool firstFileChanged = false;

        ApplyPlans(new List<Plan> { first, second }, targets, protectedSnapshot,
            Path.Combine(workDirectory, "backup"), report, asset =>
            {
                saves++;
                if (saves == 2)
                    throw new IOException("Injected failure after first save");

                AssetDatabase.SaveAssetIfDirty(asset);
                firstFileChanged = Snapshot(first.Path)[first.Path] != targets[first.Path];
            });

        Assert.That(saves, Is.EqualTo(2));
        Assert.That(firstFileChanged, Is.True);
        Assert.That(report.Errors, Is.EqualTo(1), string.Join("\n", report.Lines));
        Assert.That(string.Join("\n", report.Lines), Does.Contain("Injected failure after first save"));
        AssertSnapshot(targets, first.Path);
        AssertSnapshot(targets, second.Path);
        AssertSnapshot(protectedSnapshot, protectedHull.Path);
        Assert.That(AssetDatabase.LoadAssetAtPath<HullConfig>(first.Path).MaximumHullMin, Is.EqualTo(100));
        Assert.That(AssetDatabase.LoadAssetAtPath<HullConfig>(second.Path).MaximumHullMin, Is.EqualTo(100));
    }

    [Test]
    public void Block01AppliesStartAndMarketBindingsAndPreservesCanonicalMarketTerms()
    {
        var oldWeapon = CreateBindingAsset<WeaponConfig>("legacy");
        var target = CreateBindingAsset<WeaponConfig>("target");
        var newGame = CreateBindingAsset<NewGameConfig>("newGame");
        var market = CreateBindingAsset<MarketProfileConfig>("market");
        newGame.RangerWeaponReward = oldWeapon;
        newGame.TrainingTrophyWeapon = oldWeapon;
        newGame.StartCredit = 42;
        market.GalaxyLevels.Add(new MarketGalaxyLevelSettings
        {
            Equipment = new List<MarketEquipmentRule>
            {
                new MarketEquipmentRule { Weapon = oldWeapon, NewPrice = 50, Weight = 75 },
                new MarketEquipmentRule { Weapon = target, NewPrice = 100, Weight = 125 }
            }
        });
        market.GalaxyLevels.Add(new MarketGalaxyLevelSettings
        {
            GalaxyLevel = 2,
            Equipment = new List<MarketEquipmentRule>
            {
                new MarketEquipmentRule { Weapon = oldWeapon, NewPrice = 60, Weight = 85 }
            }
        });
        EditorUtility.SetDirty(newGame);
        EditorUtility.SetDirty(market);
        AssetDatabase.SaveAssetIfDirty(newGame);
        AssetDatabase.SaveAssetIfDirty(market);

        var mappings = new Dictionary<string, BaseConfig> { [oldWeapon.Id] = target };
        using var start = NewBindingPlan(newGame,
            new[] { nameof(NewGameConfig.RangerWeaponReward), nameof(NewGameConfig.TrainingTrophyWeapon) },
            (plan, report) => PrepareNewGameBindings(plan, mappings, report));
        using var offers = NewBindingPlan(market, new[] { nameof(MarketProfileConfig.GalaxyLevels) },
            (plan, report) => PrepareMarketBindings(plan, mappings, report));
        var snapshots = Snapshot(start.Path, offers.Path);
        var report = Prepare(start, offers);
        Assert.That(report.Errors, Is.Zero, string.Join("\n", report.Lines));
        AssertSnapshot(snapshots, start.Path);
        AssertSnapshot(snapshots, offers.Path);

        ApplyPlans(new List<Plan> { start, offers }, snapshots, new Dictionary<string, string>(),
            Path.Combine(workDirectory, "binding-backup"), report, AssetDatabase.SaveAssetIfDirty);

        Assert.That(report.Errors, Is.Zero, string.Join("\n", report.Lines));
        Assert.That(newGame.RangerWeaponReward, Is.EqualTo(target));
        Assert.That(newGame.TrainingTrophyWeapon, Is.EqualTo(target));
        Assert.That(newGame.StartCredit, Is.EqualTo(42));
        var existingOffer = market.GalaxyLevels[0].Equipment.Single();
        Assert.That(existingOffer.Weapon, Is.EqualTo(target));
        Assert.That(existingOffer.NewPrice, Is.EqualTo(100));
        Assert.That(existingOffer.Weight, Is.EqualTo(125));
        var remappedOffer = market.GalaxyLevels[1].Equipment.Single();
        Assert.That(remappedOffer.Weapon, Is.EqualTo(target));
        Assert.That(remappedOffer.NewPrice, Is.EqualTo(60));
        Assert.That(remappedOffer.Weight, Is.EqualTo(85));
        Assert.That(AssetDatabase.LoadAssetAtPath<WeaponConfig>(AssetDatabase.GetAssetPath(oldWeapon)),
            Is.EqualTo(oldWeapon));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Block02CreatesStationRuleBeforeLinkingAndRollsBackOnFailure(bool failDuringStationSave)
    {
        var station = CreateBindingAsset<PopulationConfig>("station");
        var rule = ScriptableObject.CreateInstance<AllySpawnRuleConfig>();
        string path = EnsureAssetFolder() + "/newStationRule.asset";
        using var created = new Plan
        {
            Id = "newStationRule", Path = path, Asset = rule, Create = true, Changed = true,
            SO = new SerializedObject(rule), BindingFields = Array.Empty<string>(), PrepareBinding = (_, _) => { }
        };
        created.SO.FindProperty("id").stringValue = created.Id;
        using var stationPlan = NewBindingPlan(station, new[] { nameof(PopulationConfig.StationLevels) },
            (plan, _) =>
            {
                var levels = plan.SO.FindProperty(nameof(PopulationConfig.StationLevels));
                if (levels.arraySize == 1 &&
                    levels.GetArrayElementAtIndex(0).FindPropertyRelative(nameof(StationPopulationLevel.AllySpawnRules))
                        .GetArrayElementAtIndex(0).objectReferenceValue == rule)
                    return;
                levels.arraySize = 1;
                var entry = levels.GetArrayElementAtIndex(0);
                entry.FindPropertyRelative(nameof(StationPopulationLevel.Level)).intValue = 1;
                var rules = entry.FindPropertyRelative(nameof(StationPopulationLevel.AllySpawnRules));
                rules.arraySize = 1;
                rules.GetArrayElementAtIndex(0).objectReferenceValue = rule;
                plan.Changed = true;
            });
        var report = new Report();
        stationPlan.PrepareBinding(stationPlan, report);
        var snapshots = Snapshot(stationPlan.Path);

        ApplyPlans(new List<Plan> { stationPlan, created }, snapshots, new Dictionary<string, string>(),
            Path.Combine(workDirectory, "station-backup"), report, asset =>
            {
                if (asset == station && failDuringStationSave)
                    throw new IOException("Injected station save failure");
                AssetDatabase.SaveAssetIfDirty(asset);
            });

        if (failDuringStationSave)
        {
            Assert.That(report.Errors, Is.EqualTo(1), string.Join("\n", report.Lines));
            Assert.That(string.Join("\n", report.Lines), Does.Contain("Injected station save failure"));
            Assert.That(AssetDatabase.LoadMainAssetAtPath(path), Is.Null);
            Assert.That(File.Exists(path + ".meta"), Is.False);
            AssertSnapshot(snapshots, stationPlan.Path);
            Assert.That(station.GetAllySpawnRules(1), Is.Empty);
            return;
        }

        Assert.That(report.Errors, Is.Zero, string.Join("\n", report.Lines));
        Assert.That(AssetDatabase.AssetPathToGUID(path), Is.Not.Empty);
        Assert.That(AssetDatabase.LoadAssetAtPath<AllySpawnRuleConfig>(path).Id, Is.EqualTo(created.Id));
        Assert.That(station.GetAllySpawnRules(1).Single(), Is.EqualTo(rule));
    }

    T CreateBindingAsset<T>(string id) where T : BaseConfig
    {
        var asset = ScriptableObject.CreateInstance<T>();
        using var serialized = new SerializedObject(asset);
        serialized.FindProperty("id").stringValue = id;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.CreateAsset(asset, EnsureAssetFolder() + "/" + id + ".asset");
        return asset;
    }

    static Plan NewBindingPlan(BaseConfig asset, string[] fields, Action<Plan, Report> prepare) =>
        new Plan
        {
            Id = asset.Id,
            Asset = asset,
            Path = AssetDatabase.GetAssetPath(asset),
            SO = new SerializedObject(asset),
            BindingFields = fields,
            PrepareBinding = prepare
        };

    string EnsureAssetFolder()
    {
        if (assetFolder != null)
            return assetFolder;

        string folderName = Path.GetFileName(workDirectory);
        string guid = AssetDatabase.CreateFolder("Assets", folderName);
        assetFolder = AssetDatabase.GUIDToAssetPath(guid);
        Assert.That(assetFolder, Is.EqualTo("Assets/" + folderName));
        return assetFolder;
    }

    Plan NewHullPlan(string id, int minimum, int level = 1)
    {
        string path = EnsureAssetFolder() + "/" + id + ".asset";
        var hull = ScriptableObject.CreateInstance<HullConfig>();
        hull.name = id;
        hull.Level = level;
        hull.VisualSize = 73f;
        using (var serialized = new SerializedObject(hull))
        {
            serialized.FindProperty("id").stringValue = id;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        AssetDatabase.CreateAsset(hull, path);
        AssetDatabase.SaveAssetIfDirty(hull);

        return new Plan
        {
            Path = path, Id = id, Type = nameof(HullConfig), Asset = hull, SO = new SerializedObject(hull),
            Row = new Row
            {
                Context = "HullConfig!2",
                Cells = new Dictionary<string, string>
                {
                    ["Level"] = level.ToString(),
                    ["action"] = level == 0 ? "PRESERVE_L0_ALL_FIELDS" : "UPDATE",
                    ["MaximumHullMin"] = minimum.ToString(),
                    ["MaximumHullMax"] = (minimum + 1).ToString(),
                    ["TurnRadius"] = "300", ["WeaponSlotCount"] = "1", ["AvailableComponentSlots"] = "0",
                    ["CargoCapacityMin"] = "0", ["CargoCapacityMax"] = "0"
                }
            }
        };
    }

    static Plan Reopen(Plan source)
    {
        var asset = AssetDatabase.LoadAssetAtPath<HullConfig>(source.Path);
        return new Plan
        {
            Path = source.Path, Id = source.Id, Type = source.Type,
            Row = source.Row, Asset = asset, SO = new SerializedObject(asset)
        };
    }

    static Report Prepare(params Plan[] plans)
    {
        var report = new Report();
        PreparePlans(plans.ToList(), plans.ToDictionary(plan => plan.Id), report);
        return report;
    }

    static Dictionary<string, string> Snapshot(params string[] paths)
    {
        var hashes = new Dictionary<string, string>();
        foreach (string path in paths)
            Capture(path, hashes);
        return hashes;
    }

    static void AssertSnapshot(Dictionary<string, string> expected, string path)
    {
        var actual = Snapshot(path);
        Assert.That(actual[path], Is.EqualTo(expected[path]), path);
        Assert.That(actual[path + ".meta"], Is.EqualTo(expected[path + ".meta"]), path + ".meta");
    }

    string WriteWorkbook(string sheetName, params XElement[] rows)
    {
        string path = Path.Combine(workDirectory, Guid.NewGuid().ToString("N") + ".xlsx");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        AddXml(zip, "xl/workbook.xml", new XElement(Spreadsheet + "workbook",
            new XElement(Spreadsheet + "sheets", new XElement(Spreadsheet + "sheet",
                new XAttribute("name", sheetName), new XAttribute(OfficeRelationships + "id", "rId1")))));
        AddXml(zip, "xl/_rels/workbook.xml.rels", new XElement(PackageRelationships + "Relationships",
            new XElement(PackageRelationships + "Relationship", new XAttribute("Id", "rId1"),
                new XAttribute("Target", "worksheets/sheet1.xml"))));
        AddXml(zip, "xl/worksheets/sheet1.xml", new XElement(Spreadsheet + "worksheet",
            new XElement(Spreadsheet + "sheetData", rows)));
        AddXml(zip, "xl/sharedStrings.xml", new XElement(Spreadsheet + "sst",
            new XElement(Spreadsheet + "si", new XElement(Spreadsheet + "t", "test_hull"))));
        return path;
    }

    static void AddXml(ZipArchive zip, string path, XElement document)
    {
        using var stream = zip.CreateEntry(path).Open();
        document.Save(stream);
    }

    static XElement XmlRow(int number, params XElement[] cells) =>
        new XElement(Spreadsheet + "row", new XAttribute("r", number), cells);

    static XElement Inline(string cell, string value) =>
        new XElement(Spreadsheet + "c", new XAttribute("r", cell), new XAttribute("t", "inlineStr"),
            new XElement(Spreadsheet + "is", new XElement(Spreadsheet + "t", value)));

    static XElement Formula(string cell) =>
        new XElement(Spreadsheet + "c", new XAttribute("r", cell), new XElement(Spreadsheet + "f", "SUM(D2:D2)"));
}
