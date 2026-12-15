/// <summary>
/// Открытие сектора галактики для игрока.
/// </summary>
public readonly struct SectorUnlockedEvent
{
    /// <summary>Идентификатор сектора.</summary>
    public readonly string SectorId;

    public SectorUnlockedEvent(string sectorId)
    {
        SectorId = sectorId;
    }
}

public readonly struct SectorLockedEvent
{
    public readonly string SectorId;

    public SectorLockedEvent(string sectorId) => SectorId = sectorId;
}
