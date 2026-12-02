/*
 * Inverse calculation of proposed values for all 300 current weapons.
 * Original shot counts are preserved. No assets, Unity tests, or game builds are changed/run.
 * The reference battle still uses target mean damage, not projectile event simulation.
 */
const model = require('./offline_population_v0_1.js');
const {fitFamily} = require('./npc_integer_audit_v0_1.js');
const {analyzeFittedLoadouts} = require('./fitted_loadout_bounds_v0_1.js');

function calculateIntegerProfile(input) {
    const families = new Map();
    for (const weapon of input.weapons) {
        const level = Number(weapon.id.match(/_L(\d\d)_/)[1]);
        const key = weapon.id.replace(/_L\d\d_/, '_Lxx_');
        if (!families.has(key)) families.set(key, []);
        families.get(key).push({...weapon, level});
    }
    const proposedWeapons = [];
    const familiesSummary = [];
    for (const [family, weapons] of families) {
        const common = family.startsWith('weapon_common');
        let scale = 1;
        if (common) {
            const quality = family.includes('_bronze_') ? 'bronze'
                : family.includes('_gold_') ? 'gold' : 'silver';
            scale = input.qualityFactors[quality] * input.typeFactors[weapons[0].shotType];
        }
        const targets = common ? input.profileInputs.playerNominals : input.profileInputs.npcNominals;
        let fit = null;
        let tolerancePercent = 0;
        for (; tolerancePercent <= 50; tolerancePercent++) {
            fit = fitFamily(weapons, targets, scale, tolerancePercent / 100);
            if (fit) break;
        }
        if (!fit) throw new Error('No integer sequence for ' + family);
        familiesSummary.push({family, tolerancePercent});
        for (const row of fit.path) {
            const original = weapons.find(weapon => weapon.id === row.id);
            proposedWeapons.push({...row, path: original.path, numericalStatus: 'ASSUMPTION'});
        }
    }
    const qualityViolations = [];
    for (const bronze of proposedWeapons.filter(row => row.id.includes('weapon_common') &&
        row.id.includes('_bronze_'))) {
        const silver = proposedWeapons.find(row => row.id === bronze.id.replace('_bronze_', '_silver_'));
        const gold = proposedWeapons.find(row => row.id === bronze.id.replace('_bronze_', '_gold_'));
        if (!(bronze.nominalVolley < silver.nominalVolley && silver.nominalVolley < gold.nominalVolley)) {
            qualityViolations.push(bronze.id);
        }
    }
    const profile = model.createGrowthProfile(input.profileInputs);
    const proposedGroups = (input.groups || []).map(group => {
        const level = Number(group.id.match(/_L(\d\d)_/)[1]);
        const count = group.id.includes('ally_ranger_') ? profile.levels[level - 1].playerWeapons
            : profile.levels[level - 1].npcWeapons;
        return {...group, weaponCount: count, weapons: group.weapons.slice(0, count)};
    });
    const fittedLoadoutBounds = input.groups ? analyzeFittedLoadouts({
        profile, groups: input.groups, weapons: proposedWeapons,
    }) : [];
    const referenceCombat = [];
    for (let level = 1; level <= 10; level++) {
        const trios = level === 1 ? [[1, 1, 1]] : level === 2 ? [[1, 1, 2], [1, 2, 2]]
            : [[level - 2, level - 1, level]];
        for (const ranks of trios) {
            referenceCombat.push(model.analyzeReferenceTrio({level, ranks, profile, reserveFraction: 0.05}));
        }
    }
    return {
        version: 'integer-profile-v0.2', numericalStatus: 'ASSUMPTION',
        sourceHead: input.sourceHead, profile, familiesSummary,
        proposedWeapons, proposedGroups, qualityViolations, referenceCombat, fittedLoadoutBounds,
        outstanding: [
            'Battle replay with proposed real loadouts and projectile events',
            'Minimum/maximum generated weapon stats and faction contact timing',
            'Repair tariffs, trophy values, mission payments and campaign recalculation for this profile',
        ],
    };
}
module.exports = {calculateIntegerProfile};
if (require.main === module) {
    const input = require('./integer_profile_inputs_v0_2.json');
    process.stdout.write(JSON.stringify(calculateIntegerProfile(input), null, 2) + '\n');
}
