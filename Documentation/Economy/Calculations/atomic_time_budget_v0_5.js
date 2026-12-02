/* Diagnose collection/service time on fixed example trajectories.
 * UI timings and distances are explicit assumptions, not stopwatch measurements.
 */
const fs = require('fs');
const path = require('path');
const core = require('./offline_population_v0_1.js');
const source = require('./loot_source_snapshot_v0_3.json');
const integer = require('./integer_profile_snapshot_v0_2.json');
const cargo = require('./loot_cargo_fit_v0_4.json').rows.find(row => row.level === 10);
const {createFullLootModel} = require('./full_loot_v0_3.js');
const quantile = (values, p) => [...values].sort((a,b)=>a-b)[Math.ceil(values.length*p)-1];

function diagnose({tapSeconds = 0.5, sellTaps = 2, planetFixedSeconds = 10,
    storageTapsPerSpecies = 3, reserveAdjustmentSeconds = 1.5,
    targetServiceSeconds = 80, targetCoverage = 0.9} = {}) {
    const grabbers = Object.values(source.equipment).filter(item => item.kind === 'component' &&
        !item.enemyOnly && item.level === 10 && item.slot === 5);
    const ranges = grabbers.map(item => {
        const text = fs.readFileSync(item.path, 'utf8');
        return {id: item.id, path: item.path,
            minimum: Number(text.match(/^  GrabberRangeMin: (\d+)/m)[1]),
            maximum: Number(text.match(/^  GrabberRangeMax: (\d+)/m)[1])};
    });
    const interactionPath = 'Assets/_Project/Content/Configs/Game/interactionConfig_01.asset';
    const interaction = fs.readFileSync(interactionPath, 'utf8');
    const currentSpeed = Number(interaction.match(/^  lootPullSpeedPerTick: ([\d.]+)/m)[1]);
    const maximumRange = Math.max(...ranges.map(row=>row.maximum));
    const profile = {...integer.profile, outgoing: 313.65, enemyDamage: [216, 230.4, 315]};
    const examples = [];
    for (const policy of [{name:'slot-order',priority:'slot-order',currencyPickup:.3},
        {name:'value-per-mass',priority:'value-per-mass',currencyPickup:1}]) {
        const parameters = {profile, systems:27, period:70, hullTariff:1, shieldTariff:1,
            droidMin:159, droidMax:223, enemyDroids:true, sampleCount:1,
            reward:115000, missionBonus:0, startingReserveCredits:100000,
            cargo:cargo.requiredFreeCapacity, delay:80, window:1740, traceRuns:[0],
            fullLoot:createFullLootModel({...policy, cargoCapacity:cargo.requiredFreeCapacity,
                gearQuota:cargo.candidateQuota, carriedAstralites:cargo.carriedReserve})};
        const ledger = core.simulateOfflinePopulation(parameters)[0].ledger;
        examples.push({policy:policy.name, run:0, cash:ledger.cash, rows:ledger.sortieTrace});
    }
    function budget(sortie, speed, distanceFactor = 1) {
        const objects = sortie.loot.objects, gear = sortie.loot.weapons + sortie.loot.components;
        const onePull = maximumRange * distanceFactor / speed;
        // Two-stage pipeline: clicks can overlap pulling; pulls remain strictly sequential.
        const collection = objects ? tapSeconds + onePull + (objects-1)*Math.max(tapSeconds,onePull) : 0;
        const nonemptySpecies = sortie.loot.astralites.filter(amount=>amount>0).length;
        const storage = nonemptySpecies*storageTapsPerSpecies*tapSeconds +
            (sortie.loot.astralites[0]>0 && cargo.carriedReserve>0 ? reserveAdjustmentSeconds : 0);
        const sale = gear*sellTaps*tapSeconds;
        // Preserve the earlier model's 45-second miscellaneous allowance as a comparison only.
        const assumedRoundTrip = Math.max(0, sortie.serviceSeconds-45);
        const total = assumedRoundTrip + collection + sale + storage + planetFixedSeconds;
        const preRepairSpace = collection + assumedRoundTrip/2;
        const health = sortie.health;
        const restored = core.simulateDroidCombat({hull:health.hullAfterCombat,
            shield:health.shieldAfterCombat, maximumHull:health.maximumHull,
            amount:health.droidAmount, cycle:health.droidCycle,
            phase:health.droidPhaseAfterCombat, targets:[], afterCombatSeconds:preRepairSpace});
        const repricedRepair = Math.ceil(health.maximumHull-restored.remainingHull +
            health.maximumShield-restored.remainingShield);
        return {sortie:sortie.sortie, objects, gear, onePullSeconds:onePull,
            collectionSeconds:collection, markingFullySerialUpperSeconds:objects*(tapSeconds+onePull),
            saleSeconds:sale, storageSeconds:storage, assumedRoundTripSeconds:assumedRoundTrip,
            planetFixedSeconds, totalSeconds:total, preRepairSpaceSeconds:preRepairSpace,
            originalRepairCredits:sortie.repairCredits, conditionalRepairCredits:repricedRepair,
            conditionalRepairDifference:repricedRepair-sortie.repairCredits};
    }
    const speedCandidates = [];
    let candidate = null;
    for(let speed=10;speed<=2000;speed+=10) {
        const policies=examples.map(example=>{const values=example.rows.map(row=>budget(row,speed));
            return {policy:example.policy, meanService:values.reduce((sum,row)=>sum+row.totalSeconds,0)/values.length,
                p90Service:quantile(values.map(row=>row.totalSeconds),targetCoverage),
                fractionFittingTarget:values.filter(row=>row.totalSeconds<=targetServiceSeconds).length/values.length};});
        speedCandidates.push({speed,policies});
        if(policies.every(row=>row.p90Service<=targetServiceSeconds)){candidate=speed;break;}
    }
    if(candidate===null)throw new Error('No speed candidate in the audited search envelope');
    const scenarios=[];
    for(const example of examples)for(const speed of[currentSpeed,candidate])for(const distanceFactor of[.25,.5,1]){
        const values=example.rows.map(row=>budget(row,speed,distanceFactor));
        scenarios.push({policy:example.policy,speed,distanceFactor,
            meanService:values.reduce((sum,row)=>sum+row.totalSeconds,0)/values.length,
            medianService:quantile(values.map(row=>row.totalSeconds),.5),
            p90Service:quantile(values.map(row=>row.totalSeconds),.9),
            fractionFittingTarget:values.filter(row=>row.totalSeconds<=targetServiceSeconds).length/values.length,
            conditionalRepairDifference:values.reduce((sum,row)=>sum+row.conditionalRepairDifference,0),rows:values});
    }
    return {version:'atomic-time-v0.5',numericalStatus:'ASSUMPTION',
        inputs:{tapSeconds,sellTaps,planetFixedSeconds,storageTapsPerSpecies,reserveAdjustmentSeconds,
            targetServiceSeconds,targetCoverage,currentSpeed,maximumRange,ranges},
        candidateSpeed:candidate,proposedAssetRow:{path:interactionPath,values:{lootPullSpeedPerTick:candidate}},
        speedCandidates,scenarios,healthExamples:examples,
        limitations:['Only two fixed seed-0 trajectories, not a population-wide timing validation',
            'Distances are scenarios, not simulated corpse coordinates',
            'Repair changes are conditional on old combat and droid phase; a new campaign must be replayed',
            'Common pull speed changes NPC collection too; 20%/50% competition needs game validation',
            'Only the current 80-second comparison mode is diagnosed; 56-second mode is not separately replayed']};
}
module.exports={diagnose};
if(require.main===module){const result=diagnose();
    fs.writeFileSync(path.join(__dirname,'atomic_time_budget_v0_5.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify({candidateSpeed:result.candidateSpeed,
        scenarios:result.scenarios.map(({rows,...rest})=>rest)})+'\n');}
