using System;
using System.Collections.Generic;

public partial class HangarService
{
    private const int DebugDurabilityDamage = 10;

    private sealed class RepairPlan
    {
        public bool RepairActiveHull;
        public HullEquipmentRuntimeState StoredHull;
        public readonly List<SystemNpcWeaponRuntimeState> Equipment = new();
        public long Price;
    }

    public long GetRepairPrice(HangarRepairScope scope, int slot, string itemId = null, bool warehouse = false) =>
        BuildRepairPlan(GetActiveShipState(), _market.CurrentMarket, scope, slot, itemId, warehouse)?.Price ?? 0;

    public bool TryRepair(HangarRepairScope scope, int slot, string itemId, bool warehouse, long quotedPrice, out string reason)
    {
        reason = "Ремонт недоступен.";
        if (_changingLoadout) return false;
        _changingLoadout = true;
        try
        {
            var player = _gameSessionService.State?.Player;
            var ship = GetActiveShipState();
            var market = _market.CurrentMarket;
            var plan = BuildRepairPlan(ship, market, scope, slot, itemId, warehouse);
            if (player == null || plan == null || plan.Price <= 0 || plan.Price > int.MaxValue) return false;
            if (plan.Price != quotedPrice)
            {
                reason = "Стоимость изменилась. Проверь новую цену.";
                return false;
            }
            if (player.Credits < plan.Price)
            {
                reason = "Недостаточно кредитов.";
                return false;
            }

            player.Credits -= (int)plan.Price;
            if (plan.RepairActiveHull)
            {
                ship.CurrentHull = ship.HullCapacity;
                RestoreHull(ship.InstalledHull);
            }
            RestoreHull(plan.StoredHull);
            var shield = ShipLoadoutRules.Component(ship, ShipComponentSlot.ShieldGenerator);
            bool repairedShield = shield != null && plan.Equipment.Contains(shield);
            foreach (var item in plan.Equipment)
                ShipLoadoutRules.RestoreEquipmentCondition(item);
            if (repairedShield) RefreshInstalledShield(ship);
            market.Revision++;

            if (plan.RepairActiveHull || repairedShield)
            {
                PublishLoadoutEvent(new ShipRepairedEvent(ship.ShipId));
                PublishLoadoutEvent(new ShipStatsChangedEvent(ship.ShipId));
            }
            PublishLoadoutEvent(new CreditsChangedEvent(player.Credits));
            PublishLoadoutEvent(new MarketStateChangedEvent(market.SystemId, market.PlanetId));
            PublishLoadoutEvent(new SaveNeedEvent("hangar_repair"));
            AppLog.Info(DebugLogChannel.Hangar, typeof(HangarService), "Repair completed | Scope=" + scope + " | Price=" + plan.Price);
            reason = string.Empty;
            return true;
        }
        finally { _changingLoadout = false; }
    }

    private RepairPlan BuildRepairPlan(ShipRuntimeData ship, MarketRuntimeData market, HangarRepairScope scope,
        int slot, string itemId, bool warehouse)
    {
        if (ship?.HasModularLoadout != true || market == null) return null;
        int hullPrice = LocationServicePrices.Price(_configService, LocationServicePrices.HullRepairItemId);

        var plan = new RepairPlan();
        bool hullSelected = slot == ShipLoadoutRules.HullSlot;
        if (scope == HangarRepairScope.FullShip || (scope == HangarRepairScope.Installed && hullSelected))
        {
            long missing = (long)ship.HullCapacity - Math.Max(0, ship.CurrentHull);
            if (missing > 0)
            {
                int fullRepair = _market.GetHullConfig(ship.InstalledHull?.ConfigId)?.BalancePrice.Repair ?? 0;
                if (hullPrice <= 0 && fullRepair <= 0) return null;
                plan.RepairActiveHull = true;
                plan.Price = RepairCost(fullRepair, hullPrice, missing, ship.HullCapacity);
            }
        }

        if (scope == HangarRepairScope.FullShip)
        {
            foreach (var item in ship.InstalledWeapons)
                if (!AddEquipmentRepair(plan, item)) return null;
            foreach (var item in ship.InstalledComponents)
                if (!AddEquipmentRepair(plan, item)) return null;
        }
        else if (scope == HangarRepairScope.Installed && !hullSelected)
        {
            if (!AddEquipmentRepair(plan, SelectedEquipment(ship, market, slot, null, false))) return null;
        }
        else if (scope == HangarRepairScope.Inventory && !string.IsNullOrEmpty(itemId))
        {
            if (hullSelected)
            {
                var hull = SelectedStoredHull(market, itemId, warehouse);
                if (hull == null || hull.MaximumDurability <= 0) return null;
                int missing = hull.MaximumDurability - hull.CurrentDurability;
                if (missing > 0)
                {
                    int fullRepair = _market.GetHullConfig(hull.ConfigId)?.BalancePrice.Repair ?? 0;
                    if (hullPrice <= 0 && fullRepair <= 0) return null;
                    plan.StoredHull = hull;
                    plan.Price = RepairCost(fullRepair, hullPrice, missing, hull.MaximumDurability);
                }
            }
            else if (!AddEquipmentRepair(plan, SelectedEquipment(ship, market, slot, itemId, warehouse)))
                return null;
        }
        return plan;
    }

    private bool AddEquipmentRepair(RepairPlan plan, SystemNpcWeaponRuntimeState item)
    {
        if (item == null || item.MaximumDurability <= 0 ||
            (item.CurrentDurability >= item.MaximumDurability && item.FractionalUsageWear <= 0d)) return true;
        var component = item.IsComponent ? GetComponent(item.ComponentConfigId) : null;
        string priceItemId = item.IsComponent
            ? (component != null ? LocationServicePrices.ComponentRepairItemId(component.Slot) : null)
            : LocationServicePrices.WeaponRepairItemId;
        int unitPrice = LocationServicePrices.Price(_configService, priceItemId);
        int fullRepair = EquipmentBalancePrice.For(item.IsComponent
            ? (BaseConfig)component : _configService.GetWeaponConfigById(item.WeaponConfigId)).Repair;
        if (unitPrice <= 0 && fullRepair <= 0) return false;
        long missing = (long)item.MaximumDurability - Math.Max(0, item.CurrentDurability);
        long cost = RepairCost(fullRepair, unitPrice, Math.Max(1L, missing), item.MaximumDurability);
        if (cost > int.MaxValue - plan.Price) return false;
        plan.Equipment.Add(item);
        plan.Price += cost;
        return true;
    }

    private static long RepairCost(int fullPrice, int unitPrice, long missing, int maximum) =>
        fullPrice > 0 && maximum > 0
            ? Math.Max(1L, (fullPrice * missing + maximum - 1) / maximum)
            : missing * unitPrice;

    private static void RestoreHull(HullEquipmentRuntimeState hull)
    {
        if (hull != null) hull.CurrentDurability = hull.MaximumDurability;
    }

    private static HullEquipmentRuntimeState SelectedStoredHull(MarketRuntimeData market, string itemId, bool warehouse) =>
        warehouse ? market.PersonalHulls?.Find(x => x?.InstanceId == itemId) : null;

    private SystemNpcWeaponRuntimeState SelectedEquipment(ShipRuntimeData ship, MarketRuntimeData market,
        int slot, string itemId, bool warehouse)
    {
        if (slot < ShipLoadoutRules.FirstComponentSlot || slot >= ShipLoadoutRules.TotalSlots) return null;
        bool component = slot < ShipLoadoutRules.FirstWeaponSlot;
        if (string.IsNullOrEmpty(itemId))
            return component
                ? ShipLoadoutRules.Component(ship, (ShipComponentSlot)(slot - ShipLoadoutRules.FirstComponentSlot))
                : ShipLoadoutRules.Weapon(ship, slot - ShipLoadoutRules.FirstWeaponSlot);

        var inventory = warehouse ? market.PersonalEquipment : ship.CargoEquipment;
        var item = inventory?.Find(x => x?.InstanceId == itemId && x.IsComponent == component);
        if (component && item != null &&
            GetComponent(item.ComponentConfigId)?.Slot != (ShipComponentSlot)(slot - ShipLoadoutRules.FirstComponentSlot)) return null;
        return item;
    }

    public bool TryDebugDamageSelection(int slot, string itemId, bool warehouse, out string reason) =>
        TryDebugDamageSelection(slot, itemId, warehouse, minimumHull: 0, out reason);

    public bool TryDebugDamageInstalledHull(out string reason) =>
        TryDebugDamageSelection(ShipLoadoutRules.HullSlot, null, warehouse: false, minimumHull: 1, out reason);

    private bool TryDebugDamageSelection(int slot, string itemId, bool warehouse, int minimumHull, out string reason)
    {
        reason = "Выбери оборудование с ненулевой прочностью.";
        if (_changingLoadout) return false;
        _changingLoadout = true;
        try
        {
            var ship = GetActiveShipState();
            var market = _market.CurrentMarket;
            bool activeHull = slot == ShipLoadoutRules.HullSlot && string.IsNullOrEmpty(itemId);
            if (ship?.HasModularLoadout != true || (!activeHull && market == null)) return false;
            bool activeShield = false;
            int before;
            int after;
            if (slot == ShipLoadoutRules.HullSlot)
            {
                var hull = activeHull ? ship.InstalledHull : SelectedStoredHull(market, itemId, warehouse);
                if (!activeHull && hull == null) return false;
                before = activeHull ? ship.CurrentHull : hull.CurrentDurability;
                if (before <= minimumHull)
                {
                    if (minimumHull > 0) reason = "У корпуса осталась минимальная прочность.";
                    return false;
                }
                after = Math.Max(minimumHull, before - DebugDurabilityDamage);
                if (hull != null) hull.CurrentDurability = after;
                if (activeHull) ship.CurrentHull = after;
            }
            else
            {
                var item = SelectedEquipment(ship, market, slot, itemId, warehouse);
                before = item?.CurrentDurability ?? 0;
                if (!DamageEquipmentDurability(item)) return false;
                activeShield = item == ShipLoadoutRules.Component(ship, ShipComponentSlot.ShieldGenerator);
                if (activeShield) RefreshInstalledShield(ship);
                after = item.CurrentDurability;
            }

            if (market != null) market.Revision++;
            if (activeHull || activeShield) PublishLoadoutEvent(new ShipStatsChangedEvent(ship.ShipId));
            if (market != null)
                PublishLoadoutEvent(new MarketStateChangedEvent(market.SystemId, market.PlanetId));
            if (activeHull) PublishLoadoutEvent(new ShipEquipmentChangedEvent(ship.ShipId));
            PublishLoadoutEvent(new SaveNeedEvent("hangar_debug_damage"));
            reason = $"Урон {before - after} ед. Прочность {before} → {after}.";
            AppLog.Info(DebugLogChannel.Hangar, typeof(HangarService), reason);
            return true;
        }
        finally { _changingLoadout = false; }
    }

    public bool TryDebugDamageInstalledEquipment(out string reason)
    {
        reason = "Оборудование сейчас недоступно.";
        if (_changingLoadout) return false;
        var ship = GetActiveShipState();
        if (ship?.HasModularLoadout != true) return false;

        _changingLoadout = true;
        try
        {
            var market = _market.CurrentMarket;
            int damaged = 0;
            foreach (var item in ship.InstalledComponents)
                if (DamageEquipmentDurability(item)) damaged++;
            foreach (var item in ship.InstalledWeapons)
                if (DamageEquipmentDurability(item)) damaged++;
            if (damaged == 0)
            {
                reason = "На корабле нет установленных модулей или орудий с ненулевой прочностью.";
                return false;
            }

            RefreshInstalledShield(ship);
            PublishLoadoutEvent(new ShipStatsChangedEvent(ship.ShipId));
            if (market != null)
            {
                market.Revision++;
                PublishLoadoutEvent(new MarketStateChangedEvent(market.SystemId, market.PlanetId));
            }
            PublishLoadoutEvent(new ShipEquipmentChangedEvent(ship.ShipId));
            PublishLoadoutEvent(new SaveNeedEvent("hangar_debug_damage_installed"));
            reason = $"Повреждено модулей и орудий: {damaged}. Прочность каждого снижена на {DebugDurabilityDamage} ед. до минимума 0.";
            return true;
        }
        finally { _changingLoadout = false; }
    }

    public bool TryDebugBreakRepairDroid(out string reason) =>
        TryDebugBreakComponent(ShipComponentSlot.RepairDroid, out reason);

    public bool TryDebugBreakComponent(ShipComponentSlot slot, out string reason)
    {
        reason = "Оборудование сейчас недоступно.";
        if (_changingLoadout) return false;

        var (name, saveReason) = slot switch
        {
            ShipComponentSlot.RepairDroid => ("Ремонтный дроид", "debug_break_repair_droid"),
            ShipComponentSlot.Radar => ("Радар", "debug_break_radar"),
            ShipComponentSlot.Scanner => ("Сканер", "debug_break_scanner"),
            ShipComponentSlot.Grabber => ("Захват", "debug_break_grabber"),
            ShipComponentSlot.FuelTank => ("Топливный бак", "debug_break_fuel_tank"),
            _ => (string.Empty, string.Empty)
        };
        if (string.IsNullOrEmpty(name)) return false;

        var ship = GetActiveShipState();
        var component = ship?.HasModularLoadout == true
            ? ShipLoadoutRules.Component(ship, slot)
            : null;
        if (component == null)
        {
            reason = $"{name} не установлен на активном корабле.";
            return false;
        }

        int previous = component.CurrentDurability;
        if (previous <= 0)
        {
            reason = $"{name} уже имеет нулевую прочность.";
            return false;
        }

        _changingLoadout = true;
        try
        {
            component.CurrentDurability = 0;
            PublishLoadoutEvent(new ShipEquipmentChangedEvent(ship.ShipId));
            PublishLoadoutEvent(new SaveNeedEvent(saveReason));
            reason = $"{name}. Прочность: {previous} → 0.";
            return true;
        }
        finally { _changingLoadout = false; }
    }

    public bool TryDebugRepairComponent(ShipComponentSlot slot, out string reason)
    {
        reason = "Оборудование сейчас недоступно.";
        if (_changingLoadout) return false;

        var (name, saveReason) = slot switch
        {
            ShipComponentSlot.Radar => ("Радар", "debug_repair_radar"),
            ShipComponentSlot.Scanner => ("Сканер", "debug_repair_scanner"),
            ShipComponentSlot.FuelTank => ("Топливный бак", "debug_repair_fuel_tank"),
            _ => (string.Empty, string.Empty)
        };
        if (string.IsNullOrEmpty(name)) return false;

        var ship = GetActiveShipState();
        var component = ShipLoadoutRules.Component(ship, slot);
        if (component == null)
        {
            reason = $"{name} не установлен на активном корабле.";
            return false;
        }
        if (component.CurrentDurability == component.MaximumDurability && component.FractionalUsageWear <= 0d)
        {
            reason = $"{name} уже полностью исправен.";
            return false;
        }

        _changingLoadout = true;
        try
        {
            int previous = component.CurrentDurability;
            ShipLoadoutRules.RestoreEquipmentCondition(component);
            PublishLoadoutEvent(new ShipEquipmentChangedEvent(ship.ShipId));
            PublishLoadoutEvent(new SaveNeedEvent(saveReason));
            reason = $"{name} отремонтирован. Прочность: {previous} → {component.CurrentDurability}.";
            return true;
        }
        finally { _changingLoadout = false; }
    }

    public bool TryDebugSetEngineDurability(int percent, out string reason)
    {
        reason = "Двигатель сейчас недоступен.";
        if (_changingLoadout || percent is not (0 or 50 or 100)) return false;

        var ship = GetActiveShipState();
        var engine = ShipLoadoutRules.Component(ship, ShipComponentSlot.Engine);
        if (engine == null || engine.MaximumDurability <= 0)
        {
            reason = "На активном корабле нет установленного двигателя с заданной прочностью.";
            return false;
        }

        int target = (int)((long)engine.MaximumDurability * percent / 100);
        int previous = engine.CurrentDurability;
        if (previous == target && engine.FractionalUsageWear <= 0d)
        {
            reason = $"Прочность двигателя уже {target}/{engine.MaximumDurability}.";
            return false;
        }

        _changingLoadout = true;
        try
        {
            ShipLoadoutRules.RestoreEquipmentCondition(engine);
            engine.CurrentDurability = target;
            PublishLoadoutEvent(new ShipEquipmentChangedEvent(ship.ShipId));
            PublishLoadoutEvent(new ShipStatsChangedEvent(ship.ShipId));
            PublishLoadoutEvent(new SaveNeedEvent("debug_set_engine_durability"));
            reason = $"Прочность двигателя: {previous} → {target}/{engine.MaximumDurability}.";
            return true;
        }
        finally { _changingLoadout = false; }
    }

    public bool TryDebugBreakWeapon(out string reason)
    {
        reason = "Оборудование сейчас недоступно.";
        if (_changingLoadout) return false;

        var ship = GetActiveShipState();
        if (ship?.HasModularLoadout != true || ship.InstalledWeapons == null) return false;

        SystemNpcWeaponRuntimeState weapon = null;
        foreach (var installed in ship.InstalledWeapons)
        {
            if (installed is { CurrentDurability: > 0 } && (weapon == null || installed.SlotIndex < weapon.SlotIndex))
                weapon = installed;
        }

        if (weapon == null)
        {
            reason = "На корабле нет установленного оружия с ненулевой прочностью.";
            return false;
        }

        _changingLoadout = true;
        try
        {
            int previous = weapon.CurrentDurability;
            weapon.CurrentDurability = 0;
            PublishLoadoutEvent(new ShipEquipmentChangedEvent(ship.ShipId));
            PublishLoadoutEvent(new SaveNeedEvent("debug_break_weapon"));
            reason = $"Прочность оружия в слоте {weapon.SlotIndex + 1}: {previous} → 0.";
            return true;
        }
        finally { _changingLoadout = false; }
    }

    private static bool DamageEquipmentDurability(SystemNpcWeaponRuntimeState item)
    {
        if (item == null || item.CurrentDurability <= 0) return false;
        item.CurrentDurability = Math.Max(0, item.CurrentDurability - DebugDurabilityDamage);
        return true;
    }
}
