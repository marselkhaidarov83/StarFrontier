using System;

public static class PlayerEquipmentWear
{
    public const double EngineSeconds = 5 * 3600d;
    internal const double DebugEngineWearMultiplier = 120d;
    public const double TankLoads = 50d;
    internal const double DebugFuelTankWearMultiplier = 10d;
    public const double WeaponSeconds = 2 * 3600d;
    public const double DroidHullEquivalents = 20d;
    internal const double DebugDroidWearMultiplier = 10d;
    public const double SensorSeconds = 10 * 3600d;
    public const double GrabberObjects = 200d;
    internal const double DebugGrabberWearMultiplier = 20d;

    public static double LevelMultiplier(int level) =>
        level >= 10 ? 2d : 1d + (Math.Max(1, level) - 1) / 10d;

    public static double RemainingResource(SystemNpcWeaponRuntimeState item, int level, double baseResource) =>
        item is { CurrentDurability: > 0, MaximumDurability: > 0 }
            ? (item.CurrentDurability - item.FractionalUsageWear) * baseResource *
              LevelMultiplier(level) / item.MaximumDurability
            : 0d;

    public static int RepairAmount(SystemNpcWeaponRuntimeState droid, int level, int hullBaseHp,
        int requestedHp, double wearMultiplier = 1d)
    {
        double remainingHp = RemainingResource(droid, level, DroidHullEquivalents * hullBaseHp / wearMultiplier);
        // Hull repair works in whole HP. Quantize the last usable fraction to one HP.
        return remainingHp > 0d ? (int)Math.Min(requestedHp, Math.Max(1d, Math.Ceiling(remainingHp - 1e-8d))) : 0;
    }

    internal static void SpendEngine(IGameSessionService session, IConfigService configs, double movingSeconds)
    {
        var ship = session?.State?.Player?.GetActiveShip();
        if (session is not GameSessionService { DebugFastEngineWear: true })
        {
            SpendComponent(ship, ShipComponentSlot.Engine, configs, movingSeconds, EngineSeconds);
            return;
        }

        var engine = ShipLoadoutRules.Component(ship, ShipComponentSlot.Engine);
        int before = engine?.CurrentDurability ?? 0;
        SpendComponent(ship, ShipComponentSlot.Engine, configs, movingSeconds * DebugEngineWearMultiplier, EngineSeconds);
        if (engine != null && engine.CurrentDurability != before)
            UnityEngine.Debug.Log($"Износ двигателя ×{DebugEngineWearMultiplier:0}. Прочность: {before} → {engine.CurrentDurability}.");
    }

    public static void SpendComponent(ShipRuntimeData ship, ShipComponentSlot slot,
        IConfigService configs, double usage, double baseResource)
    {
        if (!(usage > 0d)) return;
        var item = ShipLoadoutRules.Component(ship, slot);
        if (item is not { CurrentDurability: > 0 } ||
            configs?.GetItemConfigById(item.ComponentConfigId) is not ShipEquipmentConfig config ||
            config.Slot != slot)
            return;

        Spend(item, config.Level, usage, baseResource);
    }

    public static void Spend(SystemNpcWeaponRuntimeState item, int level, double usage, double baseResource)
    {
        if (item is not { CurrentDurability: > 0, MaximumDurability: > 0 } ||
            !(usage > 0d) || !(baseResource > 0d))
            return;

        double wear = item.FractionalUsageWear + usage * item.MaximumDurability / (baseResource * LevelMultiplier(level));
        int loss = (int)Math.Min(item.CurrentDurability, Math.Floor(wear + 1e-9d));
        item.CurrentDurability -= loss;
        item.FractionalUsageWear = item.CurrentDurability > 0 ? Math.Max(0d, wear - loss) : 0d;
        if (loss > 0)
            PlayerAnalyticsSafe.Track(PlayerAnalyticsAction.EquipmentWear, true,
                contentId: item.IsComponent ? item.ComponentConfigId : item.WeaponConfigId, quantity: loss);
    }
}
