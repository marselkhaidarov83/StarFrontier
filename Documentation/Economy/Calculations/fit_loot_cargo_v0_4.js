/* Fit both pickup targets from cached loot pools. Does not edit game assets. */
const fs = require('fs');
const path = require('path');
const source = require('./loot_source_snapshot_v0_3.json');
const integer = require('./integer_profile_snapshot_v0_2.json');
const {createFullLootModel} = require('./full_loot_v0_3.js');

function fitCargo({sampleCount = 10000, minimumRetention = 0.999} = {}, progress = () => {}) {
    const active = new Set(source.activeInvasionRuleIds), rows = [];
    let previousMinimum = 110;
    for (let level = 1; level <= 10; level++) {
        const levels = level === 1 ? [1, 1, 1] : level === 2 ? [1, 2, 2] : [level - 2, level - 1, level];
        const groups = source.invasionGroups.filter(group => active.has(group.ruleId) && group.galaxyLevel === level);
        if (!groups.length) throw new Error('Missing active invasion group at level ' + level);
        const distinct = new Map(groups.map(group => {
            const counts = [0, 0, 0];
            for (const entry of group.entries) counts[levels.indexOf(entry.level)] += entry.maximum;
            return [counts.join('/'), counts];
        }));
        const scenarios = [...distinct.values()].map(counts => ({name: 'defense', counts, pickup: 0.2}));
        if (level === 1) scenarios.push({name: 'liberation-trio', counts: [3, 0, 0], pickup: 0.5});
        else if (level === 2) scenarios.push({name: 'liberation-trio', counts: [1, 2, 0], pickup: 0.5},
            {name: 'liberation-trio', counts: [2, 1, 0], pickup: 0.5});
        else scenarios.push({name: 'liberation-trio', counts: [1, 1, 1], pickup: 0.5});
        if (level >= 8) scenarios.push({name: 'six-weak-target-capacity-bound', counts: [6, 0, 0], pickup: 0.5});
        const carriedReserve = 28, newAstraliteAllowance = Math.max(5 * (level + 1), 8 * level);
        const maxMass = Math.min(...Object.values(source.equipment).filter(item =>
            item.kind === 'component' && !item.enemyOnly && item.level === level && item.slot === 5)
            .map(item => item.grabberStrengthMin));
        const poolModel = createFullLootModel({cargoCapacity: Infinity, gearQuota: Infinity,
            carriedAstralites: carriedReserve, maxObjectMass: maxMass, enemyLevelMap: levels});
        const pools = scenarios.map(scenario => {
            const cases = [];
            for (let run = 0; run < sampleCount; run++) {
                const r = poolModel.resolve({state: poolModel.createState(run), killedByRank: scenario.counts,
                    collectionChance: scenario.pickup, cargo: Infinity, traceItems: true});
                if (r.weapons + r.components !== r.equipmentSelectedBeforeCargo) {
                    throw new Error('A grabber cannot lift selected equipment at level ' + level);
                }
                cases.push({dropped: r.equipmentDropped, selected: r.equipmentSelectedBeforeCargo,
                    slotMasses: r.soldItems.map(item => item.mass),
                    valueMasses: [...r.soldItems].sort((a, b) => b.value / b.mass - a.value / a.mass)
                        .map(item => item.mass)});
            }
            return {...scenario, cases};
        });
        function measure(gearQuota, pool, priority) {
            let selected = 0, picked = 0, dropped = 0;
            for (const row of pool.cases) {
                selected += row.selected; dropped += row.dropped;
                let used = 0;
                for (const mass of priority === 'slot-order' ? row.slotMasses : row.valueMasses) {
                    if (used + mass <= gearQuota) { used += mass; picked++; }
                }
            }
            return {scenario: pool.name, pickup: pool.pickup, counts: pool.counts, priority,
                gearQuota, selected, picked, dropped, retention: selected ? picked / selected : 1,
                actualPickupFraction: dropped ? picked / dropped : 0};
        }
        const measurements = [];
        const maximumMass = Math.max(...pools.flatMap(pool => pool.cases.map(row =>
            row.slotMasses.reduce((sum, mass) => sum + mass, 0))));
        let candidateQuota = null, chosen = null;
        // Exhaustive increasing grid avoids assuming that greedy cargo packing is monotone.
        for (let quota = 10; quota <= Math.ceil(maximumMass / 10) * 10; quota += 10) {
            const values = pools.flatMap(pool => ['slot-order', 'value-per-mass'].map(priority =>
                measure(quota, pool, priority)));
            measurements.push(...values);
            if (values.every(row => row.retention >= minimumRetention)) {
                candidateQuota = quota; chosen = values; break;
            }
        }
        if (candidateQuota === null) throw new Error('No cargo candidate at level ' + level);
        const ranger = source.actors.find(actor => actor.id ===
            'ally_ranger_L' + String(level).padStart(2, '0') + '_01');
        const hull = source.hulls[ranger.hulls[0].hullId];
        const weaponGroups = integer.proposedGroups.filter(group =>
            group.id.includes('ally_ranger_L' + String(level).padStart(2, '0') + '_'));
        const maximumWeaponMass = Math.max(...weaponGroups.map(group =>
            group.weapons.reduce((sum, id) => sum + source.equipment[id].cargoMax, 0)));
        const maximumComponentMass = Math.max(...ranger.hulls.map(hull => hull.slots.reduce((sum, slot) =>
            sum + Math.max(...slot.equipment.map(id => source.equipment[id].cargoMax)), 0)));
        const installedMaximum = maximumWeaponMass + maximumComponentMass;
        const requiredFreeCapacity = carriedReserve + newAstraliteAllowance + candidateQuota;
        const minimum = Math.ceil(Math.max(requiredFreeCapacity + installedMaximum,
            hull.cargoMin, previousMinimum + 10) / 10) * 10;
        const maximum = minimum + hull.cargoMax - hull.cargoMin;
        previousMinimum = minimum;
        const row = {level, maximumDefenseCompositions: [...distinct.values()], candidateQuota,
            carriedReserve, newAstraliteAllowance, requiredFreeCapacity, maximumWeaponMass,
            maximumComponentMass, installedMaximum, maxMass, hullId: hull.id, hullPath: hull.path,
            originalCargoMin: hull.cargoMin, originalCargoMax: hull.cargoMax,
            proposedCargoCapacityMin: minimum, proposedCargoCapacityMax: maximum,
            defense: chosen.filter(row => row.scenario === 'defense'),
            liberation: chosen.filter(row => row.scenario !== 'defense'), measurements};
        rows.push(row);
        progress({level, quota: candidateQuota, free: requiredFreeCapacity, hullMin: minimum, hullMax: maximum,
            defenseRetention: Math.min(...row.defense.map(row => row.retention)),
            liberationRetention: Math.min(...row.liberation.map(row => row.retention))});
    }
    return {version: 'loot-cargo-fit-v0.4', numericalStatus: 'ASSUMPTION', sampleCount, minimumRetention,
        sourceHead: source.sourceHead, rows, limitations: [
            'Enemy equipment only; additional allied losses can change cargo demand',
            'Six weak targets are a late capacity bound, not a population or kill-rate claim',
            'The 28-unit carried reserve is a space allowance, not a free resource grant']};
}
module.exports = {fitCargo};
if (require.main === module) {
    const result = fitCargo({sampleCount: Number(process.argv[2] || 10000)}, row =>
        process.stdout.write(JSON.stringify(row) + '\n'));
    fs.writeFileSync(path.join(__dirname, 'loot_cargo_fit_v0_4.json'), JSON.stringify(result, null, 2) + '\n');
}
