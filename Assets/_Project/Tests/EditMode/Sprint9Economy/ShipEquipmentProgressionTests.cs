using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ShipEquipmentProgressionTests
{
    private const string EquipmentFolder = "Assets/_Project/Content/Configs/Market/ShipEquipment";
    private const string CommonWeaponFolder = "Assets/_Project/Content/Configs/Weapons/Common";

    [Test]
    public void InstanceRollStaysInsideRangesAndSurvivesSaveAndLootCopy()
    {
        var config = ScriptableObject.CreateInstance<ShipEquipmentConfig>();
        try
        {
            config.CargoSizeMin = 4; config.CargoSizeMax = 5;
            config.SpeedMin = 100; config.SpeedMax = 120;
            config.FuelCapacityMin = 200; config.FuelCapacityMax = 220;
            config.ShieldMin = 300; config.ShieldMax = 325;
            config.GrabberStrengthMin = 20; config.GrabberStrengthMax = 25;
            for (int seed = 0; seed < 100; seed++)
            {
                var instance = SystemNpcWeaponRuntimeState.NewComponent(config, "equipment-" + seed);
                var stats = instance.ComponentStats;
                Assert.That(stats.CargoSize, Is.InRange(4, 5));
                Assert.That(stats.Speed, Is.InRange(100f, 120f));
                Assert.That(stats.FuelCapacity, Is.InRange(200, 220));
                Assert.That(stats.ShieldCapacity, Is.InRange(300, 325));
                Assert.That(stats.Strength, Is.InRange(20, 25));
                Assert.AreEqual(stats.CargoSize, instance.RolledStats.CargoSize);
                string json = JsonUtility.ToJson(instance);
                var restored = JsonUtility.FromJson<SystemNpcWeaponRuntimeState>(json);
                config.SpeedMin = 999; config.SpeedMax = 1000;
                Assert.AreEqual(stats.Speed, restored.GetComponentStats(config).Speed);
                var copy = new SpaceLootRuntimeState { Equipment = restored }.Copy();
                Assert.AreEqual(stats.Speed, copy.Equipment.ComponentStats.Speed);
                Assert.AreNotSame(restored.ComponentStats, copy.Equipment.ComponentStats);
                copy.Equipment.ComponentStats.Speed = -1;
                Assert.AreEqual(stats.Speed, restored.ComponentStats.Speed);
                config.SpeedMin = 100; config.SpeedMax = 120;
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(config); }
    }

    [Test]
    public void AlliedEquipmentKeepsThreeVariantsAndProgressesAcrossTenLevels()
    {
        var equipment = AssetDatabase.FindAssets("t:ShipEquipmentConfig",
                new[] { EquipmentFolder })
            .Select(g => AssetDatabase.LoadAssetAtPath<ShipEquipmentConfig>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
        Assert.AreEqual(210, equipment.Length);
        Assert.IsTrue(equipment.All(c => c != null && !c.EnemyOnly));
        foreach (ShipComponentSlot slot in Enum.GetValues(typeof(ShipComponentSlot)))
        foreach (ShipEquipmentVariant variant in Enum.GetValues(typeof(ShipEquipmentVariant)))
        {
            var levels = equipment.Where(c => c.Slot == slot && c.Variant == variant).OrderBy(c => c.Level).ToArray();
            CollectionAssert.AreEqual(Enumerable.Range(1, 10), levels.Select(c => c.Level));
            Assert.AreEqual(10, levels.Length);
            bool productionScanner = slot == ShipComponentSlot.Scanner && variant == ShipEquipmentVariant.Expedition;
            if (productionScanner)
            {
                foreach (var scanner in levels)
                {
                    Assert.That(scanner.ScannerRangeMin, Is.Zero, scanner.Id);
                    Assert.That(scanner.ScannerRangeMax, Is.Zero, scanner.Id);
                }
            }
            for (int i = 1; i < levels.Length; i++)
            {
                Assert.Greater(levels[i].CargoSizeMin, levels[i - 1].CargoSizeMin);
                Assert.Greater(levels[i].CargoSizeMax, levels[i - 1].CargoSizeMax);
                if (productionScanner)
                    continue;

                var previous = levels[i - 1].RollRuntimeStats(7);
                var current = levels[i].RollRuntimeStats(7);
                Assert.Greater(MainStat(slot, current), MainStat(slot, previous), levels[i].Id);
            }
            Assert.IsTrue(levels.All(c => c.Icon != null));
        }
    }

    [Test]
    public void EveryMarketLevelOffersProductionEquipmentAndWeaponsUpToThatLevel()
    {
        var productionComponents = AssetDatabase.FindAssets("t:ShipEquipmentConfig", new[] { EquipmentFolder })
            .Select(guid => AssetDatabase.LoadAssetAtPath<ShipEquipmentConfig>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(item => !item.EnemyOnly && item.Variant == ShipEquipmentVariant.Expedition)
            .ToArray();
        var productionWeapons = AssetDatabase.FindAssets("t:WeaponConfig", new[] { CommonWeaponFolder })
            .Select(guid => AssetDatabase.LoadAssetAtPath<WeaponConfig>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(weapon => !weapon.EnemyOnly && weapon.Id.StartsWith("weapon_common_", StringComparison.Ordinal) &&
                weapon.Id.Contains("_silver_L"))
            .ToArray();
        Assert.That(productionComponents.Length, Is.EqualTo(70));
        Assert.That(productionWeapons.Length, Is.EqualTo(50));

        var profiles = AssetDatabase.FindAssets("t:MarketProfileConfig")
            .Select(g => AssetDatabase.LoadAssetAtPath<MarketProfileConfig>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
        Assert.AreEqual(10, profiles.Length);
        foreach (var profile in profiles)
        foreach (var level in profile.GalaxyLevels)
        {
            var components = level.Equipment.Where(r => r.Component != null).ToArray();
            var weapons = level.Equipment.Where(r => r.Weapon != null).ToArray();
            string context = $"{profile.Id} L{level.GalaxyLevel}";
            CollectionAssert.AreEquivalent(productionComponents.Where(c => c.Level <= level.GalaxyLevel),
                components.Select(r => r.Component), context);
            CollectionAssert.AreEquivalent(productionWeapons.Where(w => w.Level <= level.GalaxyLevel),
                weapons.Select(r => r.Weapon), context);
            Assert.IsTrue(components.All(r => r.Component.Level <= level.GalaxyLevel && r.Allied));
            Assert.IsTrue(weapons.All(r => r.Weapon.Level <= level.GalaxyLevel && r.Allied));
            Assert.AreEqual(level.Equipment.Count, level.Equipment.Select(r => r.EquipmentId).Distinct().Count(), context);
        }
    }

    private static float MainStat(ShipComponentSlot slot, ShipEquipmentRuntimeStats stats)
    {
        switch (slot)
        {
            case ShipComponentSlot.Engine: return stats.Speed;
            case ShipComponentSlot.FuelTank: return stats.FuelCapacity;
            case ShipComponentSlot.Radar: return stats.RadarRange;
            case ShipComponentSlot.Scanner: return stats.ScannerRange;
            case ShipComponentSlot.RepairDroid: return stats.RepairPerCycle;
            case ShipComponentSlot.Grabber: return stats.Strength;
            default: return stats.ShieldCapacity;
        }
    }
}
