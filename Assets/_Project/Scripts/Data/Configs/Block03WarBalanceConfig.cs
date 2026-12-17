using System;

public sealed class Block03WarBalanceConfig : BaseConfig
{
    public string SourceHash;
    public string SystemBindingsHash;
    public InvasionScheduleConfig ScheduleTarget;
    public InvasionSpawnRuleSetConfig InvasionRuleSet;
    public int MinimumCaptureDelayTicks;
    public ScheduleRow[] Schedule = Array.Empty<ScheduleRow>();
    public InvasionGroupProfile[] InvasionGroups = Array.Empty<InvasionGroupProfile>();
    public GroupComposition[] GroupSizes = Array.Empty<GroupComposition>();
    public GarrisonProfile[] Garrisons = Array.Empty<GarrisonProfile>();
    public StationProfile[] Stations = Array.Empty<StationProfile>();

    [Serializable]
    public struct ScheduleRow
    {
        public int OpenAlliedSystems;
        public double PeriodSeconds;
        public int MaxActiveInvasions;
    }

    [Serializable]
    public sealed class InvasionGroupProfile
    {
        public EnemyInvasionGroupSpawnRuleConfig Target;
        public InvasionGroupRow[] Rows;
    }

    [Serializable]
    public struct InvasionGroupRow
    {
        public int GalaxyLevel;
        public EnemyConfig Enemy;
        public int TotalMin;
        public int TotalMax;
        public double MixShare;
    }

    [Serializable]
    public sealed class GroupComposition
    {
        public int GalaxyLevel;
        public int GroupSize;
        public GroupMemberCount[] Members;
    }

    [Serializable]
    public struct GroupMemberCount
    {
        public int EnemyLevel;
        public int Count;
    }

    [Serializable]
    public sealed class GarrisonProfile
    {
        public EnemySpawnRuleConfig Target;
        public GarrisonRow[] Rows;
    }

    [Serializable]
    public struct GarrisonRow
    {
        public int GalaxyLevel;
        public EnemyConfig Enemy;
        public int InitialMin;
        public int MaxCount;
        public int Weight;
        public double SpawnIntervalSeconds;
        public int QuotaPer45Minutes;
        public double OfflineIntervalSeconds;
    }

    [Serializable]
    public sealed class StationProfile
    {
        public StationTypeConfig Target;
        public StationHealthRow[] Health;
    }

    [Serializable]
    public struct StationHealthRow
    {
        public int GalaxyLevel;
        public int StationLevel;
        public int MaxHealth;
        public int ExistingHealthPerTick;
        public bool Available;
    }
}
