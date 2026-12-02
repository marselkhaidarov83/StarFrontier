/* Data proposals for later asset application. Does not write Unity assets. */
const fs = require('fs');
const path = require('path');
const source = require('./loot_source_snapshot_v0_3.json');
const integer = require('./integer_profile_snapshot_v0_2.json');
const fit = require('./loot_cargo_fit_v0_4.json');
const {createFullLootModel} = require('./full_loot_v0_3.js');

function exportProposals({equipmentBudgets=null}={}) {
    const model = createFullLootModel({equipmentBudgets});
    const proposedGroups = new Map(integer.proposedGroups.map(group => [group.id, group]));
    const previous = new Map(), hullRows = [], includedHulls = new Set();
    for (const actor of [...source.actors].sort((a, b) => a.level - b.level || a.id.localeCompare(b.id))) {
        const ranger = source.actors.find(row => row.id === 'ally_ranger_L' + String(actor.level).padStart(2, '0') + '_01');
        const originalRangerHull = source.hulls[ranger.hulls[0].hullId];
        const rangerFit = fit.rows.find(row => row.level === actor.level);
        for (const rolledHull of actor.hulls) {
            const hull = source.hulls[rolledHull.hullId];
            if (includedHulls.has(hull.id)) continue;
            includedHulls.add(hull.id);
            const family = hull.id.replace(/_L\d\d_/, '_Lxx_');
            const weaponMaximum = Math.max(...actor.weaponGroups.map(id => {
                const group = proposedGroups.get(id) || source.weaponGroups[id];
                return group.weapons.slice(0, hull.weaponSlots).reduce((sum, id) => sum + source.equipment[id].cargoMax, 0);
            }));
            const componentMaximum = rolledHull.slots.reduce((sum, slot) => sum +
                Math.max(...slot.equipment.map(id => source.equipment[id].cargoMax)), 0);
            const initialCargo = source.tables[actor.lootTable].initialCargo.reduce((sum, batch) =>
                sum + batch.quantity * batch.unitMass, 0);
            const ratio = hull.cargoMin / originalRangerHull.cargoMin;
            let minimum = Math.ceil(Math.max(hull.cargoMin, rangerFit.proposedCargoCapacityMin * ratio,
                weaponMaximum + componentMaximum + initialCargo, (previous.get(family) || 0) + 1) / 10) * 10;
            if (actor.id.startsWith('ally_ranger_')) minimum = rangerFit.proposedCargoCapacityMin;
            const maximum = minimum + hull.cargoMax - hull.cargoMin;
            previous.set(family, minimum);
            hullRows.push({assetId: hull.id, path: hull.path, guid: hull.guid, actorId: actor.id,
                level: actor.level, numericalStatus: 'ASSUMPTION', originalCargoMin: hull.cargoMin,
                originalCargoMax: hull.cargoMax, originalRoleRatioToRanger: ratio,
                maximumInstalledMass: weaponMaximum + componentMaximum, initialCargoMass: initialCargo,
                values: {CargoCapacityMin: minimum, CargoCapacityMax: maximum},
                basis: actor.id.startsWith('ally_ranger_') ? 'Fitted 20%/50% equipment pickup demand'
                    : 'Preserved role cargo ratio with a full-installed-and-initial-cargo lower bound'});
        }
    }
    return {
        version: 'loot-and-cargo-proposals-v0.4', numericalStatus: 'ASSUMPTION', sourceHead: source.sourceHead,
        catalog: model.proposedCatalog, lootRules: model.proposedGeneratedRows, hullCargo: hullRows,
        serviceItems: [
            ['item_fuel_cells_01', 3, false, 'Fuel units'],
            ['item_repair_01', 1, false, 'Hull health points'],
            ['item_repair_shield_generator_01', 1, true, 'Shield health points in the intended restoration service'],
        ].map(([id, value, requiresImplementation, units]) => ({assetId: id,
            path: source.items[id].path, guid: source.items[id].guid,
            originalBasePrice: source.items[id].basePrice, values: {basePrice: value},
            requiresImplementation, units})),
        plannedParameters: [{name: 'RepairDroidCycleSeconds', value: 10,
            existingSerializedField: false, requiresImplementation: true,
            note: 'Logical calculation parameter; final serialized name is not prescribed'}],
        unaddressedHullsInThisBlock: Object.keys(source.hulls).filter(id => !includedHulls.has(id)),
        notes: [
            'Only serialized value fields and referenced GUIDs are asset payload; paths/IDs/basis are audit metadata',
            'Catalog entries match by equipment identity; generated rows upsert at threshold 100 by kind and item',
            'Tutorial and legacy hulls are listed separately, not silently changed',
            'Role scaling is a provisional numerical choice; only the Ranger baseline has the pickup-demand fit',
        ],
    };
}
module.exports = {exportProposals};
if (require.main === module) {
    const result = exportProposals();
    fs.writeFileSync(path.join(__dirname, 'proposed_loot_and_cargo_rows_v0_4.json'), JSON.stringify(result, null, 2) + '\n');
    const proposed = createFullLootModel(), current = createFullLootModel({priceMode: 'current',
        proposedEnemyCredits: false, proposedAllyCurrencies: false});
    fs.writeFileSync(path.join(__dirname, 'full_loot_actor_yields_v0_3.json'), JSON.stringify({
        parameters: proposed.parameters, sourceHead: source.sourceHead,
        rows: source.actors.map(actor => ({id: actor.id, current: current.expectedActorYield(actor.id),
            proposed: proposed.expectedActorYield(actor.id)})),
    }, null, 2) + '\n');
    process.stdout.write(JSON.stringify({catalogRows: result.catalog.length,
        lootTables: result.lootRules.length, generatedRows: result.lootRules.reduce((sum, row) =>
            sum + row.appendGenerated.length, 0), hullRows: result.hullCargo.length,
        unaddressedHulls: result.unaddressedHullsInThisBlock}) + '\n');
}
