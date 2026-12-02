/* Replay monetary/population paths with explicit collection and planet actions.
 * This is a calculation, not a Unity test. All UI/travel times are assumptions.
 */
const fs = require('fs');
const path = require('path');
const core = require('./offline_population_v0_1.js');
const {createFullLootModel} = require('./full_loot_v0_3.js');
const {fitRewards} = require('./fit_full_loot_rewards_v0_3.js');
const integer = require('./integer_profile_snapshot_v0_2.json');
const cargo = require('./loot_cargo_fit_v0_4.json').rows.find(row=>row.level===10);
const atomic = require('./atomic_time_budget_v0_5.json');
const median = values => [...values].sort((a,b)=>a-b)[Math.ceil(values.length/2)-1];

function defenseGrossBound(sampleCount=2500,{equipmentBudgets=null}={}) {
    const rows=core.simulateDefense({profile:{...integer.profile,outgoing:313.65,enemyDamage:[216,230.4,315]},
        cargo:Infinity,sampleCount,droidMin:159,droidMax:223,enemyDroids:true,hullTariff:1,
        shieldTariff:1,delay:0,missionBonus:0,reward:8000,
        fullLoot:createFullLootModel({equipmentBudgets,cargoCapacity:Infinity,gearQuota:Infinity,
            currencyPickup:1,priority:'value-per-mass'})});
    return {version:'defense-gross-bound-v0.5',numericalStatus:'ASSUMPTION',sampleCount,
        defense:[0,.1].map(bonus=>({bonus,upperMedianCreditsPerMinute:median(rows.map(r=>
            (r.loot+r.rawCredits+r.paidUnits*8000*(1+bonus))*60/540))})),
        assumptions:['No repair/fuel costs','Unlimited cargo',
            'Currency pickup 100%, equipment 20%',
            'Exactly 540-second denominator even if action timing exceeds it',
            'Same stress invasion counts and loot distribution as v0.4']};
}

function createServiceTiming({speed=600,distanceFactor=1,maximumRange=atomic.inputs.maximumRange}={}) {
    return ({loot}) => {
        const objects=loot.objects, gear=loot.weapons+loot.components;
        const pullSeconds=maximumRange*distanceFactor/speed;
        const click=atomic.inputs.tapSeconds;
        const collection=objects ? click+pullSeconds+(objects-1)*Math.max(click,pullSeconds) : 0;
        const species=loot.astralites.filter(amount=>amount>0).length;
        const storage=species*atomic.inputs.storageTapsPerSpecies*click+
            (loot.astralites[0]>0 && cargo.carriedReserve>0 ? atomic.inputs.reserveAdjustmentSeconds : 0);
        const sale=gear*atomic.inputs.sellTaps*click;
        const travel=35; // earlier 80-second allowance minus 45 miscellaneous seconds; unmeasured
        // The combat/droid model uses integer one-second ticks. Round cumulative
        // phases upward once, rather than passing fractional repair phases into it.
        return {totalSeconds:Math.ceil(travel+collection+sale+storage+atomic.inputs.planetFixedSeconds),
            preRepairSpaceSeconds:Math.ceil(travel/2+collection),
            collectionSeconds:collection,saleSeconds:sale,storageSeconds:storage,
            travelSeconds:travel,planetFixedSeconds:atomic.inputs.planetFixedSeconds};
    };
}

function calculate(sampleCount=2500,progress=()=>{},{equipmentBudgets=null}={}) {
    const cohorts=[], scenarios=[],examples=[];
    for(const policy of [{name:'slot-order',priority:'slot-order',currencyPickup:.3},
        {name:'value-per-mass',priority:'value-per-mass',currencyPickup:1}]) {
        for(const distanceFactor of[.25,1]) {
            const results=core.simulateOfflinePopulation({
                profile:{...integer.profile,outgoing:313.65,enemyDamage:[216,230.4,315]},
                systems:27,period:70,hullTariff:1,shieldTariff:1,droidMin:159,droidMax:223,
                enemyDroids:true,sampleCount,reward:115000,missionBonus:0,startingReserveCredits:100000,
                cargo:cargo.requiredFreeCapacity,delay:80,window:1740,traceRuns:[0],recordReserveEnvelope:true,
                serviceTiming:createServiceTiming({speed:600,distanceFactor}),
                fullLoot:createFullLootModel({...policy,equipmentBudgets,cargoCapacity:cargo.requiredFreeCapacity,
                    gearQuota:cargo.candidateQuota,carriedAstralites:cargo.carriedReserve}),
            });
            const rows=results.map(row=>row.ledger);
            cohorts.push({policy:policy.name,distanceFactor,delay:'explicit-600-'+distanceFactor,minutes:29,
                columns:['A','B','activeSeconds','reserveEnvelope','grossOperatingCosts'],
                rows:rows.map(r=>[r.A,r.B,r.total,r.reserveEnvelope,r.cost])});
            examples.push({policy:policy.name,distanceFactor,ledger:rows[0]});
            const retreats=rows.reduce((s,r)=>s+r.retreatCount,0);
            const row={policy:policy.name,distanceFactor,sampleCount,
                medianActiveMinutes:median(rows.map(r=>r.total/60)),
                medianCreditsPerMinute:median(rows.map(r=>r.cash*60/r.total)),
                meanRetreatNet:rows.reduce((s,r)=>s+r.retreatNet,0)/retreats,
                losingRetreatShare:rows.reduce((s,r)=>s+r.lossRetreats,0)/retreats,
                maximumReserve:Math.max(...rows.map(r=>r.need)),
                meanServiceSeconds:rows.reduce((s,r)=>s+r.serviceSecondsTotal,0)/rows.reduce((s,r)=>s+r.trips,0),
                maximumSessionOverrun:Math.max(...rows.map(r=>r.maximumSessionOverrun)),
                runsWithSessionOverrun:rows.filter(r=>r.sessionOverruns>0).length/sampleCount,
                medianSorties:median(rows.map(r=>r.trips)),medianKills:median(rows.map(r=>r.kills)),
                medianAst:median(rows.map(r=>r.fullLoot.astralitesCollected)),
                medianDiamonds:median(rows.map(r=>r.fullLoot.diamonds)),
                astraliteConservation:rows.every(r=>r.fullLoot.astralitesCollected+r.fullLoot.initialAstralites===
                    r.fullLoot.carried.concat(r.fullLoot.stored).reduce((a,b)=>a+b,0)),
                equipmentRetention:rows.reduce((s,r)=>s+r.fullLoot.weaponsSold+r.fullLoot.componentsSold,0)/
                    rows.reduce((s,r)=>s+r.fullLoot.equipmentSelectedBeforeCargo,0),
            };
            scenarios.push(row);progress(row);
        }
    }
    const defenseBound=defenseGrossBound(sampleCount,{equipmentBudgets});
    const rewardFit=fitRewards(cohorts,defenseBound);
    return {version:'timed-loot-v0.5',numericalStatus:'ASSUMPTION',sampleCount,
        speed:600,sourceSpeed:atomic.inputs.currentSpeed,equipmentBudgets,scenarios,rewardFit,defenseBound,cohorts,examples,
        limitations:['Session duration is a soft 29-minute target; actual overruns are included and reported',
            'Defense comparison ignores all operating costs and time beyond 540 seconds to bound income optimistically',
            'Travel 35 seconds, click duration and corpse distances are assumptions',
            'Total service and pre-repair space phases round upward to whole seconds for the discrete combat model',
            'No attacks during collection/flight are simulated; no physical trajectories',
            'NPC/player collection competition is represented by agreed pickup probabilities',
            '27 late stress systems, not a complete 51-system campaign']};
}
module.exports={calculate,createServiceTiming,defenseGrossBound};
if(require.main===module) {
    const sampleCount=Number(process.argv[2]||2500);
    if(!Number.isInteger(sampleCount)||sampleCount<1)throw new Error('Invalid sample count');
    const result=calculate(sampleCount,row=>process.stdout.write(JSON.stringify(row)+'\n'));
    const {cohorts,examples,...summary}=result;
    for(const [name,value] of[['timed_loot_campaign_snapshot_v0_5',summary],
        ['timed_loot_repricing_cohorts_v0_5',cohorts],['timed_loot_example_trajectories_v0_5',examples]])
        fs.writeFileSync(path.join(__dirname,name+'.json'),JSON.stringify(value)+'\n');
    process.stdout.write(JSON.stringify({reward:result.rewardFit.candidateBaseReward,
        reserve:result.rewardFit.reserveBoundCredits})+'\n');
}
