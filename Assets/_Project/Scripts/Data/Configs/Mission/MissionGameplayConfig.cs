using UnityEngine;

[CreateAssetMenu(fileName = "mission_gameplay", menuName = "StarFrontier/Configs/Mission/Gameplay")]
public sealed class MissionGameplayConfig : BaseConfig
{
    public MissionLevelRewards[] BalanceRewards = System.Array.Empty<MissionLevelRewards>();
    public ModeledAssetParameter[] MissionModelParameters = System.Array.Empty<ModeledAssetParameter>();

    [Min(0)] public float RewardResearchPerLevel;
    [Min(0)] public float RewardResearchCap;
    [Min(0)] public float ModeledCargoBaseMultiplier;
    [Min(0)] public float ModeledCargoLoadMultiplier;
    [Min(0)] public float ModeledVipMissionRewardMultiplier;
    [Min(0)] public float ModeledVipRouteRewardMultiplier;
    [Range(0, 1)] public float ModeledDefenseLootShare;
    [Range(0, 1)] public float ModeledLiberationLootShare;

    public MissionLevelRewards? GetBalanceRewards(int level)
    {
        int index = Mathf.Clamp(level, 1, 10) - 1;
        return BalanceRewards != null && index < BalanceRewards.Length ? BalanceRewards[index] : null;
    }

    [Header("Кредиты за личное убийство при победе")]
    [Min(0)] public int DefenseKillRewardDeflator = 100;
    [Min(0)] public int LiberationKillRewardDeflator = 100;

    [Header("Тексты защиты")]
    [SerializeField] private string defenseTitlePattern;
    [SerializeField] [TextArea] private string defenseDescriptionPattern;
    [SerializeField] private MissionOutcomeTexts defenseOutcomeTexts;

    [Header("Тексты освобождения")]
    [SerializeField] private string liberationTitlePattern;
    [SerializeField] [TextArea] private string liberationDescriptionPattern;
    [SerializeField] private MissionOutcomeTexts liberationOutcomeTexts;

    public string DefenseTitlePattern => defenseTitlePattern;
    public string DefenseDescriptionPattern => defenseDescriptionPattern;
    public MissionOutcomeTexts DefenseOutcomeTexts => defenseOutcomeTexts;
    public string LiberationTitlePattern => liberationTitlePattern;
    public string LiberationDescriptionPattern => liberationDescriptionPattern;
    public MissionOutcomeTexts LiberationOutcomeTexts => liberationOutcomeTexts;
}

[System.Serializable]
public struct MissionLevelRewards
{
    public int Delivery;
    public int Recon;
    public int DefensePerEnemy;
    public int LiberationPerEnemy;
    public int RouteOpen;
    public int RouteUpgrade;
}
