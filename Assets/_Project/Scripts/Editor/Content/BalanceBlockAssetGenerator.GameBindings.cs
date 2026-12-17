using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

public static partial class BalanceBlockAssetGenerator
{
    const string BootstrapScenePath = "Assets/_Project/Scenes/BootstrapScene.unity";

    static void BuildGameBindings(List<Plan> plans, Dictionary<string, BaseConfig> mappings,
        Dictionary<string, string> protectedFiles, Dictionary<string, string> targetHashes, Report report)
    {
        var newGame = CheckBootstrapBindings(mappings.Values.Distinct(), targetHashes);
        AddBindingPlan(plans, newGame, protectedFiles,
            new[] { nameof(NewGameConfig.RangerWeaponReward), nameof(NewGameConfig.TrainingTrophyWeapon) },
            (plan, result) => PrepareNewGameBindings(plan, mappings, result), report);

        var marketPaths = AssetDatabase.FindAssets("t:MarketProfileConfig", new[] { Root.TrimEnd('/') })
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(path => path, StringComparer.Ordinal);
        foreach (string path in marketPaths)
        {
            var profile = AssetDatabase.LoadAssetAtPath<MarketProfileConfig>(path);
            if (profile == null)
                throw new InvalidOperationException("Cannot load market profile: " + path);

            AddBindingPlan(plans, profile, protectedFiles, new[] { nameof(MarketProfileConfig.GalaxyLevels) },
                (plan, result) => PrepareMarketBindings(plan, mappings, result), report);
        }

        report.Add($"GAME BINDINGS: {report.BindingUpdates} assets to update. " +
            "Bootstrap weapon/item registration checked. Existing market target rows retain their price and weight.");
    }

    static NewGameConfig CheckBootstrapBindings(IEnumerable<BaseConfig> targets, Dictionary<string, string> targetHashes)
    {
        var loadedScene = SceneManager.GetSceneByPath(BootstrapScenePath);
        if (loadedScene.IsValid() && loadedScene.isDirty)
            throw new InvalidOperationException("Сохраните изменения BootstrapScene и повторите предпросмотр.");

        Capture(BootstrapScenePath, targetHashes);
        var scene = EditorSceneManager.OpenPreviewScene(BootstrapScenePath);
        try
        {
            var bootstrapper = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Bootstrapper>(true))
                .Single();
            using var data = new SerializedObject(bootstrapper);
            var weapons = RegisteredConfigs(Prop(data, "weapons"));
            var items = RegisteredConfigs(Prop(data, "items"));
            foreach (var target in targets)
            {
                if ((target is WeaponConfig && !weapons.Contains(target)) ||
                    (target is ShipEquipmentConfig && !items.Contains(target)))
                    throw new InvalidOperationException("BootstrapScene does not register target config: " + target.Id);
            }

            return Prop(data, "newGameConfig").objectReferenceValue as NewGameConfig
                ?? throw new InvalidOperationException("BootstrapScene has no NewGameConfig.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static HashSet<BaseConfig> RegisteredConfigs(SerializedProperty list)
    {
        var configs = new HashSet<BaseConfig>();
        for (int i = 0; i < list.arraySize; i++)
            if (list.GetArrayElementAtIndex(i).objectReferenceValue is BaseConfig config)
                configs.Add(config);
        return configs;
    }

    static void AddBindingPlan(List<Plan> plans, BaseConfig asset, Dictionary<string, string> protectedFiles,
        string[] fields, Action<Plan, Report> prepare, Report report)
    {
        string path = AssetDatabase.GetAssetPath(asset);
        CheckPath(path);
        if (EditorUtility.IsDirty(asset))
            throw new InvalidOperationException("Game binding asset has unsaved edits: " + path);
        var plan = new Plan
        {
            Path = path,
            Asset = asset,
            Id = asset.Id,
            SO = new SerializedObject(asset),
            BindingFields = fields,
            PrepareBinding = prepare
        };
        plans.Add(plan);
        prepare(plan, report);
        if (!plan.Changed)
            return;

        if (protectedFiles.ContainsKey(path))
            throw new InvalidOperationException("Block00 protects game binding asset: " + path);
        report.BindingUpdates++;
    }

    internal static void PrepareNewGameBindings(Plan plan, IReadOnlyDictionary<string, BaseConfig> mappings, Report report)
    {
        foreach (string field in plan.BindingFields)
        {
            using var property = Prop(plan.SO, field);
            var current = property.objectReferenceValue as WeaponConfig;
            if (current == null)
            {
                if (property.objectReferenceInstanceIDValue != 0)
                    throw new InvalidOperationException(plan.Path + ": missing weapon reference in " + field);
                continue;
            }

            if (mappings.TryGetValue(current.Id, out var target))
            {
                if (target is not WeaponConfig)
                    throw new InvalidOperationException("Expected weapon migration target for " + current.Id);
                SetRef(plan, property, target, report);
            }
        }
    }

    internal static void PrepareMarketBindings(Plan plan, IReadOnlyDictionary<string, BaseConfig> mappings, Report report)
    {
        using var levels = Prop(plan.SO, nameof(MarketProfileConfig.GalaxyLevels));
        var targets = new HashSet<BaseConfig>(mappings.Values);
        for (int i = 0; i < levels.arraySize; i++)
        {
            using var level = levels.GetArrayElementAtIndex(i);
            using var equipment = level.FindPropertyRelative(nameof(MarketGalaxyLevelSettings.Equipment));
            PrepareMarketLevel(plan, equipment, mappings, targets, report);
        }
    }

    static void PrepareMarketLevel(Plan plan, SerializedProperty equipment,
        IReadOnlyDictionary<string, BaseConfig> mappings, HashSet<BaseConfig> targets, Report report)
    {
        var canonical = new Dictionary<BaseConfig, int>();
        var duplicates = new HashSet<BaseConfig>();
        var legacy = new Dictionary<BaseConfig, List<int>>();
        for (int index = 0; index < equipment.arraySize; index++)
        {
            using var entry = equipment.GetArrayElementAtIndex(index);
            using var weapon = entry.FindPropertyRelative(nameof(MarketEquipmentRule.Weapon));
            using var component = entry.FindPropertyRelative(nameof(MarketEquipmentRule.Component));
            var weaponConfig = weapon.objectReferenceValue as WeaponConfig;
            var componentConfig = component.objectReferenceValue as ShipEquipmentConfig;
            BaseConfig current = (BaseConfig)componentConfig ?? weaponConfig;
            if (current == null)
                continue;

            if (mappings.TryGetValue(current.Id, out var target))
            {
                if ((weaponConfig != null && componentConfig != null) || current.GetType() != target.GetType())
                    throw new InvalidOperationException("Invalid market mapping in " + plan.Path + ": " + current.Id);
                if (!legacy.TryGetValue(target, out var rows))
                    legacy.Add(target, rows = new List<int>());
                rows.Add(index);
            }
            else if (targets.Contains(current) && !canonical.TryAdd(current, index))
            {
                duplicates.Add(current);
            }
        }

        var remove = new List<int>();
        foreach (var group in legacy)
        {
            bool hasCanonicalOffer = canonical.ContainsKey(group.Key);
            if (duplicates.Contains(group.Key) || (!hasCanonicalOffer && group.Value.Count > 1))
                throw new InvalidOperationException("Ambiguous market rows for " + group.Key.Id + " in " + plan.Path);

            if (hasCanonicalOffer)
            {
                plan.Changed = true;
                remove.AddRange(group.Value);
                report.Add($"UPDATE {plan.Path} {equipment.propertyPath}: keep existing price and weight for " +
                    $"{group.Key.Id}; retire {group.Value.Count} legacy offer rules.");
                continue;
            }

            using var entry = equipment.GetArrayElementAtIndex(group.Value.Single());
            string field = group.Key is WeaponConfig ? nameof(MarketEquipmentRule.Weapon) : nameof(MarketEquipmentRule.Component);
            using var property = entry.FindPropertyRelative(field);
            SetRef(plan, property, group.Key, report);
        }

        foreach (int index in remove.OrderByDescending(index => index))
            equipment.DeleteArrayElementAtIndex(index);
    }
}
