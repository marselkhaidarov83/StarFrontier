using UnityEngine;

public static class PlayerRadarRules
{
    public static float Range(PlayerState player, IConfigService configs)
    {
        return Component(player, ShipComponentSlot.Radar, configs, out var radar)
            ?.GetComponentStats(radar)?.RadarRange ?? 0f;
    }

    public static bool Detects(PlayerState player, IConfigService configs, Vector3 position) =>
        player != null && InRange(player.SystemMapShipPosition, position, Range(player, configs));

    private const float UnaidedPlanetNavigationRange = 50f;

    public static bool CanNavigateToPlanet(Vector3 center, Vector3 position, float radarRange) =>
        radarRange > 0f
            ? InRange(center, position, radarRange)
            : ((Vector2)(position - center)).sqrMagnitude <
              UnaidedPlanetNavigationRange * UnaidedPlanetNavigationRange;

    public static TravelDestinationType PlanetClickDestination(bool canNavigateToPlanet) =>
        canNavigateToPlanet ? TravelDestinationType.Planet : TravelDestinationType.MapPoint;

    public static bool ShouldTrackPlanet(TravelDestinationType destinationType, bool canNavigateToPlanet) =>
        destinationType == TravelDestinationType.Planet && canNavigateToPlanet;

    public static bool InRange(Vector3 center, Vector3 position, float range) =>
        range > 0f && ((Vector2)(position - center)).sqrMagnitude <= range * range;

    public static int ScannerLevel(PlayerState player, IConfigService configs) =>
        Component(player, ShipComponentSlot.Scanner, configs, out var scanner) != null ? scanner.Level : 0;

    private static SystemNpcWeaponRuntimeState Component(PlayerState player, ShipComponentSlot slot,
        IConfigService configs, out ShipEquipmentConfig config)
    {
        config = null;
        var item = ShipLoadoutRules.Component(player?.GetActiveShip(), slot);
        if (item is not { CurrentDurability: > 0 }) return null;
        config = configs?.GetItemConfigById(item.ComponentConfigId) as ShipEquipmentConfig;
        return config != null && config.Slot == slot ? item : null;
    }
}
