/* All-level repeated sorties with strictly increasing provisional garrisons.
 * No physical ally combat; personal award draws remain the earlier stress abstraction.
 */
const fs=require('fs');const path=require('path');
const crypto=require('crypto');
const core=require('./offline_population_v0_1.js');
const integer=require('./integer_profile_snapshot_v0_2.json');
const source=require('./loot_source_snapshot_v0_3.json');
const cargoFit=require('./loot_cargo_fit_v0_4.json');
const priceFit=require('./retreat_price_fit_v0_6.json');
const {createFullLootModel}=require('./full_loot_v0_3.js');
const {createServiceTiming}=require('./timed_loot_campaign_v0_5.js');
const median=values=>[...values].sort((a,b)=>a-b)[Math.ceil(values.length/2)-1];
function extractPopulation() {
    const actors=new Map(source.actors.map(actor=>[actor.guid,actor]));
    return ['ai','ancients','infected'].map(faction=>{
        const file='Assets/_Project/Content/Configs/Population/EnemySpawnRules/enemy_spawn_rule_'+faction+'_01.asset';
        const text=fs.readFileSync(file,'utf8');
        return {faction,path:file,sha256:crypto.createHash('sha256').update(text).digest('hex'),
            rows:text.split(/^  - galaxyLevel: /m).slice(1).map(block=>({
                level:Number(block.split('\n')[0]),
                interval:Number(block.match(/spawnIntervalSeconds: (\d+)/)[1]),
                entries:[...block.matchAll(/enemyConfig: \{[^}]*guid: ([a-f0-9]+)[^}]*\}\s+minCount: (\d+)\s+maxCount: (\d+)\s+weight: (\d+)/g)]
                    .map(([,guid,minimum,maximum,weight])=>{const actor=actors.get(guid);
                        if(!actor)throw new Error('Unresolved population actor');
                        return {actorId:actor.id,level:actor.level,minimum:+minimum,maximum:+maximum,weight:+weight};})
            }))};
    });
}
function calculate(sampleCount=1000,progress=()=>{}) {
    const population=extractPopulation(),cohorts=[],rows=[];
    let previousReward=0;
    for(let level=1;level<=10;level++) {
        const current=integer.profile.levels[level-1], fitted=integer.fittedLoadoutBounds[level-1];
        const ranks=level===1?[1,1,1]:level===2?[1,1,2]:[level-2,level-1,level];
        const capacity=level===1?[0,0,3]:level===2?[0,2,2]:
            [Math.floor((level+2)/3),Math.floor((level+3)/3),Math.ceil((level+2)/3)];
        if(capacity.reduce((a,b)=>a+b,0)!==level+2)throw new Error('Capacity allocation');
        const originals=population.map(rule=>({faction:rule.faction,...rule.rows.find(row=>row.level===level)}));
        const period=Math.max(70,...originals.map(row=>row.interval));
        const cargo=cargoFit.rows.find(row=>row.level===level);
        const grabber=Object.values(source.equipment).find(row=>row.id===
            'ship_grabber_advanced_L'+String(level).padStart(2,'0')+'_01');
        const range=Number(fs.readFileSync(grabber.path,'utf8').match(/^  GrabberRangeMax: (\d+)/m)[1]);
        const profile={name:'level-'+level+'-stress',
            playerHull:(current.hullMin+current.hullMax)/2,playerShield:current.shieldMax,
            outgoing:fitted.outgoingRange[0],reserveFraction:.05,
            enemyDefense:ranks.map(rank=>integer.profile.levels[rank-1].enemyDefense),
            enemyShield:ranks.map(rank=>integer.profile.levels[rank-1].enemyShield),
            enemyDamage:ranks.map(rank=>integer.fittedLoadoutBounds[rank-1].incomingRange[1]),
            weaponSlots:ranks.map(rank=>integer.profile.levels[rank-1].npcWeapons),
            enemyDroidMin:ranks.map(rank=>integer.profile.levels[rank-1].droidMin),
            enemyDroidMax:ranks.map(rank=>integer.profile.levels[rank-1].droidMax)};
        const results=core.simulateOfflinePopulation({profile,systems:27,capacity,spawnWeights:[1,2,3],period,
            fuelCredits:2*(12+7*(level-1))*3,hullTariff:1,shieldTariff:1,
            droidMin:current.droidMin,droidMax:current.droidMax,enemyDroids:true,sampleCount,
            reward:100000,missionBonus:0,startingReserveCredits:100000,delay:80,window:1740,
            traceRuns:[0],recordReserveEnvelope:true,cargo:cargo.requiredFreeCapacity,
            serviceTiming:createServiceTiming({maximumRange:range}),
            fullLoot:createFullLootModel({equipmentBudgets:priceFit.equipmentBudgets,
                enemyLevelMap:ranks,cargoCapacity:cargo.requiredFreeCapacity,
                gearQuota:cargo.candidateQuota,carriedAstralites:cargo.carriedReserve,
                maxObjectMass:grabber.grabberStrengthMin})});
        const ledgers=results.map(r=>r.ledger);
        const paid=ledgers.reduce((s,r)=>s+r.B,0),cost=ledgers.reduce((s,r)=>s+r.cost,0);
        const coverageMinimum=Math.ceil(cost/paid);
        const rounded=Math.ceil(Math.max(coverageMinimum,previousReward*1.05)/100)*100;
        previousReward=rounded;
        let reserve=0;
        for(const r of ledgers)for(const[a,b]of r.reserveEnvelope)reserve=Math.max(reserve,-a-b*rounded);
        const retreats=ledgers.reduce((s,r)=>s+r.retreatCount,0);
        const row={level,ranks,capacity,sourcePopulation:originals,period,sampleCount,
            coverageMinimum,coverageOnlyMonotoneCandidate:rounded,
            candidateWithResearch:Math.round(rounded*1.1),
            medianStressMinutes:median(ledgers.map(r=>r.total/60)),
            medianSorties:median(ledgers.map(r=>r.trips)),medianKills:median(ledgers.map(r=>r.kills)),
            meanRetreatNet:retreats?ledgers.reduce((s,r)=>s+r.retreatNet,0)/retreats:null,
            meanServiceSeconds:ledgers.reduce((s,r)=>s+r.serviceSecondsTotal,0)/ledgers.reduce((s,r)=>s+r.trips,0),
            medianNetCreditsPerMinute:median(ledgers.map(r=>(r.A+r.B*rounded)*60/r.total)),
            maximumObservedReserve:reserve,maximumSessionOverrun:Math.max(...ledgers.map(r=>r.maximumSessionOverrun))};
        rows.push(row);cohorts.push({level,columns:['A','B','seconds','envelope','operatingCosts'],
            rows:ledgers.map(r=>[r.A,r.B,r.total,r.reserveEnvelope,r.cost]),example:ledgers[0]});
        progress(row);
    }
    return {version:'level-garrisons-v0.7',numericalStatus:'ASSUMPTION',sampleCount,rows,cohorts,population,
        limitations:['Garrison L+2 and 5% payout growth are new numerical assumptions',
            'Coverage-only mission prices have not been compared against defense/trade/recon',
            '27 repetitions of each level, not actual geography or a 51-system campaign',
            'Personal award share is sampled only on the final sortie; physical allies are absent',
            'Spawn periods floor at 70 seconds, unlike current source late levels',
            'Additional garrisons supersede the earlier 7-enemy late stress scenario only after comparison']};
}
module.exports={calculate,extractPopulation};
if(require.main===module){const result=calculate(Number(process.argv[2]||1000),row=>
    process.stdout.write(JSON.stringify({level:row.level,capacity:row.capacity,reward:row.coverageOnlyMonotoneCandidate,
        minutes:row.medianStressMinutes,sorties:row.medianSorties,retreat:row.meanRetreatNet})+'\n'));
    const{cohorts,...summary}=result;
    fs.writeFileSync(path.join(__dirname,'level_garrisons_snapshot_v0_7.json'),JSON.stringify(summary,null,2)+'\n');
    fs.writeFileSync(path.join(__dirname,'level_garrisons_cohorts_v0_7.json'),JSON.stringify(cohorts)+'\n');}
