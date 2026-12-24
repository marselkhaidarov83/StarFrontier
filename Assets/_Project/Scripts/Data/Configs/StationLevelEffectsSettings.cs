using System;
using UnityEngine;

[Serializable]
public sealed class StationLevelEffectsSettings
{
    [Range(1, 10)] public int Level = 1;
    [Tooltip("Максимальное здоровье в единицах. 0 — 400 + 50 за каждый уровень после первого.")]
    [Min(0)] public int MaxHealth;
    [SerializeField] private int[] maxHealthByGalaxyLevel = Array.Empty<int>();

    public int GetMaxHealth(int galaxyLevel)
    {
        int index = Mathf.Clamp(galaxyLevel, 1, 10) - 1;
        return maxHealthByGalaxyLevel != null && index < maxHealthByGalaxyLevel.Length &&
            maxHealthByGalaxyLevel[index] > 0 ? maxHealthByGalaxyLevel[index] : EffectiveMaxHealth;
    }

    public int EffectiveMaxHealth => MaxHealth > 0 ? MaxHealth : StationInfrastructureRules.DefaultMaxHealth(Level);
    [Range(0, 1)] public float RangerAttackProbability;
    [Min(0)] public float ScienceRate;
    [Tooltip("Здоровье за один завершённый игровой тик при отсутствии врагов. 0 — саморемонт отключён.")]
    [Min(0)] public int HealthPerTick = 1;
    [Min(0)] public float ModeledRecoveryMinutesPerPercent;
    [Min(0)] public float ModeledCivilianPopulationMultiplier;
    [Min(0)] public float ModeledRangerPopulationMultiplier;
    [Min(0)] public float ModeledMilitaryPopulationMultiplier;
    [Min(0)] public float ModeledMilitarySpawnIntervalMultiplier;
    [Tooltip("Варианты оплаты мгновенного восстановления разрушенной станции на этом уровне.")]
    public StationPaymentOptionsConfig RecoveryPayment;
    [Range(1, 10)] public int RequiredGalaxyLevel = 1;
}
