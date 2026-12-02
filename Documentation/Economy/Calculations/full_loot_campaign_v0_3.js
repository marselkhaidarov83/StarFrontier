/* Joint trophy/currency ledger on the late 27-system stress scenario. Not a game test. */
const fs = require('fs');
const path = require('path');
const core = require('./offline_population_v0_1.js');
const {createFullLootModel} = require('./full_loot_v0_3.js');
const integer = require('./integer_profile_snapshot_v0_2.json');

const median = values => [...values].sort((a, b) => a - b)[Math.ceil(values.length / 2) - 1];
const maximum = values => Math.max(...values);

function calculateFullLootCampaign(sampleCount = 2500, progress = () => {},
    {cargoCapacity = 156, gearQuota = 76, carriedAstralites = 28} = {}) {
    const profile = {...integer.profile, outgoing: 313.65, enemyDamage: [216, 230.4, 315]};
    const common = {
        profile, systems: 27, period: 70, hullTariff: 1, shieldTariff: 1,
        droidMin: 159, droidMax: 223, enemyDroids: true, sampleCount,
        reward: 115000, missionBonus: 0, startingReserveCredits: 100000, cargo: cargoCapacity,
        recordReserveEnvelope: true,
    };
    const policies = [
        {name: 'slot-order', priority: 'slot-order', currencyPickup: 0.3},
        {name: 'value-per-mass', priority: 'value-per-mass', currencyPickup: 1},
    ];
    const liberation = [];
    const defense = [];
    const repricingCohorts = [];
    const exampleTrajectories = [];
    const catalog = createFullLootModel().proposedCatalog;
    for (const policy of policies) {
        for (const delay of [56, 80]) {
            for (const minutes of [29, 30]) {
                const fullLoot = createFullLootModel({...policy, cargoCapacity, gearQuota, carriedAstralites});
                const results = core.simulateOfflinePopulation({...common, fullLoot, delay, window: minutes * 60,
                    traceRuns: delay === 80 && minutes === 29 ? [0] : []});
                repricingCohorts.push({policy: policy.name, delay, minutes,
                    columns: ['A', 'B', 'activeSeconds', 'reserveEnvelope', 'grossOperatingCosts'],
                    rows: results.map(row => [row.ledger.A, row.ledger.B, row.ledger.total,
                        row.ledger.reserveEnvelope, row.ledger.cost])});
                if (delay === 80 && minutes === 29) {
                    const ledger = results[0].ledger;
                    exampleTrajectories.push({policy: policy.name, delay, minutes, run: 0,
                        baseReward: common.reward, A: ledger.A, B: ledger.B,
                        cash: ledger.cash, cashTrace: ledger.cashTrace, sortieTrace: ledger.sortieTrace});
                }
                const retreats = results.reduce((sum, row) => sum + row.ledger.retreatCount, 0);
                const medianField = name => median(results.map(row => row.ledger.fullLoot[name]));
                const row = {
                    policy: policy.name, delay, minutes, ...core.summarize(results),
                    meanRetreatNet: results.reduce((sum, row) => sum + row.ledger.retreatNet, 0) / retreats,
                    losingRetreatShare: results.reduce((sum, row) => sum + row.ledger.lossRetreats, 0) / retreats,
                    maximumReserve: maximum(results.map(row => row.ledger.need)),
                    medianCreditsPerMinute: median(results.map(row => row.ledger.cash * 60 / row.ledger.total)),
                    medianCreditsPerMinuteWithResearch: median(results.map(row =>
                        (row.ledger.A + row.ledger.B * 126500) * 60 / row.ledger.total)),
                    rawCredits: medianField('credits'), diamonds: medianField('diamonds'),
                    astralitesCollected: medianField('astralitesCollected'),
                    equipmentCredits: medianField('equipmentCredits'),
                    weaponsSold: medianField('weaponsSold'), componentsSold: medianField('componentsSold'),
                    objectsPicked: medianField('objectsPicked'),
                    skippedValue: medianField('missedValueDueToCargo'),
                    achievedEquipmentPickupFraction: results.reduce((sum, row) => sum +
                        row.ledger.fullLoot.weaponsSold + row.ledger.fullLoot.componentsSold, 0) /
                        results.reduce((sum, row) => sum + row.ledger.fullLoot.equipmentDropped, 0),
                    equipmentRetention: results.reduce((sum, row) => sum +
                        row.ledger.fullLoot.weaponsSold + row.ledger.fullLoot.componentsSold, 0) /
                        results.reduce((sum, row) => sum + row.ledger.fullLoot.equipmentSelectedBeforeCargo, 0),
                    allResourceLedgersConserveAstralites: results.every(row => {
                        const state = row.ledger.fullLoot;
                        return state.astralitesCollected + state.initialAstralites ===
                            state.carried.concat(state.stored).reduce((a, b) => a + b, 0);
                    }),
                };
                liberation.push(row);
                progress({stage: 'liberation', ...row});
            }
        }
        for (const delay of [56, 80]) {
            for (const bonus of [0, 0.1]) {
                const parameters = {...common, delay, missionBonus: bonus, reward: 8000,
                    fullLoot: createFullLootModel({...policy, cargoCapacity, gearQuota, carriedAstralites})};
                const normal = core.simulateDefense(parameters);
                const upper = core.simulateDefense({...parameters, cargo: Infinity,
                    fullLoot: createFullLootModel({...policy, cargoCapacity: Infinity, gearQuota: Infinity})});
                const row = {
                    policy: policy.name, delay, bonus,
                    medianCreditsPerMinute: median(normal.map(row => row.net * 60 / row.seconds)),
                    upperMedianCreditsPerMinute: median(upper.map(row => row.net * 60 / row.seconds)),
                    negativeShare: normal.filter(row => row.net < 0).length / normal.length,
                    medianDiamonds: median(normal.map(row => row.fullLoot.diamonds)),
                    medianAstralites: median(normal.map(row => row.fullLoot.astralitesCollected)),
                    meanRepairCredits: normal.reduce((sum, row) => sum + row.repair, 0) / normal.length,
                    meanPaidUnits: normal.reduce((sum, row) => sum + row.paidUnits, 0) / normal.length,
                    achievedEquipmentPickupFraction: normal.reduce((sum, row) => sum +
                        row.fullLoot.weaponsSold + row.fullLoot.componentsSold, 0) /
                        normal.reduce((sum, row) => sum + row.fullLoot.equipmentDropped, 0),
                    equipmentRetention: normal.reduce((sum, row) => sum +
                        row.fullLoot.weaponsSold + row.fullLoot.componentsSold, 0) /
                        normal.reduce((sum, row) => sum + row.fullLoot.equipmentSelectedBeforeCargo, 0),
                };
                defense.push(row);
                progress({stage: 'defense', ...row});
            }
        }
    }
    const curve = createFullLootModel().curve;
    const weakLevel = curve[7];
    const weakFarmBounds = policies.flatMap(policy => [29, 30].map(minutes => {
        const perKill = weakLevel.installedBudget * 0.47 * 0.5 + 480 * 0.5 * policy.currencyPickup;
        return {policy: policy.name, minutes, expectedGrossCreditsPerKill: perKill,
                upperCreditsPerMinuteIgnoringAllCosts: perKill * (60 / 70 + 2 / minutes)};
    }));
    return {
        version: 'full-loot-stress-v0.3', numericalStatus: 'ASSUMPTION',
        parameters: {...common, profile: profile.name, sampleCount, policies,
            gearQuota, carriedAstralites, astralitePickup: 0.3,
            maximumGrabberMass: 87, depositAfterSortie: true},
        curve, proposedCatalog: catalog,
        liberation, defense, weakFarmBounds, repricingCohorts, exampleTrajectories,
        observedReserveRoundedTo5000: Math.ceil(maximum(liberation.map(row => row.maximumReserve)) / 5000) * 5000,
        limitations: [
            '27 repetitions of the late stress profile, not the full 51-system campaign',
            'Per-object pickup/storage time is contained in the earlier fixed service allowance, not replayed',
            'Allied deaths have per-loss yields but no guaranteed campaign frequency',
            'Proposed catalog rows and new currency rows are not applied to game assets',
            'Stored astralites require withdrawal before payment; no spending is simulated here',
        ],
    };
}
module.exports = {calculateFullLootCampaign};
if (require.main === module) {
    const sampleCount = Number(process.argv[2] || 2500);
    if (!Number.isInteger(sampleCount) || sampleCount < 1) throw new Error('Invalid sample count');
    const result = calculateFullLootCampaign(sampleCount, row => {
        process.stdout.write(JSON.stringify({stage: row.stage, policy: row.policy, delay: row.delay,
            minutes: row.minutes, bonus: row.bonus,
            rate: row.medianCreditsPerMinute, upperRate: row.upperMedianCreditsPerMinute,
            retreat: row.meanRetreatNet, reserve: row.maximumReserve}) + '\n');
    });
    const {repricingCohorts, exampleTrajectories, ...summary} = result;
    fs.writeFileSync(path.join(__dirname, 'full_loot_campaign_snapshot_v0_3.json'), JSON.stringify(summary, null, 2) + '\n');
    fs.writeFileSync(path.join(__dirname, 'full_loot_repricing_cohorts_v0_3.json'), JSON.stringify(repricingCohorts) + '\n');
    fs.writeFileSync(path.join(__dirname, 'full_loot_example_trajectories_v0_3.json'), JSON.stringify(exampleTrajectories, null, 2) + '\n');
}
