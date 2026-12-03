const fs=require('fs'),path=require('path');
const input=JSON.parse(fs.readFileSync(path.join(__dirname,'starter_frontier_inputs_v0_34.json'),'utf8'));
const {candidate,campaign,motion,population,drops}=input;
const catalog=new Map(input.weaponRows.map(w=>[w.id,w]));
const permitted=new Set([10,22]); // No allied ship is instantiated in this probe.
const missileCache=new Map();
function missileTime(distance,life,visual,side=1){
    const key=[distance,life,JSON.stringify(visual),side].join('/');if(missileCache.has(key))return missileCache.get(key);
    const dt=1/60,start=[0,visual.lane*side],target=[distance,0];
    const lengthToTarget=Math.hypot(distance,start[1]),dir=[distance/lengthToTarget,-start[1]/lengthToTarget];
    const perp=[-dir[1],dir[0]],angle=side*Math.PI/6,leg=Math.max(visual.curve,lengthToTarget*.3);
    const launch=[dir[0]*Math.cos(angle)-dir[1]*Math.sin(angle),dir[0]*Math.sin(angle)+dir[1]*Math.cos(angle)];
    const points=[start,[start[0]+launch[0]*leg,start[1]+launch[1]*leg],
        [start[0]+(target[0]-start[0])*.65+perp[0]*visual.curve*side,
            start[1]+(target[1]-start[1])*.65+perp[1]*visual.curve*side],target];
    let position=[...start],segment=1;
    for(let frame=1;frame<=Math.ceil(life/dt);frame++){
        const t=frame*dt;if(t>=life){missileCache.set(key,null);return null;}
        const speed=visual.initial+(visual.final-visual.initial)*t/life;
        const dest=points[segment],dx=dest[0]-position[0],dy=dest[1]-position[1],length=Math.hypot(dx,dy);
        if(length<=visual.arrival||speed*dt>=length){position=[...dest];segment++;}
        else position=[position[0]+dx/length*speed*dt,position[1]+dy/length*speed*dt];
        if(segment===points.length){missileCache.set(key,t);return t;}
    }
    missileCache.set(key,null);return null;
}
function offsets(w,distance,conservative){
    const count=Math.max(1,w.shotCount),range=conservative?w.rangeMin:w.rangeMax,
        life=conservative?w.lifeMax:w.lifeMin;
    switch(w.shotType){
        case 0:return Array.from({length:count},(_,i)=>.9*(i+1)/count);
        case 1:{const slot=w.visual.sequence/count,gap=Math.min(w.visual.gap,Math.max(0,slot-.01));
            return Array.from({length:count},(_,i)=>slot*(i+1)-gap);}
        case 2:{const flight=missileTime(distance,life,w.visual);if(flight===null)return [];
            const slot=w.visual.sequence/count,gap=Math.min(w.visual.gap,Math.max(0,slot-.01));
            return Array.from({length:count},(_,i)=>slot*(i+1)-gap+flight);}
        case 3:return [Math.max(1,life-1)];
        case 4:{let low=0,high=1;for(let i=0;i<50;i++){const p=(low+high)/2;
            if(p*p*(3-2*p)<distance/range)low=p;else high=p;}
            return [w.visual.waveDuration*(low+high)/2];}
        default:throw new Error('Unknown shot type');
    }
}

function buildCase(level,faction,run,{healthScales={}}={}){
    let seed=(831571+level*11171+run)>>>0;
    const roll=(low,high)=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;
        return low+Math.floor(seed/4294967296*(high-low+1));};
    const ranks=level===1?[1,1,1]:level===2?(run%2?[1,1,2]:[1,2,2]):[level-2,level-1,level];
    const stats=candidate.profile.levels[level-1];
    const scale=healthScales[level]??1;
    const hullMin=Math.round(stats.hullMin*scale),hullMax=Math.round(stats.hullMax*scale),
        shieldMin=Math.round(stats.shieldMin*scale),shieldMax=Math.round(stats.shieldMax*scale);
    function guns(group){return group.weapons.map(id=>{const w=catalog.get(id),damage=roll(w.baseDamageMin,w.baseDamageMax),
        range=roll(w.rangeMin,w.rangeMax),life=roll(w.lifeMin,w.lifeMax);
        return {...w,baseDamageMin:damage,baseDamageMax:damage,rangeMin:range,rangeMax:range,lifeMin:life,lifeMax:life,
            rollBounds:{damage:[w.baseDamageMin,w.baseDamageMax],range:[w.rangeMin,w.rangeMax],life:[w.lifeMin,w.lifeMax]}};});}
    const actors=[{id:0,level,hull:Math.round((hullMin+hullMax)/2),
        shield:Math.round((shieldMin+shieldMax)/2),droid:roll(stats.droidMin,stats.droidMax),phase:roll(1,10),
        guns:guns(candidate.typicalGroups.silver[level-1])}];
    for(let i=0;i<3;i++){
        const rank=ranks[i],data=candidate.profile.levels[rank-1];
        const groups=candidate.proposedGroups.filter(g=>g.id.includes('enemy_'+faction+'_L'+String(rank).padStart(2,'0')+'_'))
            .sort((a,b)=>a.id.localeCompare(b.id));
        if(!groups.length)throw Error('Missing covered enemy group '+rank+' '+faction);
        const group=groups[roll(0,groups.length-1)];
        actors.push({id:i+1,level:rank,hull:data.enemyDefense-data.enemyShield,shield:data.enemyShield,
            droid:roll(data.droidMin,data.droidMax),phase:roll(1,10),guns:guns(group),groupId:group.id});
    }
    return {level,faction,run,ranks,actors};
}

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
    const player=state(buildCase(1,faction,run,{healthScales}).actors[0],{x:0,y:0},'player',motion[0].playerExpeditionSpeed);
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
    let tick=0,ended=false,retreated=false,spawned=0,lastKill=0,withdrawState=null,pickupUntil=0,firstRank=null,firstThresholds=0,collectedRanks=[],escapeAt=null;const gate={x:-1650,y:0};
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
        if(!withdrawState){
            const damagePercent=e=>100*(1-(Math.max(0,e.hull)+Math.max(0,e.shield))/(e.maxHull+e.maxShield));
            const first=enemies.find(e=>damagePercent(e)+1e-8>=sortie.threshold);
            if(player.hull<player.maxHull*.28 || tick>=180){withdrawState='escape';escapeAt=tick;}
            else if(first){firstRank=first.level;firstThresholds=Math.min(5,Math.floor((damagePercent(first)+1e-8)/20));withdrawState='pickup';pickupUntil=tick+sortie.lootSeconds;}
        }
        if(withdrawState==='pickup'){
            if(player.hull<player.maxHull*.28){withdrawState='escape';escapeAt=tick;}
            else if(tick>=pickupUntil){collectedRanks=[firstRank];withdrawState='escape';escapeAt=tick;}
        }
        if(withdrawState==='escape'&&distance(player,gate)<=20){ended=enemies.every(e=>e.hull<=0);retreated=!ended;break;}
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
        
        const foes=enemies.filter(a=>live(a,tick));
        if(!foes.length && !hits.size&&!withdrawState){withdrawState='escape';escapeAt=tick;}
        if(frame%step!==0)continue;
        const friends=rangers.filter(a=>live(a,tick));
        const active=actors.filter(a=>live(a,tick));
        // Decide from the same world positions before committing any movement.
        const moves=[];
        for(const a of active){
            if(a===player&&withdrawState){
                if(frame%60===0&&tick>=a.phase&&(tick-a.phase)%10===0)a.hull=Math.min(a.maxHull,a.hull+a.droid);
                if(withdrawState==='escape'){
                    let d=distance(a,gate),delta=d?Math.min(d,a.speed*step/60)/d:0;
                    moves.push([a,a.x+(gate.x-a.x)*delta,a.y+(gate.y-a.y)*delta]);
                }else moves.push([a,a.x,a.y]);
                continue;
            }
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
    // No automatic successful return at horizon.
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
    return {killedRanks:recovered?collectedRanks:[],thresholdCount:recovered&&collectedRanks.length?firstThresholds:0,escapeAt,actualKills:enemyDead.length,hullAfter:player.hull,shieldAfter:player.shield,arrivals:count,rangersEngaged:rangers.filter(r=>r.entry<=tick).length,kills:enemyDead.length,personal,
        paidKills:ended?personal:0,clear:Number(ended),death:Number(player.hull<=0),timeout:Number(!ended && !retreated && player.hull>0),
        allyLosses:deaths.filter(d=>d.victim.side==='ranger').length,combatSeconds:tick,
        successfulSeconds:recovered?tick+timing.totalSeconds:0,repair:repair??0,successFuel:recovered?fuel:0,
        lootCredits:loot.saleCredits+loot.rawCredits,enemyGear:loot.soldItems.filter(i=>i.kind!=='item'&&i.actorId.startsWith('enemy_')).reduce((n,i)=>n+i.value,0),
        astralites:loot.astralites.reduce((s,x)=>s+x,0),probability,
        ...(sortie?{survivingRanks:enemies.filter(a=>a.hull>0).map(a=>a.level),retreated,spawned,serviceSeconds:timing.totalSeconds,
            resourceByFaction:loot.astralites,fullResetRepair:player.maxHull-1+player.maxShield}: {})};
}


const conv=(a,b)=>{let o=Array(a.length+b.length-1).fill(0);for(let i=0;i<a.length;i++)for(let j=0;j<b.length;j++)o[i+j]+=a[i]*b[j];return o;};
function actorDist(rank,q,steps){let a=[1];if(rank===0)return a;for(let [lo,hi,p] of drops[rank-1].slice(0,steps)){let z=Array(hi+1).fill(0);z[0]=1-p*q;for(let i=lo;i<=hi;i++)z[i]=p*q/(hi-lo+1);a=conv(a,z);}return a}
const quant=(a,p)=>{a=a.slice().sort((x,y)=>x-y);return a.length?a[Math.max(0,Math.ceil(p*a.length)-1)]:null};
const loot={createState:()=>null,resolve:()=>({saleCredits:0,rawCredits:0,soldItems:[],astralites:[0,0,0]})};
const service=()=>({preRepairSpaceSeconds:11,totalSeconds:45});
const configs=[{id:"min",ranks:[1,2]},{id:"two_weak",ranks:[1,1,2]},{id:"two_strong",ranks:[1,2,2]},{id:"max",ranks:[1,1,2,2]}];
function budgetProbability(group,q,budget){
 const by=new Map();for(let x of group){if(!x.safe)continue;let cost=Math.ceil(x.fuel+x.repair),rank=x.collectedRank||0,k=cost+"|"+rank+"|"+x.thresholdCount;by.set(k,(by.get(k)||0)+1/group.length)}
 const transitions=[...by].map(([k,p])=>{let [cost,rank,steps]=k.split("|").map(Number),d=actorDist(rank,q,steps);let v=Array.from({length:10},(_,i)=>i===9?d.slice(9).reduce((a,b)=>a+b,0):d[i]||0);return {cost,p,v}});
 let states=new Map([[budget*10,1]]),success=0,rows=[];
 for(let trip=1;trip<=5;trip++){
  let next=new Map;for(let [key,p] of states){let C=Math.floor(key/10),A=key%10;for(let e of transitions){if(e.cost>C)continue;for(let a=0;a<10;a++){if(!e.v[a])continue;let pp=p*e.p*e.v[a],A2=A+a;if(A2>=9){success+=pp;continue;}let k=(C-e.cost)*10+A2;next.set(k,(next.get(k)||0)+pp)}}}
  states=next;rows.push({trip,success,remaining:[...states.values()].reduce((a,b)=>a+b,0)});
 }
 return rows;
}
function runProbe(){
 let outcomes=[];for(let c of configs)for(let threshold of [60,80,100])for(let lootSeconds of [5,10])for(let faction of ['ai','ancient','infected'])for(let k=0;k<30;k++){
  let run=70000+k+1000*configs.indexOf(c),b=scenario(2,faction,run,0,0,loot,service,{threshold,lootSeconds,ranks:c.ranks,clock:(run*17)%165,period:165,spread:850,perimeter:true,adjustRange:true,runtimeHold:true});
  if(c.ranks.length+b.spawned!==b.survivingRanks.length+b.kills)throw Error("population invariant");
  outcomes.push({composition:c.id,threshold,lootSeconds,faction,seed:run,initial:c.ranks.length,collectedRank:b.killedRanks[0]||0,thresholdCount:b.thresholdCount,kills:b.kills,safe:!b.death&&(b.clear||b.retreated),death:b.death,clear:b.clear,retreated:b.retreated,timeout:b.timeout,seconds:b.combatSeconds+45,fuel:114,repair:b.death?b.fullResetRepair:b.repair,spawned:b.spawned,hullAfter:b.hullAfter,shieldAfter:b.shieldAfter,escapeAt:b.escapeAt});
 }
 let rows=[];for(let c of configs)for(let threshold of [60,80,100])for(let lootSeconds of [5,10]){
  let group=outcomes.filter(x=>x.composition===c.id&&x.threshold===threshold&&x.lootSeconds===lootSeconds),safe=group.filter(x=>x.safe),budgets=[];
  for(let q of [.3,.5])for(let budget of [1000,2000]){let p=budgetProbability(group,q,budget);budgets.push({q,budget,p});}
  rows.push({composition:c.id,threshold,lootSeconds,n:group.length,safe:safe.length,dead:group.filter(x=>x.death).length,timeout:group.filter(x=>x.timeout).length,clear:group.filter(x=>x.clear).length,collected:safe.filter(x=>x.collectedRank).length,p50Cost:quant(safe.map(x=>Math.ceil(x.fuel+x.repair)),.5),p90Cost:quant(safe.map(x=>Math.ceil(x.fuel+x.repair)),.9),p50Seconds:quant(safe.map(x=>x.seconds),.5),p90Seconds:quant(safe.map(x=>x.seconds),.9),budgets});
 }
 return {rows,outcomes};
}

const result=runProbe();fs.writeFileSync(path.join(__dirname,'starter_threshold_budget_snapshot_v0_36.json'),JSON.stringify(result,null,2)+'\n');
