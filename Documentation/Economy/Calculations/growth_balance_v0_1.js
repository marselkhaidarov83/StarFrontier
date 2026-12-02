/*
 * Recalculate the growth-coherent trial. No Unity execution or asset mutation.
 * Usage: node Documentation/Economy/Calculations/growth_balance_v0_1.js [sampleCount]
 * Outputs JSON to stdout. This is a calculation entry point, not a game test.
 */
const model = require('./offline_population_v0_1.js');

function median(values) {
    return [...values].sort((a, b) => a - b)[Math.ceil(values.length / 2) - 1];
}

function calculateGrowthTrial(sampleCount = 2500) {
    if (!Number.isInteger(sampleCount) || sampleCount < 1) {
        throw new Error('sampleCount must be a positive integer');
    }
    const profile = model.createGrowthProfile();
    const common = {
        profile, weaponSalePrices: [1300, 1450, 1600],
        hullTariff: 1, shieldTariff: 1,
        droidMin: 39, droidMax: 54, droidCycle: 10,
        enemyDroids: true, sampleCount,
    };
    const combat = [];
    for (let level = 1; level <= 10; level++) {
        const trios = level === 1 ? [[1, 1, 1]]
            : level === 2 ? [[1, 1, 2], [1, 2, 2]] : [[level - 2, level - 1, level]];
        for (const ranks of trios) {
            combat.push(model.analyzeReferenceTrio({level, ranks, profile, reserveFraction: 0.05}));
        }
    }
    const liberation = [];
    for (const delay of [56, 80]) {
        for (const minutes of [29, 30]) {
            const results = model.simulateOfflinePopulation({
                ...common, delay, window: minutes * 60, systems: 27,
                period: 70, reward: 35000, missionBonus: 0,
            });
            const retreats = results.reduce((sum, row) => sum + row.ledger.retreatCount, 0);
            liberation.push({
                delay, minutes, ...model.summarize(results),
                meanRetreatNet: results.reduce((sum, row) => sum + row.ledger.retreatNet, 0) / retreats,
                losingRetreatShare: results.reduce((sum, row) => sum + row.ledger.lossRetreats, 0) / retreats,
                maxReserve: Math.max(...results.map(row => row.ledger.need)),
                maxKillsPerSortie: Math.max(...results.map(row => row.ledger.maximumKills)),
                medianNetCreditsPerMinute: median(results.map(row => row.ledger.cash * 60 / row.ledger.total)),
                medianNetCreditsPerMinuteWithResearch: median(results.map(row =>
                    (row.ledger.A + row.ledger.B * 38500) * 60 / row.ledger.total)),
            });
        }
    }
    const defense = [];
    for (const delay of [56, 80]) {
        for (const missionBonus of [0, 0.1]) {
            const parameters = {...common, delay, missionBonus, reward: 1800};
            const normal = model.simulateDefense(parameters);
            const upper = model.simulateDefense({...parameters, cargo: Infinity});
            defense.push({
                delay, missionBonus,
                medianNetCreditsPerMinute: median(normal.map(row => row.net * 60 / row.seconds)),
                upperMedianNetCreditsPerMinute: median(upper.map(row => row.net * 60 / row.seconds)),
                negativeShare: normal.filter(row => row.net < 0).length / normal.length,
            });
        }
    }
    const expectedKillsPerHold = model.expectedKillsForWeaponHold({
        weaponSlots: 4, dropChance: 0.47, collectionChance: 0.5, weaponCapacity: 4,
    });
    const weakFarmBounds = [29, 30].map(minutes => ({
        minutes, expectedKillsPerHold,
        optimisticCreditsPerMinute: 4750 / expectedKillsPerHold * (60 / 70 + 2 / minutes),
    }));
    return {
        version: 'growth-coherent-v0.1', numericalStatus: 'ASSUMPTION',
        profile, parameters: {
            sampleCount, systems: 27, period: 70, hullTariff: 1, shieldTariff: 1,
            weaponSalePrices: common.weaponSalePrices, liberationReward: 35000,
            defenseReward: 1800,
            missionBonusMaximum: 0.1, droidCycleSeconds: 10,
            cargo: 38, startingReserve: 25664, fuelCreditsPerSortie: 450,
        },
        combat, liberation, defense, weakFarmBounds,
        outstanding: [
            'Faction-specific integer damage and projectile timing',
            'Reachability of the maneuver using actual speeds and ranges',
            'Shared cargo allocation between equipment and astralites',
            'All-level income and full 51-system campaign schedule',
            'VIP and non-VIP budget coverage',
        ],
    };
}

module.exports = {calculateGrowthTrial};
if (require.main === module) {
    process.stdout.write(JSON.stringify(calculateGrowthTrial(Number(process.argv[2] || 2500)), null, 2) + '\n');
}
