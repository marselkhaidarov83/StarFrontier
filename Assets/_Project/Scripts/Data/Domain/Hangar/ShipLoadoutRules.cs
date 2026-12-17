using System;
using System.Collections.Generic;
using UnityEngine;

public static class ShipLoadoutRules
{
    public const string EngineNotInstalledMessage = "Двигатель не установлен. Взлет не возможен";
    public const string BrokenFuelTankMessage = "Топливный бак сломан. Перелёт невозможен.";
    public const string FuelTankNotInstalledMessage = "Топливный бак не установлен. Перелет невозможен";

    public const int WeaponSlots = 5;
    public const int ComponentSlots = 7;
    public const int HullSlot = 0;
    public const int FirstComponentSlot = 1;
    public const int FirstWeaponSlot = FirstComponentSlot + ComponentSlots;
    public const int TotalSlots = FirstWeaponSlot + WeaponSlots;
    public const int ModuleSlots = 0;

    public static HullConfig SelectedHull(AllyConfig config, ShipRuntimeData ship) =>
        config?.HullGroup?.Resolve(ship?.InstalledHull?.ConfigId);

    public static SystemNpcWeaponRuntimeState Component(SystemNpcRuntimeState npc, ShipComponentSlot slot) =>
        npc?.InstalledComponents?.Find(component => component != null && component.SlotIndex == (int)slot);

    public static ShipEquipmentRuntimeStats ComponentStats(SystemNpcRuntimeState npc, ShipComponentSlot slot,
        Func<string, ItemConfig> resolve)
    {
        var item = Component(npc, slot);
        var config = item != null ? resolve(item.ComponentConfigId) as ShipEquipmentConfig : null;
        return config != null && config.Slot == slot ? item.GetComponentStats(config) : null;
    }

    public static int AvailableWeapons(AllyConfig hull, HullConfig selected = null) =>
        Mathf.Clamp(selected != null ? selected.WeaponSlotCount : hull != null ? hull.WeaponSlotCount : 0, 0, WeaponSlots);

    public static bool Supports(AllyConfig hull, ShipComponentSlot slot, HullConfig selected = null)
    {
        int index = (int)slot;
        return hull != null && index >= 0 && index < ComponentSlots &&
            ((selected != null ? selected.AvailableComponentSlots : hull.AvailableComponentSlots) & (ShipComponentSlots)(1 << index)) != 0;
    }

    public static bool IsComponentMissing(ShipRuntimeData ship, ShipComponentSlot slot) =>
        ship?.HasModularLoadout == true && string.IsNullOrEmpty(ComponentId(ship, slot));

    public static string ComponentId(ShipRuntimeData ship, ShipComponentSlot slot)
    {
        return Component(ship, slot)?.ComponentConfigId ?? string.Empty;
    }

    public static SystemNpcWeaponRuntimeState Component(ShipRuntimeData ship, ShipComponentSlot slot) =>
        ship?.InstalledComponents?.Find(component => component != null && component.SlotIndex == (int)slot);

    private static int ShieldDurability(int field, int capacity, int maximum)
    {
        if (field <= 0 || maximum <= 0) return 0;
        return Math.Max(1, (int)((long)field * maximum / capacity));
    }

    public static void SetShieldHealth(ShipRuntimeData ship, int field)
    {
        var generator = Component(ship, ShipComponentSlot.ShieldGenerator);
        int capacity = generator?.ComponentStats?.ShieldCapacity ?? 0;
        ship.CurrentShield = generator == null && ship.HasModularLoadout ? 0 : Math.Max(0, field);
        if (capacity <= 0 || generator.MaximumDurability <= 0) return;

        ship.CurrentShield = Math.Min(ship.CurrentShield, capacity);
        generator.ShieldDamageTaken = capacity - ship.CurrentShield;
        generator.CurrentDurability = ShieldDurability(ship.CurrentShield, capacity, generator.MaximumDurability);
    }

    public static int RemainingShield(SystemNpcWeaponRuntimeState generator)
    {
        int capacity = generator?.ComponentStats?.ShieldCapacity ?? 0;
        if (capacity <= 0 || generator.MaximumDurability <= 0 || generator.CurrentDurability <= 0) return 0;
        int field = capacity - Mathf.Clamp(generator.ShieldDamageTaken, 0, capacity);
        if (ShieldDurability(field, capacity, generator.MaximumDurability) == generator.CurrentDurability)
            return field;

        // Equipment with only a condition value (older saves or direct equipment damage).
        long scaled = (long)capacity * Math.Min(generator.CurrentDurability, generator.MaximumDurability);
        return (int)((scaled + generator.MaximumDurability - 1) / generator.MaximumDurability);
    }

    public static void RestoreEquipmentCondition(SystemNpcWeaponRuntimeState item)
    {
        item.CurrentDurability = item.MaximumDurability;
        item.FractionalUsageWear = 0d;
        item.ShieldDamageTaken = 0;
    }

    public static SystemNpcWeaponRuntimeState Weapon(ShipRuntimeData ship, int index) =>
        ship?.InstalledWeapons?.Find(weapon => weapon != null && weapon.SlotIndex == index);

    public static string HullEquipmentId(string allyConfigId) => "hull_" + allyConfigId;

    public static HullEquipmentRuntimeState CurrentHull(ShipRuntimeData ship, AllyConfig config)
    {
        if (ship == null || config == null) return null;
        var installed = ship.InstalledHull;
        int maximum = Mathf.Max(1, ship.HullCapacity > 0 ? ship.HullCapacity : config.BaseHull);
        return new HullEquipmentRuntimeState
        {
            ConfigId = HullEquipmentRuntimeState.IsEmptyPlaceholder(installed) ? HullEquipmentId(config.Id) : installed.ConfigId,
            InstanceId = HullEquipmentRuntimeState.IsEmptyPlaceholder(installed) ? "installed-hull:" + ship.ShipId : installed.InstanceId,
            MaximumDurability = maximum,
            CargoCapacity = installed != null && installed.CargoCapacity > 0 ? installed.CargoCapacity : ship.CargoCapacity,
            Acceleration = installed?.Acceleration ?? config.BaseAccelerationMin,
            CurrentDurability = Mathf.Clamp(ship.CurrentHull, 0, maximum)
        };
    }

    public static void Initialize(ShipRuntimeData ship, AllyConfig hull, Func<string, WeaponConfig> weapons, HullConfig selected = null)
    {
        if (ship == null || hull == null || ship.HasModularLoadout) return;

        selected ??= hull.HullGroup?.PickRandom();
        if (selected == null) throw new InvalidOperationException("Ship has no hull group: " + hull.Id);
        if (HullEquipmentRuntimeState.IsEmptyPlaceholder(ship.InstalledHull))
            ship.InstalledHull = selected.CreateRuntimeState("installed-hull:" + ship.ShipId);
        ship.HullCapacity = ship.InstalledHull.MaximumDurability;
        ship.CargoCapacity = ship.InstalledHull.CargoCapacity;
        ship.InstalledComponents = new List<SystemNpcWeaponRuntimeState>();
        if (hull.EquipmentGroup != null)
            foreach (var component in hull.EquipmentGroup.PickComponents(selected.AvailableComponentSlots))
                if (component != null && Supports(hull, component.Slot, selected))
                    ship.InstalledComponents.Add(SystemNpcWeaponRuntimeState.NewComponent(component,
                        "installed-component:" + ship.ShipId + ":" + (int)component.Slot, (int)component.Slot));

        ship.InstalledWeapons = new List<SystemNpcWeaponRuntimeState>();
        ship.CargoEquipment ??= new List<SystemNpcWeaponRuntimeState>();
        var previousWeapons = ship.EquippedWeaponIds;
        ship.EquippedWeaponIds = new List<string>(WeaponSlots);
        for (int i = 0; i < WeaponSlots; i++) ship.EquippedWeaponIds.Add(string.Empty);
        if (previousWeapons != null)
            for (int i = 0; i < previousWeapons.Count; i++)
            {
                string id = previousWeapons[i];
                if (string.IsNullOrWhiteSpace(id)) continue;
                var config = weapons(id);
                if (config == null) continue;
                string instanceId = "installed-weapon:" + ship.ShipId + ":" + i;
                var weapon = new SystemNpcWeaponRuntimeState
                {
                    InstanceId = instanceId,
                    WeaponConfigId = id,
                    CurrentDurability = config.MaximumDurability,
                    MaximumDurability = config.MaximumDurability,
                    RolledStats = config.RollRuntimeStats(StableSeed(instanceId))
                };
                if (i < AvailableWeapons(hull, selected))
                {
                    weapon.SlotIndex = i;
                    ship.EquippedWeaponIds[i] = id;
                    ship.InstalledWeapons.Add(weapon);
                }
                else ship.CargoEquipment.Add(weapon);
            }

        ship.InstalledHull = CurrentHull(ship, hull);
        if (ship.HullCapacity <= 0) ship.HullCapacity = ship.InstalledHull.MaximumDurability;
        ship.HasModularLoadout = true;
    }

    private static int StableSeed(string value)
    {
        unchecked
        {
            int hash = 17;
            foreach (char c in value) hash = hash * 31 + c;
            return hash;
        }
    }
}
