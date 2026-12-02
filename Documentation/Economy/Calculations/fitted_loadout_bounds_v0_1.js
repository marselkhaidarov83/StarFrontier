/*
 * Conservative bounds across the five real Ranger groups and 15 enemy groups per rank.
 * Uses proposed integer mean volleys. Projectile timing and minimum/maximum rolls are separate.
 */
const model = require('./offline_population_v0_1.js');

function analyzeFittedLoadouts({profile, groups, weapons}) {
    const lookup = new Map(weapons.map(row => [row.id, row]));
    const powers = profile.levels.map(row => {
        const tag = '_L' + String(row.level).padStart(2, '0') + '_';
        const power = (group, count) => group.weapons.slice(0, count)
            .reduce((sum, id) => sum + lookup.get(id).nominalVolley, 0) * 0.9;
        return {
            level: row.level,
            player: groups.filter(group => group.id.includes('ally_ranger_') && group.id.includes(tag))
                .map(group => power(group, row.playerWeapons)),
            enemy: ['ai', 'ancient', 'infected'].flatMap(faction =>
                groups.filter(group => group.id.includes('enemy_' + faction + '_') && group.id.includes(tag))
                    .map(group => power(group, row.npcWeapons))),
        };
    });
    const output = [];
    for (let level = 1; level <= 10; level++) {
        const row = profile.levels[level - 1], stats = powers[level - 1];
        const hull = (row.hullMin + row.hullMax) / 2, shield = row.shieldMax;
        const remaining = [], combined = [], own = [], leads = [];
        const trios = level === 1 ? [[1, 1, 1]] : level === 2 ? [[1, 1, 2], [1, 2, 2]]
            : [[level - 2, level - 1, level]];
        for (const outgoing of stats.player) {
            function duelBounds(rank) {
                const enemy = profile.levels[rank - 1], times = [];
                for (const amount of [enemy.droidMin, enemy.droidMax]) {
                    for (let phase = 1; phase <= 10; phase++) {
                        times.push(model.simulateEnemyDuel({
                            defense: enemy.enemyDefense, maximumShield: enemy.enemyShield,
                            damagePerSecond: outgoing, amount, phase,
                        }).seconds);
                    }
                }
                return [Math.min(...times), Math.max(...times)];
            }
            for (const ranks of trios) {
                const times = ranks.map(duelBounds);
                const totalCombinedSeconds = times.reduce((sum, pair) => sum + pair[0], 0);
                for (let phase = 1; phase <= 10; phase++) {
                    const separated = model.simulateDroidCombat({
                        hull, shield, amount: row.droidMin, phase, cycle: 10, damageMultiplier: 1,
                        targets: ranks.map((rank, index) => ({
                            seconds: times[index][1],
                            damagePerSecond: Math.max(...powers[rank - 1].enemy),
                        })),
                    });
                    remaining.push(separated.survived ? separated.remainingHull + separated.remainingShield : 0);
                    const shared = model.simulateDroidCombat({
                        hull, shield, amount: row.droidMax, phase, cycle: 10, damageMultiplier: 1 / 0.9,
                        targets: ranks.map((rank, index) => ({
                            seconds: times[index][0],
                            damagePerSecond: ranks.slice(index).reduce(
                                (sum, rank) => sum + Math.min(...powers[rank - 1].enemy), 0),
                        })),
                    });
                    combined.push(shared.survived);
                    leads.push(shared.survived ? 0 : totalCombinedSeconds - shared.combatSeconds);
                }
            }
            const times = duelBounds(level);
            for (const amount of [row.droidMin, row.droidMax]) {
                for (let phase = 1; phase <= 10; phase++) {
                    for (const [seconds, damage] of [
                        [times[1], Math.max(...stats.enemy)], [times[0], Math.min(...stats.enemy)],
                    ]) {
                        own.push(model.countSameLevelWins({
                            hull, shield, amount, phase, cycle: 10, seconds, damage, reserveFraction: 0.05,
                        }).count);
                    }
                }
            }
        }
        output.push({
            level,
            minimumManeuverRemainingPercent: Math.min(...remaining) * 100 / (hull + shield),
            combinedSurvivors: combined.filter(Boolean).length,
            combinedCases: combined.length,
            minimumDeathLeadSeconds: Math.min(...leads),
            sameLevelKills: [Math.min(...own), Math.max(...own)],
            outgoingRange: [Math.min(...stats.player), Math.max(...stats.player)],
            incomingRange: [Math.min(...stats.enemy), Math.max(...stats.enemy)],
        });
    }
    return output;
}
module.exports = {analyzeFittedLoadouts};
