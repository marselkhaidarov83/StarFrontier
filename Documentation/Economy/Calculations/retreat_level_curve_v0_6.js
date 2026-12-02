/* Two same-level kills followed by repair: conditional per-sortie economy.
 * Does not simulate a garrison, ally combat or a mission award.
 */
const fs=require('fs');
const path=require('path');
const core=require('./offline_population_v0_1.js');
const integer=require('./integer_profile_snapshot_v0_2.json');
const source=require('./loot_source_snapshot_v0_3.json');
const cargoFit=require('./loot_cargo_fit_v0_4.json');
const {createFullLootModel}=require('./full_loot_v0_3.js');
const median=values=>[...values].sort((a,b)=>a-b)[Math.ceil(values.length/2)-1];
function calculate(sampleCount=5000,{equipmentBudgets=null,levels=[1,2,3,4,5,6,7,8,9,10],seedOffset=0}={}) {
    const rows=[];
    for(const level of levels) {
        const stats=integer.profile.levels[level-1], fitted=integer.fittedLoadoutBounds[level-1];
        const cargo=cargoFit.rows.find(r=>r.level===level);
        const grabber=Object.values(source.equipment).find(r=>r.id===
            'ship_grabber_advanced_L'+String(level).padStart(2,'0')+'_01');
        const text=fs.readFileSync(grabber.path,'utf8');
        const range=Number(text.match(/^  GrabberRangeMax: (\d+)/m)[1]);
        for(const hasDroid of[false,true]) {
            const lootModel=createFullLootModel({equipmentBudgets,cargoCapacity:cargo.requiredFreeCapacity,
                gearQuota:cargo.candidateQuota,carriedAstralites:cargo.carriedReserve,
                maxObjectMass:grabber.grabberStrengthMin,enemyLevelMap:[level,level,level]});
            const samples=[];
            for(let run=0;run<sampleCount;run++) {
                let seed=831571+run+seedOffset;
                const roll=(low,high)=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;
                    return low+Math.floor(seed/4294967296*(high-low+1));};
                const droid=hasDroid?roll(stats.droidMin,stats.droidMax):0;
                const phase=roll(1,10),times=[];
                for(let target=0;target<2;target++)times.push(core.simulateEnemyDuel({
                    defense:stats.enemyDefense,maximumShield:stats.enemyShield,
                    damagePerSecond:fitted.outgoingRange[0],amount:roll(stats.droidMin,stats.droidMax),
                    phase:roll(1,10)}).seconds);
                const state=lootModel.createState(run+seedOffset);
                const loot=lootModel.resolve({state,killedByRank:[2,0,0],collectionChance:.5,
                    cargo:cargo.requiredFreeCapacity});
                const pull=range/600;
                const collection=loot.objects ? .5+pull+(loot.objects-1)*Math.max(.5,pull) : 0;
                const storage=loot.astralites.filter(x=>x>0).length*1.5+(loot.astralites[0]>0?1.5:0);
                const service=Math.ceil(35+collection+loot.weapons+loot.components+storage+10);
                const preRepair=Math.ceil(17.5+collection);
                const hull=(stats.hullMin+stats.hullMax)/2,shield=stats.shieldMax;
                const battle=core.simulateDroidCombat({hull,shield,maximumHull:hull,amount:droid,phase,
                    cycle:10,targets:times.map(seconds=>({seconds,damagePerSecond:fitted.incomingRange[1]})),
                    afterCombatSeconds:preRepair});
                const repair=Math.ceil(hull-battle.remainingHull+shield-battle.remainingShield);
                const fuel=(12+7*(level-1))*2*3;
                samples.push({survived:battle.survived,repair,fuel,loot:loot.saleCredits+loot.rawCredits,
                    diamonds:loot.diamonds,
                    net:loot.saleCredits+loot.rawCredits-fuel-repair,seconds:times.reduce((a,b)=>a+b,0)+service,
                    service,reserve:fuel+Math.max(0,repair-loot.rawCredits),
                    retentionSelected:loot.equipmentSelectedBeforeCargo,
                    retentionPicked:loot.weapons+loot.components});
            }
            const valid=samples.filter(r=>r.survived);
            const mean=key=>valid.reduce((sum,r)=>sum+r[key],0)/valid.length;
            rows.push({level,hasDroid,sampleCount,range,grabberStrength:grabber.grabberStrengthMin,
                survivalShare:valid.length/sampleCount,
                meanFuel:mean('fuel'),meanRepair:mean('repair'),meanLoot:mean('loot'),meanNet:mean('net'),
                meanDiamonds:mean('diamonds'),meanSeconds:mean('seconds'),
                lossShare:valid.filter(r=>r.net<0).length/valid.length,
                medianServiceSeconds:median(valid.map(r=>r.service)),
                medianNetCreditsPerMinute:median(valid.map(r=>r.net*60/r.seconds)),
                maximumObservedReserve:Math.max(...valid.map(r=>r.reserve)),
                equipmentRetention:valid.reduce((s,r)=>s+r.retentionPicked,0)/
                    valid.reduce((s,r)=>s+r.retentionSelected,0)});
        }
    }
    return {version:'retreat-level-curve-v0.6',numericalStatus:'ASSUMPTION',sampleCount,equipmentBudgets,seedOffset,
        parameters:{kills:2,fuelPrice:3,hullTariff:1,shieldTariff:1,pullSpeed:600,
            travelSeconds:35,currencyPickup:.3,astralitePickup:.3,equipmentPickup:.5,
            incomingMultiplier:1.15,outgoing:'minimum real-group mean',incoming:'maximum real-group mean'},
        rows,limitations:['Two same-level enemies, not the mixed reference trio or a full system',
            'Allies, losses on death, movement and mission income are excluded',
            'Droid absence applies only to player; enemy droids remain active',
            'Expected positive retreat income does not guarantee every trip profits',
            'Travel/click/distance assumptions and proposed prices remain provisional']};
}
module.exports={calculate};
if(require.main===module){const result=calculate(Number(process.argv[2]||5000));
    fs.writeFileSync(path.join(__dirname,'retreat_level_curve_v0_6.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify(result.rows)+'\n');}
