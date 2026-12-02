/* Damage-event trio model. Isolation is an assumed exposure pattern, not a
 * simulated maneuver. Includes AoE and projectile hits after shooter death.
 */
const fs=require('fs');const path=require('path');
const candidate=require('./player_typical_profile_snapshot_v0_11.json');
const {runtimeWeapon,offsets}=require('./weapon_timeline_v0_9.js');
const catalog=new Map(candidate.proposedWeapons.map(w=>[w.id,runtimeWeapon(w)]));
class Heap{
    constructor(){this.a=[];this.sequence=0;}
    less(a,b){return a.t<b.t-1e-10||Math.abs(a.t-b.t)<1e-10&&(a.priority<b.priority||a.priority===b.priority&&a.seq<b.seq);}
    push(e){e.seq=this.sequence++;let i=this.a.length;this.a.push(e);while(i){const p=(i-1)>>1;
        if(!this.less(this.a[i],this.a[p]))break;[this.a[i],this.a[p]]=[this.a[p],this.a[i]];i=p;}}
    pop(){if(!this.a.length)return null;const top=this.a[0],last=this.a.pop();if(this.a.length){this.a[0]=last;
        let i=0;for(;;){let j=i,l=2*i+1,r=l+1;if(l<this.a.length&&this.less(this.a[l],this.a[j]))j=l;
            if(r<this.a.length&&this.less(this.a[r],this.a[j]))j=r;if(j===i)break;
            [this.a[i],this.a[j]]=[this.a[j],this.a[i]];i=j;}}return top;}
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
        if(groups.length!==5)throw new Error('Expected five enemy groups');
        const group=groups[roll(0,groups.length-1)];
        actors.push({id:i+1,level:rank,hull:data.enemyDefense-data.enemyShield,shield:data.enemyShield,
            droid:roll(data.droidMin,data.droidMax),phase:roll(1,10),guns:guns(group),groupId:group.id});
    }
    return {level,faction,run,ranks,actors};
}
function simulate(input,{mode='isolated',distanceFraction=.5,distanceOverride=null,hitFactor=1,trace=false,npcRollMode='fixed'}={}){
    if(!['fixed','perAttack'].includes(npcRollMode))throw new Error('Invalid NPC roll mode');
    const actors=input.actors.map(actor=>({...actor,maxHull:actor.hull,maxShield:actor.shield,alive:true}));
    const queue=new Heap(),log=trace?[]:null;
    const distance=distanceOverride??Math.min(...actors.flatMap(a=>a.guns.map(w=>w.rangeMin)))*distanceFraction;
    let incomingPersistent=0,clearedAt=null,lastTime=0,landed=0;
    const finalState=()=>({enemiesKilled:actors.filter(a=>a.id>0&&!a.alive).length,
        playerHull:Math.max(0,actors[0].hull),playerShield:Math.max(0,actors[0].shield)});
    const active=()=>actors.find(a=>a.id>0&&a.alive)?.id;
    const quantize=t=>Math.ceil(t*60-1e-9)/60;
    for(const actor of actors){queue.push({t:0,kind:'fire',actor:actor.id,priority:3});
        queue.push({t:actor.phase,kind:'heal',actor:actor.id,priority:2});}
    const record=value=>{if(log)log.push(value);};
    function hit(e){
        if(e.persistentIncoming)incomingPersistent--;
        const target=actors[e.target],shooter=actors[e.actor];
        if(!target.alive||e.shotType===0&&!shooter.alive)return;
        const absorbed=Math.min(target.shield,e.damage);target.shield-=absorbed;target.hull-=e.damage-absorbed;landed++;
        record({t:e.t,kind:'hit',shooter:e.actor,target:e.target,weapon:e.weapon,damage:e.damage,
            hull:target.hull,shield:target.shield});
        if(target.hull<=0){target.alive=false;record({t:e.t,kind:'death',actor:target.id});
            if(!actors.some(a=>a.id>0&&a.alive)&&clearedAt===null)clearedAt=e.t;}
    }
    while(queue.a.length){
        const e=queue.pop();lastTime=e.t;
        if(e.t>300)return {survived:false,timeout:true,clearedAt,seconds:e.t,remaining:0,...finalState(),log};
        if(e.kind==='hit')hit(e);
        else{
            const actor=actors[e.actor];if(!actor.alive)continue;
            if(e.kind==='heal'){
                actor.hull=Math.min(actor.maxHull,actor.hull+actor.droid);
                queue.push({...e,t:e.t+10});
            }else{
                const selected=active();
                if(selected!==undefined&&(actor.id===0||mode==='combined'||actor.id===selected)){
                    let attackSeed=(516311+input.level*11171+input.run*113+actor.id*8719+Math.round(e.t)*65537)>>>0;
                    const roll=([low,high])=>{attackSeed=(Math.imul(attackSeed,1664525)+1013904223)>>>0;
                        return low+Math.floor(attackSeed/4294967296*(high-low+1));};
                    for(const gun of actor.guns){
                        let w=gun;
                        if(actor.id>0&&npcRollMode==='perAttack'){
                            const damage=roll(gun.rollBounds.damage),range=roll(gun.rollBounds.range),life=roll(gun.rollBounds.life);
                            w={...gun,baseDamageMin:damage,baseDamageMax:damage,rangeMin:range,rangeMax:range,lifeMin:life,lifeMax:life};
                        }
                        const targets=actor.id!==0?[0]:w.shotType===4&&mode==='combined'
                            ?actors.filter(a=>a.id>0&&a.alive).map(a=>a.id):[selected];
                        for(const target of targets)for(const delay of offsets(w,distance,false)){
                            const persistentIncoming=actor.id>0&&w.shotType!==0;
                            if(persistentIncoming)incomingPersistent++;
                            queue.push({t:quantize(e.t+delay),kind:'hit',priority:actor.id>0?0:1,
                                actor:actor.id,target,weapon:w.id,shotType:w.shotType,
                                damage:w.baseDamageMin*hitFactor,persistentIncoming});
                        }
                    }
                }
                if(actors.some(a=>a.id>0&&a.alive))queue.push({...e,t:e.t+1});
            }
        }
        if(!actors[0].alive)return {survived:false,timeout:false,clearedAt,seconds:lastTime,
            tailDeath:clearedAt!==null,remaining:0,landed,...finalState(),log};
        if(clearedAt!==null&&incomingPersistent===0)break;
    }
    return {survived:actors[0].alive,clearedAt,seconds:lastTime,tailDeath:false,
        remaining:actors[0].hull+actors[0].shield,...finalState(),
        remainingFraction:(actors[0].hull+actors[0].shield)/(actors[0].maxHull+actors[0].maxShield),landed,log};
}
function calculate(runs=100,progress=()=>{},{healthScales={},runOffset=0,npcRollMode='fixed'}={}){
    if(!Number.isInteger(runs)||runs<1||!Number.isInteger(runOffset)||runOffset<0)throw new Error('Invalid cohort');
    const rows=[],examples=[];
    for(let level=1;level<=10;level++)for(const faction of['ai','ancient','infected']){
        const combined=[],isolated=[];
        for(let run=0;run<runs;run++){
            const input=buildCase(level,faction,run+runOffset,{healthScales});
            for(const mode of['isolated','combined']){
                const output=simulate(input,{mode,trace:run===0,npcRollMode});
                (mode==='isolated'?isolated:combined).push(output);
                if(run===0)examples.push({level,faction,mode,input,output});
            }
        }
        const quantiles=values=>{const sorted=[...values].sort((a,b)=>a-b);return {
            mean:values.reduce((s,v)=>s+v,0)/values.length,p10:sorted[Math.floor((sorted.length-1)*.1)],
            median:sorted[Math.floor((sorted.length-1)*.5)],p90:sorted[Math.floor((sorted.length-1)*.9)]};};
        const stats=(values)=>({wins:values.filter(v=>v.survived).length,winRate:values.filter(v=>v.survived).length/runs,
            tailDeaths:values.filter(v=>v.tailDeath).length,minimumRemainingFraction:Math.min(...values.map(v=>v.remainingFraction||0)),
            minimumSeconds:Math.min(...values.map(v=>v.seconds)),maximumSeconds:Math.max(...values.map(v=>v.seconds)),
            seconds:quantiles(values.map(v=>v.seconds)),remainingFraction:quantiles(values.map(v=>v.remainingFraction||0))});
        const row={level,faction,runs,isolated:stats(isolated),combined:stats(combined)};rows.push(row);progress(row);
    }
    return {version:'trio-events-v0.11',numericalStatus:'ASSUMPTION',runsPerLevelFaction:runs,rows,examples,
        inputs:{player:'Silver typical calculation loadout; midpoint hull/shield; random fixed weapon rolls',
            hitFactor:1,distanceFraction:.5,tickSeconds:1,frameRate:60,healthScales,runOffset,npcRollMode,
            randomGenerator:'LCG uniform ranges, not a byte-for-byte reproduction of System.Random/string seeds'},
        limitations:['Isolation is assumed, not obtained by engine speed or AI simulation',
            'No allied combat, flight, repairs or cargo; cannot infer campaign earnings from this alone',
            'Point targets, stationary positions and all weapons in range',
            'Enemy hits win equal-time ordering; damage before healing, then firing',
            'Projectile timing port and GameDayChanged cutoff require Unity verification after implementation',
            'No collision radius, movement-induced missile timeout or wave avoidance is modeled']};
}
module.exports={buildCase,simulate,calculate};
if(require.main===module){const result=calculate(Number(process.argv[2]||100),row=>process.stdout.write(
    JSON.stringify({level:row.level,faction:row.faction,isolated:row.isolated.winRate,combined:row.combined.winRate,
        isolatedTailDeaths:row.isolated.tailDeaths})+'\n'));
    const{examples,...summary}=result;
    fs.writeFileSync(path.join(__dirname,'trio_events_snapshot_v0_11.json'),JSON.stringify(summary,null,2)+'\n');
    fs.writeFileSync(path.join(__dirname,'trio_events_examples_v0_11.json'),JSON.stringify(examples,null,2)+'\n');}
