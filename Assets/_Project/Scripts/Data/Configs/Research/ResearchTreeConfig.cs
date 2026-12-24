using System;
using UnityEngine;

[Serializable] public sealed class ResearchDependency
{
    public ResearchUpgrade Upgrade;
    [Range(1, 10)] public int RequiredLevel = 1;
}
[Serializable] public sealed class ResearchNodeLevel
{
    [Range(1, 10)] public int Level = 1;
    [Range(1, 10)] public int RequiredGalaxyLevel = 1;
    [Tooltip("Требуемые уровни исследований для запуска именно этого уровня.")]
    public ResearchDependency[] Dependencies = Array.Empty<ResearchDependency>();
    public StationPaymentOption[] PaymentOptions = Array.Empty<StationPaymentOption>();
    [TextArea] public string EffectDescription;
    public ResearchEffectValue[] Effects = Array.Empty<ResearchEffectValue>();
    [Min(0)] public float ModeledDurationSecondsAtMaxAcceleration;
    [Min(0)] public int FullAccelerationDiamondCost;
    public bool HasModeledEffectFraction;
    public float ModeledEffectFraction;
    public bool HasModeledDependency;
    public ResearchUpgrade ModeledDependency;
    [Range(0, 10)] public int ModeledDependencyLevel;
}
[Serializable] public sealed class ResearchNode
{
    public ResearchUpgrade Upgrade;
    public string Title;
    [TextArea] public string Description;
    [TextArea] public string DesignNotes;
    public Sprite Icon;
    [Range(1, 10)] public int MaxLevel = 10;
    [Range(1, 10)] public int RequiredGalaxyLevel = 1;
    [Tooltip("Стартовый уровень исследования, заданный в конфиге.")]
    [Range(0, 10)] public int StartingLevel;
    public ResearchNodeLevel[] Levels = Array.Empty<ResearchNodeLevel>();
}
[CreateAssetMenu(menuName = "StarFrontier/Configs/Research/Tree")]
public sealed class ResearchTreeConfig : BaseConfig
{
    public ModeledAssetParameter[] ResearchModelParameters = System.Array.Empty<ModeledAssetParameter>();

    public ResearchBranchConfig[] Branches = Array.Empty<ResearchBranchConfig>();
}
