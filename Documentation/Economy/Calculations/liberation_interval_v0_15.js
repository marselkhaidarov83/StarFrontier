// Paired conditional sorties. Economy only, run from the project root.
const fs = require('fs');
const path = require('path');
const { frontier, makeInputs, runSystem } = require('./liberation_budget_v0_14');
const garrisons = require('./level_garrisons_snapshot_v0_7.json').rows;

const periods = [180, 165, 150, 150, 150, 165, 180, 210, 255, 300];
const policies = [
    { name: 'solo-original-period', count: 0, delay: 0, original: true },
    { name: 'solo', count: 0, delay: 0 },
    { name: 'three-now', count: 3, delay: 0 },
    { name: 'three-late', count: 3, delay: 12 }
];
const survey = [{ level: 1, index: 0, training: true },
    ...frontier().map((edge, index) => ({ level: Number(edge.to.slice(1, 3)), index }))];
const outcomes = [];
for (let level = 1; level <= 10; level++) {
    const input = makeInputs(level);
    for (const site of survey.filter(site => site.level === level)) {
        for (const seed of [0, 1, 2, 3, 4, 5, 41, 42, 43, 44, 45, 46]) {
            for (const policy of policies) {
                const period = policy.original ? garrisons[level - 1].period : periods[level - 1];
                const result = runSystem(level, site.index, seed, {
                    ...policy, period, perimeter: true, adjustRange: true,
                    runtimeHold: true, withdrawAtLimit: true
                }, input);
                const { events, ...totals } = result;
                let retreatIncome = 0, retreatCosts = 0;
                // A zero-personal clear, a death and a true retreat are different ledger events.
                for (const event of events.filter(event => event.retreated)) {
                    retreatIncome += event.loot;
                    retreatCosts += event.cost + event.repair;
                }
                outcomes.push({ level, site: site.index, seed, policy: policy.name, period,
                    ...totals, retreatIncome, retreatCosts });
            }
        }
    }
}
const destination = path.join(__dirname, 'liberation_interval_snapshot_v0_15.json');
fs.writeFileSync(destination, JSON.stringify({ periods, outcomes }) + '\n');
