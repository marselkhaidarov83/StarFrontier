using NUnit.Framework;
using UnityEngine;

public sealed class S09EquipmentWearTests
{
    [TestCase(1, 1d)]
    [TestCase(5, 1.4d)]
    [TestCase(9, 1.8d)]
    [TestCase(10, 2d)]
    public void EquipmentLevelScalesResource(int level, double multiplier)
    {
        var item = NewItem();
        Assert.That(PlayerEquipmentWear.RemainingResource(item, level, PlayerEquipmentWear.EngineSeconds),
            Is.EqualTo(PlayerEquipmentWear.EngineSeconds * multiplier).Within(1e-8d));
    }

    [TestCase(0.5d)]
    [TestCase(1d)]
    [TestCase(2d)]
    public void EngineLastsFiveMovingHoursAtAnyTickDuration(double tickDuration)
    {
        var engine = NewItem();
        double resource = PlayerEquipmentWear.EngineSeconds;
        int movingTicks = (int)(resource / tickDuration);
        for (int tick = 0; tick < movingTicks - 1; tick++)
            PlayerEquipmentWear.Spend(engine, 1, tickDuration, resource);

        Assert.That(engine.CurrentDurability, Is.Positive);
        PlayerEquipmentWear.Spend(engine, 1, tickDuration, resource);
        Assert.That(engine.CurrentDurability, Is.Zero);
        Assert.That(engine.FractionalUsageWear, Is.Zero);
    }

    [Test]
    public void BrokenEngineUsesHalfTheSlowestLevelOneEngine()
    {
        var slow = ScriptableObject.CreateInstance<ShipEquipmentConfig>();
        var fast = ScriptableObject.CreateInstance<ShipEquipmentConfig>();
        var highLevel = ScriptableObject.CreateInstance<ShipEquipmentConfig>();
        try
        {
            slow.Slot = fast.Slot = highLevel.Slot = ShipComponentSlot.Engine;
            slow.Speed = 100;
            fast.Speed = 120;
            highLevel.Speed = 80;
            highLevel.Level = 2;
            Assert.That(ShipStatCalculator.GetBrokenEngineSpeed(
                new ItemConfig[] { fast, highLevel, slow }, 300f), Is.EqualTo(50f));
        }
        finally
        {
            Object.DestroyImmediate(slow);
            Object.DestroyImmediate(fast);
            Object.DestroyImmediate(highLevel);
        }
    }

    [Test]
    public void AcceptedVolleysSpendWeaponResourceUntilTheFinalShot()
    {
        var weapon = NewItem();
        const double secondsPerVolley = 2d;
        double resource = PlayerEquipmentWear.WeaponSeconds;
        int volleys = (int)(resource / secondsPerVolley);
        for (int volley = 1; volley < volleys; volley++)
            PlayerEquipmentWear.Spend(weapon, 1, secondsPerVolley, resource);

        Assert.That(weapon.CurrentDurability, Is.Positive);
        PlayerEquipmentWear.Spend(weapon, 1, secondsPerVolley, resource);
        Assert.That(weapon.CurrentDurability, Is.Zero);
    }

    [Test]
    public void FinalCollectedObjectUsesLastGrabberPoint()
    {
        var grabber = NewItem(maximum: 200, remaining: 1);
        Assert.That(PlayerEquipmentWear.RemainingResource(grabber, 1, PlayerEquipmentWear.GrabberObjects), Is.EqualTo(1d));

        PlayerEquipmentWear.Spend(grabber, 1, 1d, PlayerEquipmentWear.GrabberObjects);
        Assert.That(grabber.CurrentDurability, Is.Zero);
        PlayerEquipmentWear.Spend(grabber, 1, 1d, PlayerEquipmentWear.GrabberObjects);
        Assert.That(grabber.CurrentDurability, Is.Zero);
    }

    [Test]
    public void PartialTankUseCarriesThroughSerialization()
    {
        var tank = NewItem();
        PlayerEquipmentWear.Spend(tank, 1, 40d / 100d, PlayerEquipmentWear.TankLoads);
        Assert.That(tank.CurrentDurability, Is.EqualTo(100));
        Assert.That(tank.FractionalUsageWear, Is.EqualTo(0.8d).Within(1e-10d));

        var loaded = JsonUtility.FromJson<SystemNpcWeaponRuntimeState>(JsonUtility.ToJson(tank));
        PlayerEquipmentWear.Spend(loaded, 1, 10d / 100d, PlayerEquipmentWear.TankLoads);
        Assert.That(loaded.CurrentDurability, Is.EqualTo(99));
        Assert.That(loaded.FractionalUsageWear, Is.Zero.Within(1e-8d));
    }

    [Test]
    public void DroidCapsRepairAtRemainingResourceForCurrentHull()
    {
        var droid = NewItem(maximum: 100, remaining: 1);
        droid.FractionalUsageWear = 0.9d;
        Assert.That(PlayerEquipmentWear.RepairAmount(droid, 1, 100, 30), Is.EqualTo(2));
        Assert.That(PlayerEquipmentWear.RepairAmount(droid, 1, 200, 30), Is.EqualTo(4));

        int repaired = PlayerEquipmentWear.RepairAmount(droid, 1, 100, 30);
        PlayerEquipmentWear.Spend(droid, 1, repaired, PlayerEquipmentWear.DroidHullEquivalents * 100);
        Assert.That(droid.CurrentDurability, Is.Zero);
    }

    [TestCase(0f, 0f, false)]
    [TestCase(100f, 99f, true)]
    [TestCase(100f, 100f, true)]
    [TestCase(100f, 101f, false)]
    public void RadarChecksTheMapPlaneAndIncludesItsBoundary(float radius, float distance, bool expected)
    {
        var target = new Vector3(distance, 0f, 12f);
        Assert.That(PlayerRadarRules.InRange(Vector3.zero, target, radius), Is.EqualTo(expected));
    }

    [Test]
    public void VisibilityAloneDoesNotTurnAFreeSpaceRouteIntoAPlanetRoute()
    {
        var route = PlayerRadarRules.PlanetClickDestination(false);
        Assert.That(route, Is.EqualTo(TravelDestinationType.MapPoint));
        Assert.That(PlayerRadarRules.ShouldTrackPlanet(route, true), Is.False);

        route = PlayerRadarRules.PlanetClickDestination(true);
        Assert.That(route, Is.EqualTo(TravelDestinationType.Planet));
        Assert.That(PlayerRadarRules.ShouldTrackPlanet(route, true), Is.True);
        Assert.That(PlayerRadarRules.ShouldTrackPlanet(route, false), Is.False);
    }

    [TestCase(0f, 49.9f, true)]
    [TestCase(0f, 50f, false)]
    [TestCase(0f, 50.1f, false)]
    [TestCase(30f, 40f, false)]
    [TestCase(100f, 100f, true)]
    public void PlanetNavigationUsesTheStrictLocalRangeOnlyWithoutRadar(float radarRange, float distance, bool expected)
    {
        var planet = new Vector3(distance, 0f, 12f);
        bool canNavigate = PlayerRadarRules.CanNavigateToPlanet(Vector3.zero, planet, radarRange);
        Assert.That(PlayerRadarRules.PlanetClickDestination(canNavigate),
            Is.EqualTo(expected ? TravelDestinationType.Planet : TravelDestinationType.MapPoint));
        Assert.That(PlayerRadarRules.ShouldTrackPlanet(TravelDestinationType.Planet, canNavigate), Is.EqualTo(expected));
        if (radarRange <= 0f)
            Assert.That(PlayerRadarRules.InRange(Vector3.zero, planet, radarRange), Is.False);
    }

    [Test]
    public void PlanetSelectionCarriesTheActualMapClick()
    {
        var click = new Vector3(12f, 18f, -2f);
        var evt = new PlanetSelectedEvent(null, click);
        Assert.That(evt.MapClickPosition, Is.EqualTo(click));
        Assert.That(new PlanetSelectedEvent(null).MapClickPosition, Is.Null);
    }

    private static SystemNpcWeaponRuntimeState NewItem(int maximum = 100, int remaining = 100) =>
        new() { MaximumDurability = maximum, CurrentDurability = remaining };
}
