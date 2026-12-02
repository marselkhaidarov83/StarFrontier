/*
 * Late-game monetary stress calculation for the integer weapon profile.
 * Weapon loot only. Other equipment, currency containers and the full campaign are pending.
 */
const model = require('./offline_population_v0_1.js');
const integerSnapshot = require('./integer_profile_snapshot_v0_2.json');
function median(values) {
    return [...values].sort((a, b) => a - b)[Math.ceil(values.length / 2) - 1];
}
function calculateIntegerEconomy(sampleCount = 2500) {
    if (!Number.isInteger(sampleCount) || sampleCount < 1) throw new Error('Invalid sample count');
    const profile = {...integerSnapshot.profile, outgoing: 313.65, enemyDamage: [216, 230.4, 315]};
    const common = {
        profile, weaponSalePrices: [5100, 5700, 6300], hullTariff: 1, shieldTariff: 1,
        droidMin: 159, droidMax: 223, enemyDroids: true, sampleCount,
    };
    const liberation = [];
    for (const delay of [56, 80]) {
        for (const minutes of [29, 30]) {
            const results = model.simulateOfflinePopulation({
                ...common, delay, window: minutes * 60, systems: 27, period: 70,
                reward: 115000, missionBonus: 0, startingReserveCredits: 100000,
            });
            const retreats = results.reduce((sum, row) => sum + row.ledger.retreatCount, 0);
            liberation.push({
                delay, minutes, ...model.summarize(results),
                meanRetreatNet: results.reduce((sum, row) => sum + row.ledger.retreatNet, 0) / retreats,
                losingRetreatShare: results.reduce((sum, row) => sum + row.ledger.lossRetreats, 0) / retreats,
                maxReserve: Math.max(...results.map(row => row.ledger.need)),
                medianRate: median(results.map(row => row.ledger.cash * 60 / row.ledger.total)),
                medianRatePlusResearch: median(results.map(row =>
                    (row.ledger.A + row.ledger.B * 126500) * 60 / row.ledger.total)),
            });
        }
    }
    const defense = [];
    for (const delay of [56, 80]) {
        for (const bonus of [0, 0.1]) {
            const parameters = {...common, delay, reward: 8000, missionBonus: bonus};
            const normal = model.simulateDefense(parameters);
            const upper = model.simulateDefense({...parameters, cargo: Infinity});
            defense.push({
                delay, bonus,
                medianRate: median(normal.map(row => row.net * 60 / row.seconds)),
                upperMedianRate: median(upper.map(row => row.net * 60 / row.seconds)),
                negativeShare: normal.filter(row => row.net < 0).length / normal.length,
            });
        }
    }
    const expectedKillsPerHold = model.expectedKillsForWeaponHold();
    return {
        version: 'integer-economy-v0.2', numericalStatus: 'ASSUMPTION',
        parameters: {
            sampleCount, profileName: profile.name, outgoing: profile.outgoing,
            incoming: profile.enemyDamage, systems: 27, periodSeconds: 70,
            weaponSalePrices: common.weaponSalePrices, hullTariff: 1, shieldTariff: 1,
            liberationReward: 115000, defenseReward: 8000, researchBonusMaximum: 0.1,
            cargoForWeapons: 38, startingReserveControl: 100000,
        },
        liberation, defense,
        observedReserveRoundedTo5000: Math.ceil(Math.max(...liberation.map(row => row.maxReserve)) / 5000) * 5000,
        weakFarmWeaponOnlyBounds: [29, 30].map(minutes => ({
            minutes, expectedKillsPerHold,
            optimisticCreditsPerMinute: (4 * 5100 - 450) / expectedKillsPerHold * (60 / 70 + 2 / minutes),
        })),
        outstanding: [
            'Non-weapon equipment and raw currency drops in the same cargo',
            'Resource storage, actual market prices, purchases and station/research payments',
            'All-level income curves, 51-system campaign, VIP and budget coverage',
            'Projectile timing and generated-stat spread beyond the current mean-volley bounds',
        ],
    };
}
module.exports = {calculateIntegerEconomy};
if (require.main === module) {
    process.stdout.write(JSON.stringify(calculateIntegerEconomy(Number(process.argv[2] || 2500)), null, 2) + '\n');
}
