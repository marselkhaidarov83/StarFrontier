using System;

public enum FlightJournalCategory
{
    Missions,
    Trade,
    Research,
    Health,
    Journal
}

[Serializable]
public sealed class FlightJournalMessage
{
    public string Id;
    public FlightJournalCategory Category;
    public string Text;
    public bool Acknowledged;
}
