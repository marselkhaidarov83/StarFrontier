/* Joint late-game calculation with capacity fitted to the agreed pickup rates. */
const fs = require('fs');
const path = require('path');
const {calculateFullLootCampaign} = require('./full_loot_campaign_v0_3.js');
const cargoFit = require('./loot_cargo_fit_v0_4.json');

if (require.main === module) {
    const sampleCount = Number(process.argv[2] || 2500);
    if (!Number.isInteger(sampleCount) || sampleCount < 1) throw new Error('Invalid sample count');
    const cargo = cargoFit.rows.find(row => row.level === 10);
    const result = calculateFullLootCampaign(sampleCount, row => {
        process.stdout.write(JSON.stringify({stage: row.stage, policy: row.policy, delay: row.delay,
            minutes: row.minutes, bonus: row.bonus,
            rate: row.medianCreditsPerMinute, upperRate: row.upperMedianCreditsPerMinute,
            pickupFraction: row.achievedEquipmentPickupFraction, retention: row.equipmentRetention,
            retreat: row.meanRetreatNet, reserve: row.maximumReserve}) + '\n');
    }, {cargoCapacity: cargo.requiredFreeCapacity, gearQuota: cargo.candidateQuota,
        carriedAstralites: cargo.carriedReserve});
    result.version = 'full-loot-stress-v0.4';
    result.hullCargoCandidate = {hullId: cargo.hullId, path: cargo.hullPath,
        CargoCapacityMin: cargo.proposedCargoCapacityMin, CargoCapacityMax: cargo.proposedCargoCapacityMax,
        installedMaximum: cargo.installedMaximum};
    const {repricingCohorts, exampleTrajectories, ...summary} = result;
    fs.writeFileSync(path.join(__dirname, 'full_loot_campaign_snapshot_v0_4.json'), JSON.stringify(summary, null, 2) + '\n');
    fs.writeFileSync(path.join(__dirname, 'full_loot_repricing_cohorts_v0_4.json'), JSON.stringify(repricingCohorts) + '\n');
    fs.writeFileSync(path.join(__dirname, 'full_loot_example_trajectories_v0_4.json'), JSON.stringify(exampleTrajectories, null, 2) + '\n');
}
