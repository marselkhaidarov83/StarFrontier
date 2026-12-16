using System;
using UnityEngine;

[Serializable]
public sealed class SystemNpcWeaponRuntimeState
{
    // Instance identity survives transfer into a space-loot object.
    public string InstanceId;
    public WeaponRuntimeStats RolledStats;
    public int CurrentDurability;
    public int MaximumDurability;
    public double FractionalUsageWear;
    [SerializeField, HideInInspector] private int DurabilityPercent = -1;
    // The same cargo, trade and loot record carries typed ship components.
    public string ComponentConfigId;
    public int StoredFuel;
    // Preserve exact field loss when shield capacity and durability have different scales.
    public int ShieldDamageTaken;
    public ShipEquipmentRuntimeStats ComponentStats;
    public bool IsComponent => !string.IsNullOrEmpty(ComponentConfigId);
    public string EquipmentConfigId => IsComponent ? ComponentConfigId : WeaponConfigId;

    public void MigrateDurability()
    {
        if (MaximumDurability != 0 || IsComponent) return;
        MaximumDurability = 100;
        CurrentDurability = DurabilityPercent == -1 ? 100 : DurabilityPercent;
        DurabilityPercent = -1;
    }

    public ShipEquipmentRuntimeStats GetComponentStats(ShipEquipmentConfig config)
    {
        if (config == null) return null;
        if (ComponentStats == null)
        {
            ComponentStats = config.RollRuntimeStats(ShipEquipmentConfig.StableSeed(InstanceId));
            if (RolledStats.CargoSize > 0) ComponentStats.CargoSize = RolledStats.CargoSize;
        }
        return ComponentStats;
    }

    public static SystemNpcWeaponRuntimeState NewComponent(ShipEquipmentConfig config, string instanceId, int slot = -1)
    {
        var stats = config.RollRuntimeStats(ShipEquipmentConfig.StableSeed(instanceId));
        return new SystemNpcWeaponRuntimeState
        {
            InstanceId = instanceId, ComponentConfigId = config.Id, SlotIndex = slot,
            CurrentDurability = config.MaximumDurability, MaximumDurability = config.MaximumDurability,
            ComponentStats = stats, RolledStats = new WeaponRuntimeStats { CargoSize = stats.CargoSize }
        };
    }
    public int SlotIndex = -1;
    public string WeaponConfigId;
    // Preserve the first loot source through cargo, saves, and repeated ejection.
    public bool HasLootOrigin;
    public SystemNpcType LootOriginNpcType;
    public string LootOriginNpcConfigId;

    public int LastShotTick = -1;
    public int NextAllowedShotTick = 0;

    public float CooldownRemainingSeconds;
    public float ShotDistance;

    public bool CanShootAtTick(int currentTick)
    {
        return LastShotTick != currentTick && currentTick >= NextAllowedShotTick;
    }

    public void MarkShotAtTick(int currentTick, int cooldownTicks)
    {
        LastShotTick = currentTick;
        NextAllowedShotTick = currentTick + Math.Max(1, cooldownTicks);
    }

    public bool CanShootOnTick(int currentTick)
    {
        return CanShootAtTick(currentTick);
    }

    public void MarkShot(int currentTick, float cooldownSeconds)
    {
        LastShotTick = currentTick;
        CooldownRemainingSeconds = cooldownSeconds;
    }

    public void TickCooldown(float deltaTime)
    {
        if (CooldownRemainingSeconds <= 0f)
            return;

        CooldownRemainingSeconds -= deltaTime;

        if (CooldownRemainingSeconds < 0f)
            CooldownRemainingSeconds = 0f;
    }
}
