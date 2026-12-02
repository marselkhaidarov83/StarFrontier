/* Reprice the saved A + B * reward ledgers without replaying combat. */
const fs = require('fs');
const path = require('path');
const median = values => [...values].sort((a, b) => a - b)[Math.ceil(values.length / 2) - 1];

function fitRewards(cohorts, summary, margin = 0.1) {
    const defenseBounds = [0, 0.1].map(bonus => ({bonus,
        rate: Math.max(...summary.defense.filter(row => row.bonus === bonus).map(row => row.upperMedianCreditsPerMinute)),
    }));
    const rate = (cohort, reward, bonus) => median(cohort.rows.map(([a, b, seconds]) =>
        (a + b * reward * (1 + bonus)) * 60 / seconds));
    function minimumReward(cohort, bonus, target) {
        let low = 0, high = 1000;
        while (rate(cohort, high, bonus) < target) {
            high *= 2;
            if (high > 1e9) throw new Error('No feasible payout within the audited envelope');
        }
        while (low < high) {
            const middle = Math.floor((low + high) / 2);
            if (rate(cohort, middle, bonus) >= target) high = middle;
            else low = middle + 1;
        }
        return low;
    }
    const constraints = cohorts.flatMap(cohort => defenseBounds.map(bound => ({
        policy: cohort.policy, delay: cohort.delay, minutes: cohort.minutes,
        bonus: bound.bonus, targetRate: bound.rate * (1 + margin),
        minimumBaseReward: minimumReward(cohort, bound.bonus, bound.rate * (1 + margin)),
    })));
    const operatingCoverage = cohorts.filter(cohort => cohort.rows.every(row => Number.isFinite(row[4])))
        .map(cohort => ({policy: cohort.policy, delay: cohort.delay, minutes: cohort.minutes,
            minimumBaseReward: Math.ceil(cohort.rows.reduce((sum, row) => sum + row[4], 0) /
                cohort.rows.reduce((sum, row) => sum + row[1], 0))}));
    const minimumCommonReward = Math.max(...constraints.map(row => row.minimumBaseReward),
        ...operatingCoverage.map(row => row.minimumBaseReward));
    const candidateBaseReward = Math.ceil(minimumCommonReward / 5000) * 5000;
    const envelopesAvailable = cohorts.every(cohort => cohort.rows.every(row => Array.isArray(row[3])));
    let reserveBoundCredits;
    let reserveProof;
    if (envelopesAvailable) {
        let required = 0;
        for (const cohort of cohorts) for (const row of cohort.rows) for (const [a, b] of row[3]) {
            required = Math.max(required, -a - b * candidateBaseReward);
        }
        reserveBoundCredits = Math.ceil(required / 5000) * 5000;
        reserveProof = 'Repriced exact lower envelopes of all intermediate cash events for every simulated run.';
    } else if (candidateBaseReward >= summary.parameters.reward) {
        reserveBoundCredits = summary.observedReserveRoundedTo5000;
        reserveProof = 'The candidate is not lower than the simulated reward; all B increments are nonnegative.';
    } else {
        throw new Error('A lower reward requires saved intermediate cash envelopes');
    }
    return {
        numericalStatus: 'ASSUMPTION', margin, defenseBounds, constraints, operatingCoverage,
        minimumCommonReward, candidateBaseReward,
        candidateRewardAtMaximumResearch: Math.round(candidateBaseReward * 1.1),
        repriced: cohorts.map(cohort => ({policy: cohort.policy, delay: cohort.delay, minutes: cohort.minutes,
            medianCreditsPerMinute: rate(cohort, candidateBaseReward, 0),
            medianCreditsPerMinuteWithResearch: rate(cohort, candidateBaseReward, 0.1)})),
        reserveBoundCredits, reserveProof,
        scope: 'Enemy loot, fixed collection policies and fixed combat/service trajectories; allied mortality is not included.',
    };
}
module.exports = {fitRewards};
if (require.main === module) {
    const version = process.argv[2] || 'v0_3';
    if (!['v0_3', 'v0_4'].includes(version)) throw new Error('Unsupported snapshot version');
    const cohorts = require('./full_loot_repricing_cohorts_' + version + '.json');
    const summary = require('./full_loot_campaign_snapshot_' + version + '.json');
    const result = fitRewards(cohorts, summary);
    fs.writeFileSync(path.join(__dirname, 'full_loot_reward_fit_' + version + '.json'), JSON.stringify(result, null, 2) + '\n');
    process.stdout.write(JSON.stringify({minimum: result.minimumCommonReward, candidate: result.candidateBaseReward,
        worstRate: Math.min(...result.repriced.map(row => row.medianCreditsPerMinute))}) + '\n');
}
