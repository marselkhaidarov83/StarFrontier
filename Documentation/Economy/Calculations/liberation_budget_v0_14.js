// Initial galactic clearance, conditional support and a per-sortie budget.
// Only actual unlocked frontier edges are used. Player relocations between safe bases are excluded.
const fs=require('fs');
const path=require('path');
const {scenario}=require('./mixed_sortie_v0_14.js');
const data=require('./campaign_inputs_snapshot_v0_13.json');
const garrisons=require('./level_garrisons_snapshot_v0_7.json').rows;
const capacity=require('./loot_cargo_fit_v0_4.json').rows;
const source=require('./loot_source_snapshot_v0_3.json');
const equipPrices=require('./retreat_price_fit_v0_6.json').equipmentBudgets;
const {createFullLootModel}=require('./full_loot_v0_3.js');
const {createServiceTiming}=require('./timed_loot_campaign_v0_5.js');
const {enumerate,makeLoadout}=require('./death_loss_v0_8.js');
const dir='Assets/_Project/Content/Configs/Galaxy/Routes';
const body=file=>fs.readFileSync(file,'utf8');
const uuid=file=>body(file+'.meta').match(/^guid: (\w+)/m)[1];
const systems=new Map(data.systems.map(s=>[uuid(s.path),s.id]));
const sector=id=>Number(id.slice(1,3));
const edges=fs.readdirSync(dir).filter(p=>p.endsWith('.asset')).map(p=>{
    const file=path.join(dir,p),text=body(file);
    const id=key=>systems.get(text.match(new RegExp('^  '+key+': .*guid: (\\w+)','m'))?.[1]);
    return {path:file,a:id('FromSystem'),b:id('ToSystem'),initiallyOpen:/^  IsLockedAtStart: 0$/m.test(text),
        sourceFuel:Number(text.match(/fuelByDevelopmentLevel:\s*- (\d+)/)?.[1])};
}).filter(r=>r.a&&r.b);
function frontier(){
    const cleared=new Set(data.systems.filter(s=>sector(s.id)===1).map(s=>s.id)),order=[];
    for(let level=2;level<=10;level++){
        const targets=data.systems.filter(s=>sector(s.id)===level);
        while(targets.some(t=>!cleared.has(t.id))){
            const choices=[];
            for(const e of edges.filter(e=>e.initiallyOpen)){
                for(const [from,to] of [[e.a,e.b],[e.b,e.a]]){
                    if(cleared.has(from)&&!cleared.has(to)&&sector(to)===level) choices.push({from,to,route:e.path,sourceFuel:e.sourceFuel});
                }
            }
            choices.sort((a,b)=>a.sourceFuel-b.sourceFuel||a.to.localeCompare(b.to));
            if(!choices.length)throw Error('No unlocked frontier route at level '+level);
            const choice=choices[0];order.push(choice);cleared.add(choice.to);
        }
    }
    return order;
}
function makeInputs(level){
    const c=capacity[level-1],s=source.equipment['ship_grabber_advanced_L'+String(level).padStart(2,'0')+'_01'];
    return {loot:createFullLootModel({equipmentBudgets:equipPrices,cargoCapacity:c.requiredFreeCapacity,carriedAstralites:c.carriedReserve,
        gearQuota:c.candidateQuota,maxObjectMass:s.grabberStrengthMin}),timing:createServiceTiming({maximumRange:Number(body(s.path).match(/^  GrabberRangeMax: (\d+)/m)[1])}),
        deathEquipment:enumerate(makeLoadout(level)).expectedReplacementCost};
}
function runSystem(level,systemIndex,seed,policy,input) {
    const row=garrisons[level-1],full=row.ranks.flatMap((r,i)=>Array(row.capacity[i]).fill(r));
    const period=policy.period ?? row.period;
    let ranks=full.slice(),clock=(seed*17+systemIndex*23)%period;
    const out={cleared:false,trips:0,wonWithPersonal:0,personal:0,enemyKills:0,paid:0,enemyGear:0,loot:0,fuel:0,repair:0,loss:0,
        seconds:0,retreats:0,deaths:0,alliedDeaths:0,respawn:0,resources:[0,0,0],initial:full.length,events:[]};
    const faction=['ai','ancient','infected'][(seed+systemIndex)%3];
    for(let trip=0;trip<18;trip++){
        const number=seed*377+systemIndex*61+trip+22000;
        const b=scenario(level,faction,number,policy.count,policy.delay,input.loot,input.timing,
            {ranks,clock,period,spread:850,perimeter:policy.perimeter,adjustRange:policy.adjustRange,
                runtimeHold:policy.runtimeHold,withdrawAtLimit:policy.withdrawAtLimit});
        const killedBefore=ranks.length;
        ranks=b.survivingRanks;
        if(killedBefore+b.spawned!==ranks.length+b.kills)throw Error('Fleet accounting');
        const cost=6*(12+7*(level-1)), repair=b.death?b.fullResetRepair:b.repair;
        const loss=b.death?Math.round(input.deathEquipment):0;
        out.trips++;out.personal+=b.personal;out.enemyKills+=b.kills;out.paid+=b.paidKills;
        out.loot+=b.lootCredits;out.enemyGear+=b.enemyGear;out.fuel+=cost;out.repair+=repair;out.loss+=loss;
        out.deaths+=b.death;out.retreats+=Number(b.retreated);out.alliedDeaths+=b.allyLosses;
        b.resourceByFaction.forEach((v,i)=>out.resources[i]+=v);
        const fight=Math.ceil(b.combatSeconds),service=b.serviceSeconds;
        out.seconds+=fight+service;out.respawn+=b.spawned;
        out.events.push({paid:b.paidKills,loot:b.lootCredits,enemyGear:b.enemyGear,cost,repair,loss,seconds:fight+service,
            ...(policy.withdrawAtLimit ? {retreated:b.retreated} : {})});
        if(b.clear && b.paidKills>0){out.cleared=true;out.wonWithPersonal=1;break;}
        // No personal kill on the decisive sortie. The mission does not grant liberation.
        // For the next attempt allow the first replacement to arrive on the current spawn clock.
        if(b.clear && !ranks.length){
            const untilNext=period-((clock+fight+service)%period);
            out.seconds+=untilNext;
            ranks.push(full[number%full.length]);out.respawn++;
            clock=0;continue;
        }
        const due=Math.floor((clock+fight+service)/period)-Math.floor((clock+fight)/period);
        for(let i=0;i<due;i++){
            const missing=full.slice();
            for(const r of ranks){const index=missing.indexOf(r);if(index>=0)missing.splice(index,1);}
            if(!missing.length)break;
            ranks.push(missing[(number+i)%missing.length]);out.respawn++;
        }
        clock=(clock+fight+service)%period;
        if(b.timeout)break;
    }
    if(out.enemyKills+ranks.length!==out.initial+out.respawn)throw Error('Final population mismatch');
    return out;
}
function calculate(){
    const order=frontier();if(order.length!==46)throw Error('Expected 46 initial enemy systems');
    const budgets=[0,0,2600,2900,3300,3800,4200,4700,5000,5500];
    const rows=[],summaries=[];
    for(const policy of [{name:'solo',count:0,delay:0},{name:'solo-range',count:0,delay:0,perimeter:true},{name:'three-now',count:3,delay:0},{name:'three-late',count:3,delay:12}]){
        const runs=Array.from({length:6},()=>({firstUncleared:null,systemsCleared:0,seconds:0,loot:0,paid:0,operating:0}));
        for(let level=2;level<=10;level++){
            const inputs=makeInputs(level), attempts=[];
            for(const [systemIndex,destination] of order.entries()){
                if(sector(destination.to)!==level)continue;
                for(let seed=0;seed<runs.length;seed++){
                    const attempt=runSystem(level,systemIndex,seed,policy,inputs);
                    attempts.push(attempt);
                    const run=runs[seed];
                    if(!run.firstUncleared){
                        run.seconds+=attempt.seconds;run.loot+=attempt.loot;run.paid+=attempt.paid;
                        run.operating+=attempt.fuel+attempt.repair+attempt.loss;
                        if(attempt.cleared)run.systemsCleared++;
                        else run.firstUncleared=destination.to;
                    }
                }
            }
            const total=k=>attempts.reduce((sum,a)=>sum+a[k],0);
            const paid=total('paid'),count=attempts.length,cost=total('fuel')+total('repair');
            rows.push({policy:policy.name,level,systems:count,cleared:attempts.filter(a=>a.cleared).length,
                paidSystems:total('wonWithPersonal'),trips:total('trips'),personal:total('personal'),enemyKills:total('enemyKills'),
                initial:total('initial'),respawns:total('respawn'),paid,rawCost:cost,loss:total('loss'),loot:total('loot'),
                enemyGear:total('enemyGear'),seconds:total('seconds'),deaths:total('deaths'),retreats:total('retreats'),
                alliedDeaths:total('alliedDeaths'),mapCredits:budgets[level-1],
                minRewardForOperating:paid?Math.ceil(cost/paid):null,
                astralites:[0,1,2].map(i=>attempts.reduce((s,a)=>s+a.resources[i],0)),
                example:attempts[0]});
        }
        summaries.push({policy:policy.name,runs});
    }
    return {version:'0.14',routeCount:edges.length,order,rows,summaries};
}
module.exports={frontier,makeInputs,runSystem};
if(require.main===module)fs.writeFileSync(path.join(__dirname,'liberation_budget_snapshot_v0_14.json'),JSON.stringify(calculate(),null,2)+'\n');
