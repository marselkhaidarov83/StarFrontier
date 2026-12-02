// Conditional engagements in a captured system, with real equipment candidates and sampled last hits.
// Run from the repository root. Coordinates, steering, entry time and player tactics are model inputs.
const fs = require('fs');
const path = require('path');
const campaign = require('./campaign_inputs_snapshot_v0_13.json');
const profile = require('./player_typical_profile_snapshot_v0_11.json');
const motion = require('./engine_speed_snapshot_v0_10.json').motion;
const capacity = require('./loot_cargo_fit_v0_4.json').rows;
const prices = require('./retreat_price_fit_v0_6.json').equipmentBudgets;
const source = require('./loot_source_snapshot_v0_3.json');
const {runtimeWeapon, offsets} = require('./weapon_timeline_v0_9.js');
const {buildCase} = require('./trio_events_v0_11.js');
const {createFullLootModel} = require('./full_loot_v0_3.js');
const {createServiceTiming} = require('./timed_loot_campaign_v0_5.js');
const catalog = new Map(profile.proposedWeapons.map(w => [w.id, runtimeWeapon(w)]));
const transitionFile = 'Assets/_Project/Content/Configs/Population/NpcBehaviorScenarios/npc_behaviour_transition_matrix_2a.asset';
const matrix = fs.readFileSync(transitionFile, 'utf8');
const afterTravel = Buffer.from(matrix.match(/previousBehavior: 24\s+allowedNextBehaviors: ([a-f0-9]+)/)[1], 'hex');
const permitted = new Set();
for (let i=0; i<afterTravel.length; i+=4) permitted.add(afterTravel.readInt32LE(i));
const population = require('./level_garrisons_snapshot_v0_7.json').rows;
const healthScales = {1:1.10, 2:1.02, 3:.92};
const digit = n => String(n).padStart(2,'0');
const distance = (a,b) => Math.hypot(a.x-b.x,a.y-b.y);
const nearest = (a, candidates) => candidates.reduce((best,c) => !best || distance(a,c)<distance(a,best)?c:best,null);
const mean = (a,b) => Math.round((a+b)/2);
function generator(seed) {
    return () => {seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296;};
}
function int(draw,min,max) {return min+Math.floor(draw()*(max-min+1));}
function state(actor, position, side, speed) {
    return {...actor,...position,side,speed,maxHull:actor.hull,maxShield:actor.shield,entry:0,active:true};
}
function scenario(level,faction,run,count,late,lootModel,service, sortie=null) {
    const input=buildCase(level,faction,run,{healthScales});
    const seed=41041+level*99173+run*397;
    const geometry=generator(seed), decisions=generator(seed+991), fire=generator(seed+1889);
    const player=state(input.actors[0],{x:0,y:0},'player',motion[level-1].playerExpeditionSpeed);
    const enemies=input.actors.slice(1).map((a,i)=>state(a,{x:300+int(geometry,0,180),y:i*150+int(geometry,-50,50)},'enemy',motion[a.level-1].npcSpeed));
    if(sortie){
        enemies.length=0;
        for(const [index,rank] of sortie.ranks.entries()){
            const item=buildCase(rank,faction,run+index*997,{healthScales}).actors.at(-1);
            const theta=geometry()*Math.PI*2, radius=300+geometry()*sortie.spread;
            enemies.push(state(item,{x:radius*Math.cos(theta),y:radius*Math.sin(theta)},'enemy',motion[rank-1].npcSpeed));
        }
    }
    if(sortie?.perimeter)player.x=-1650;
    const ranger=campaign.allies.find(a=>a.level===level && a.role===0);
    // Just arrived from enemy-bound travel. A clear field has no debris or planet.
    // An allied return route is assumed open. No operating ranger base in the reference case.
    const options=ranger.scenarios.find(s=>s.scenario===10).weights.filter(w=>permitted.has(w.behaviorType) && [10,22].includes(w.behaviorType));
    const probability=options.filter(w=>w.behaviorType===10).reduce((s,w)=>s+w.weight,0)/options.reduce((s,w)=>s+w.weight,0);
    if(!(probability>=0 && probability<=1)) throw new Error('Undefined scenario probability');
    const rangers=[];
    for(let i=0;i<count;i++){
        const participates=decisions()<probability;
        const group=ranger.groups[int(decisions,0,ranger.groups.length-1)];
        const h=ranger.hulls[0].candidateFields,stats=profile.profile.levels[level-1];
        const actor=state({hull:mean(h.MaximumHullMin,h.MaximumHullMax),shield:player.maxShield,
            guns:group.weapons.slice(0,Math.min(group.weaponCount,ranger.hulls[0].weaponSlots)).map(id=>catalog.get(id)),
            phase:int(decisions,1,10),droid:int(decisions,stats.droidMin,stats.droidMax)},
            {x:120+int(decisions,-75,75),y:i*70+int(decisions,-30,30)},'ranger',motion[level-1].npcSpeed);
        actor.entry=late; actor.active=participates;
        // A ranger choosing its return route exits the contact zone immediately in this approximation.
        if(participates) rangers.push(actor);
    }
    const actors=[player,...enemies,...rangers], hits=new Map(), deaths=[],step=15;
    let tick=0,ended=false,retreated=false,spawned=0,lastKill=0;
    const live=(a,t)=>a.hull>0 && a.entry<=t;
    const possibleTargets=(a, friends, foes)=>{
        if(a.side!=='enemy') return foes;
        return friends.length?friends:(player.hull>0?[player]:[]);
    };
    for(let frame=0;frame<=60*240;frame++){
        tick=frame/60;
        for(const hit of hits.get(frame)||[]){
            if(hit.target.hull<=0 || (hit.beam && hit.shooter.hull<=0))continue;
            const protectedDamage=Math.min(hit.target.shield,hit.amount);
            hit.target.shield-=protectedDamage;hit.target.hull-=hit.amount-protectedDamage;
            if(hit.target.hull<=0){
                deaths.push({victim:hit.target,shooter:hit.shooter});
                if(hit.target.side==='enemy')lastKill=tick;
            }
        }
        hits.delete(frame);
        if(player.hull<=0)break;
        if(sortie && frame%60===0 && tick>0 && (sortie.clock+tick)%(sortie.period ?? population[level-1].period)===0){
            const ranks=population[level-1].ranks;
            const deficit=ranks.map((rank,index)=>population[level-1].capacity[index]-
                enemies.filter(e=>e.hull>0&&e.level===rank).length);
            const missing=ranks.filter((rank,index)=>deficit[index]>0);
            if(missing.length && enemies.some(e=>e.hull>0)){
                const rank=missing[int(decisions,0,missing.length-1)];
                const a=buildCase(rank,faction,run+12345+spawned,{healthScales}).actors.at(-1);
                const newcomer=state(a,{x:0,y:500},'enemy',motion[rank-1].npcSpeed);
                enemies.push(newcomer);actors.push(newcomer);spawned++;
            }
        }
        if(sortie && enemies.some(e=>e.hull>0) && player.hull<player.maxHull*.28){
            retreated=true;break;
        }
        const foes=enemies.filter(a=>live(a,tick));
        if(!foes.length && !hits.size){ended=true;break;}
        if(frame%step!==0)continue;
        const friends=rangers.filter(a=>live(a,tick));
        const active=actors.filter(a=>live(a,tick));
        // Decide from the same world positions before committing any movement.
        const moves=[];
        for(const a of active){
            const targets=possibleTargets(a,friends,foes);
            if(!targets.length)continue;
            const target=nearest(a,targets);
            if(frame%60===0){
                if(tick>=a.phase && (tick-a.phase)%10===0)a.hull=Math.min(a.maxHull,a.hull+a.droid);
                a.follow=a===player?target:targets[int(decisions,0,targets.length-1)];
                for(const gun of a.guns){
                    const npc=a!==player, bounds=gun.rollBounds;
                    const range=npc?int(fire,...(bounds?.range||[gun.rangeMin,gun.rangeMax])):gun.rangeMax;
                    if(distance(a,target)>range)continue;
                    const life=npc?int(fire,...(bounds?.life||[gun.lifeMin,gun.lifeMax])):gun.lifeMin;
                    const damage=npc?int(fire,...(bounds?.damage||[gun.baseDamageMin,gun.baseDamageMax])):gun.baseDamageMin;
                    const splash=gun.shotType===4?(a.side==='enemy'?[...friends,player]:foes):[target];
                    for(const victim of splash){
                        const dist=distance(a,victim);
                        if(dist>range)continue;
                        // Quantize only the missile lookup distance to whole world units for cache reuse.
                        for(const delay of offsets({...gun,rangeMax:range,lifeMin:life},Math.max(1,Math.round(dist)),false)){
                            const arrives=frame+Math.max(1,Math.ceil(delay*60-1e-8));
                            if(!hits.has(arrives))hits.set(arrives,[]);
                            hits.get(arrives).push({target:victim,shooter:a,amount:damage,beam:gun.shotType===0});
                        }
                    }
                }
            }
            const follow=a.follow && live(a.follow,tick)?a.follow:target;
            const d=distance(a,follow);
            let stop=sortie?.perimeter && a===player
                ? Math.max(...a.guns.map(w=>w.rangeMax))*.90 : Math.min(...a.guns.map(w=>w.rangeMin))*.6;
            if(sortie?.adjustRange && a===player && tick-lastKill>40)
                stop=Math.min(...a.guns.map(w=>w.rangeMin))*.75;
            if(sortie?.runtimeHold && a!==player)
                stop=Math.max(3,Math.min(...a.guns.map(w=>w.rangeMin))*.90);
            let delta=d>0?Math.min(Math.max(0,d-stop),a.speed*step/60)/d:0;
            if(sortie && a===player && d<stop*(sortie.perimeter?.99:.85) && !friends.length && d>0)
                delta=-Math.min(stop-d,a.speed*step/60)/d;
            moves.push([a,a.x+(follow.x-a.x)*delta,a.y+(follow.y-a.y)*delta]);
        }
        for(const [a,x,y] of moves){a.x=x;a.y=y;}
    }
    // At the contact horizon the candidate pilot leaves for service while still alive.
    // If all enemies have fallen, unresolved incoming fire remains censored.
    if(sortie?.withdrawAtLimit && !ended && player.hull>0 && enemies.some(e=>e.hull>0))
        retreated=true;
    const enemyDead=deaths.filter(d=>d.victim.side==='enemy');
    const personal=enemyDead.filter(d=>d.shooter===player).length;
    const killedIds=deaths.map(d=>d.victim.side==='enemy'?
        'enemy_'+(faction==='ancient'?'ancients':faction)+'_L'+digit(d.victim.level)+'_01':ranger.id);
    const recovered=player.hull>0 && (ended||retreated);
    const defeatedLoadouts=deaths.map(({victim})=>({
        weapons:victim.guns.map(w=>w.id),engine:victim.side==='ranger'?'ship_engine_industrial_L'+digit(level)+'_01':
            'enemy_equipment_'+(faction==='ancient'?'ancients':faction)+'_engine_L'+digit(victim.level)+'_01'
    }));
    const loot=lootModel.resolve({state:lootModel.createState(seed+601),actorIds:recovered?killedIds:[],defeatedLoadouts:recovered?defeatedLoadouts:[],collectionChance:.5,traceItems:true});
    const timing=service({loot});
    const fuel=2*(12+7*(level-1))*3;
    const healingCycles=Math.floor((tick+timing.preRepairSpaceSeconds-player.phase)/10)-Math.floor((tick-player.phase)/10);
    const repair=recovered?Math.max(0,player.maxHull-player.hull-player.droid*healingCycles)+player.maxShield-player.shield:null;
    return {arrivals:count,rangersEngaged:rangers.filter(r=>r.entry<=tick).length,kills:enemyDead.length,personal,
        paidKills:ended?personal:0,clear:Number(ended),death:Number(player.hull<=0),timeout:Number(!ended && !retreated && player.hull>0),
        allyLosses:deaths.filter(d=>d.victim.side==='ranger').length,combatSeconds:tick,
        successfulSeconds:recovered?tick+timing.totalSeconds:0,repair:repair??0,successFuel:recovered?fuel:0,
        lootCredits:loot.saleCredits+loot.rawCredits,enemyGear:loot.soldItems.filter(i=>i.kind!=='item'&&i.actorId.startsWith('enemy_')).reduce((n,i)=>n+i.value,0),
        astralites:loot.astralites.reduce((s,x)=>s+x,0),probability,
        ...(sortie?{survivingRanks:enemies.filter(a=>a.hull>0).map(a=>a.level),retreated,spawned,serviceSeconds:timing.totalSeconds,
            resourceByFaction:loot.astralites,fullResetRepair:player.maxHull-1+player.maxShield}: {})};
}
function calculate(n=30){
    const rows=[];
    for(let level=1;level<=10;level++){
        const c=capacity[level-1], grab=source.equipment['ship_grabber_advanced_L'+digit(level)+'_01'];
        const loot=createFullLootModel({equipmentBudgets:prices,cargoCapacity:c.requiredFreeCapacity,gearQuota:c.candidateQuota,carriedAstralites:c.carriedReserve,maxObjectMass:grab.grabberStrengthMin});
        const reach=Number(fs.readFileSync(grab.path,'utf8').match(/^  GrabberRangeMax: (\d+)/m)[1]);
        for(const [arrivals,delay] of [[0,0],[1,0],[3,0],[3,12]]){
            const sums={};
            for(const faction of ['ai','ancient','infected'])for(let i=0;i<n;i++){
                const row=scenario(level,faction,5000+i,arrivals,delay,loot,createServiceTiming({maximumRange:reach}));
                for(const [k,v] of Object.entries(row))sums[k]=(sums[k]||0)+v;
            }
            const runs=n*3;
            if(sums.clear+sums.death+sums.timeout!==runs||sums.personal>sums.kills||sums.paidKills>sums.personal)throw Error('Encounter accounting');
            rows.push({level,arrivals,delay,runs,sums,shareOfKills:sums.kills?sums.personal/sums.kills:null,
                shareOfInitial:sums.personal/(runs*3),success:sums.clear/runs,
                successOnlyCostPerPaidKill:sums.paidKills?Math.ceil((sums.repair+sums.successFuel)/sums.paidKills):null});
        }
    }
    return {version:'0.14',rows,seedOffset:5000,runsPerFaction:n};
}
module.exports={calculate,scenario};
if(require.main===module){
    const result=calculate();
    fs.writeFileSync(path.join(__dirname,'mixed_sortie_snapshot_v0_14.json'),JSON.stringify(result,null,2)+'\n');
}
