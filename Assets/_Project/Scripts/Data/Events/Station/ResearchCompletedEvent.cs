public sealed class ResearchCompletedEvent
{
    public readonly ResearchUpgrade Upgrade;
    public readonly int Level;
    public ResearchCompletedEvent(ResearchUpgrade upgrade, int level) { Upgrade = upgrade; Level = level; }
}

public readonly struct ResearchLevelChangedEvent
{
    public readonly ResearchUpgrade Upgrade;
    public readonly int PreviousLevel;

    public ResearchLevelChangedEvent(ResearchUpgrade upgrade, int previousLevel)
    {
        Upgrade = upgrade;
        PreviousLevel = previousLevel;
    }
}
