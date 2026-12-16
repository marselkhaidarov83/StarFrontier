public enum HangarRepairScope
{
    Installed,
    FullShip,
    Inventory
}

public interface IHangarService
{
    ShipRuntimeData GetActiveShipState();
    AllyConfig GetActiveShipData();
    ShipStats GetActiveShipStats();

    HangarOperationResult SwitchShip(string shipId);

    HangarOperationResult EquipWeapon(string weaponId);
    HangarOperationResult UnequipWeapon(string weaponId);

    HangarOperationResult EquipModule(string moduleId);
    HangarOperationResult UnequipModule(string moduleId);

    bool TryChangeLoadout(int slot, string itemId, bool warehouse, out string reason);

    bool TryRemoveAllEquipment(bool warehouse, out string reason);

    bool TryDebugDamageSelection(int slot, string itemId, bool warehouse, out string reason);
    bool TryDebugDamageInstalledHull(out string reason);
    bool TryDebugDamageInstalledEquipment(out string reason);
    bool TryDebugBreakRepairDroid(out string reason);
    bool TryDebugBreakComponent(ShipComponentSlot slot, out string reason);
    bool TryDebugRepairComponent(ShipComponentSlot slot, out string reason);
    bool TryDebugSetEngineDurability(int percent, out string reason);
    bool TryDebugBreakWeapon(out string reason);

    long GetRepairPrice(HangarRepairScope scope, int slot, string itemId = null, bool warehouse = false);
    bool TryRepair(HangarRepairScope scope, int slot, string itemId, bool warehouse, long quotedPrice, out string reason);
}
