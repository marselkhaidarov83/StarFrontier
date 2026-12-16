/// <summary>
/// Версии формата save-state.
///
/// Не путать с GameRuntimeMetaState.SaveVersion:
/// SaveVersion — счётчик сохранений,
/// SaveDataVersion — версия структуры данных.
/// </summary>
public static class SaveDataVersions
{
    public const int Unknown = 0;

    /// <summary>
    /// Старое состояние до появления отдельной версии
    /// формата и направления корабля.
    /// </summary>
    public const int LegacyStage2A = 1;

    /// <summary>
    /// Версия, в которой добавлено направление корабля
    /// на системной карте.
    /// </summary>
    public const int ShipDirection = 2;

    /// <summary>
    /// Версия с post-load validation и SHA-256 integrity checksum.
    /// </summary>
    public const int IntegrityChecksum = 3;

    /// <summary>
    /// Версия, в которой каждая звёздная система получила
    /// сохраняемый статус безопасности: Stable, Threatened,
    /// Invasion или Captured.
    /// </summary>
    public const int SystemSecurity = 4;

    /// <summary>
    /// Версия с сохраняемым полным состоянием NPC и абсолютным
    /// временем следующего появления правил популяции.
    /// </summary>
    public const int SystemNpcPersistentState = 5;

    /// <summary>
    /// Версия с сохраняемым war-state:
    /// EnemyFactions, EnemyGroups и Invasions внутри GalaxyRuntimeState.
    /// </summary>
    public const int SystemWarState = 6;

    public const int MissionLifecycle = 7;
    public const int MissionGameplay = 8;
    public const int MissionBattleAndRoutes = 9;
    public const int StationLifecycle = 10;
    public const int StationEffectsAndResearch = 11;
    public const int PlanetMarketEconomy = 12;
    public const int MarketPrioritySchedule = 13;
    public const int MarketPersonalStorage = 14;
    public const int MarketHullEquipment = 15;
    public const int ModularShipLoadout = 16;
    public const int EquipmentDurability = 17;
    public const int EquipmentTankFuel = 18;
    public const int EquipmentUsageWear = 19;
    public const int Current = EquipmentUsageWear;

}