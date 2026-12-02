/* Stationary single-target damage events, with actual shot-type cadence.
 * This is a calculation of source semantics, not Unity/Play Mode verification.
 */
const fs=require('fs');const path=require('path');const crypto=require('crypto');
const profile=require('./weapon_semantics_snapshot_v0_9.json');
const source=require('./loot_source_snapshot_v0_3.json');
const lookup=new Map(profile.proposedWeapons.map(w=>[w.id,w]));
const scalar=(text,key)=>Number(text.match(new RegExp('^  '+key+': ([0-9.]+)','m'))?.[1]);
const prefabPaths=new Map(fs.readdirSync('Assets/_Project/Prefabs',{recursive:true})
    .filter(x=>x.endsWith('.prefab.meta')).map(relative=>{
        const meta=path.join('Assets/_Project/Prefabs',relative);
        return [fs.readFileSync(meta,'utf8').match(/^guid: ([a-f0-9]+)/m)[1],meta.slice(0,-5)];}));
const visualCache=new Map();
function visualSettings(text){
    const ref=text.match(/^  projectilePrefabRef:.*guid: ([a-f0-9]+)/m);
    if(ref&&visualCache.has(ref[1]))return visualCache.get(ref[1]);
    const settings={sequence:1,gap:.02,initial:60,final:220,arrival:.25,curve:.8,lane:.45,waveDuration:.8};
    if(ref){const file=prefabPaths.get(ref[1]);if(!file)throw new Error('Unresolved prefab '+ref[1]);
        const body=fs.readFileSync(file,'utf8');settings.path=file;
        settings.sha256=crypto.createHash('sha256').update(body).digest('hex');
        for(const [key,field]of Object.entries({sequence:'shotSequenceTickDuration01',gap:'shotGapTickDuration01',
            initial:'missileInitialSpeedUnitsPerSecond',final:'missileFinalSpeedUnitsPerSecond',
            arrival:'missileArrivalDistance',curve:'missileCurveOffset',lane:'missileLaneOffset',waveDuration:'waveTickDuration01'})){
            const value=scalar(body,field);if(Number.isFinite(value))settings[key]=value;
        }
        visualCache.set(ref[1],settings);
    }
    return settings;
}
function runtimeWeapon(w){
    const text=fs.readFileSync(w.path,'utf8');return {...w,
        rangeMin:scalar(text,'rangeMin'),rangeMax:scalar(text,'rangeMax'),
        lifeMin:scalar(text,'projectileLifetimeMin'),lifeMax:scalar(text,'projectileLifetimeMax'),
        visual:visualSettings(text)};
}
const weapons=new Map([...lookup].map(([id,w])=>[id,runtimeWeapon(w)]));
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
function killTime({group,level,distanceFraction=.75,conservative=true,phase=1,hitFactor=1}){
    const stats=profile.profile.levels[level-1],items=group.weapons.map(id=>weapons.get(id));
    const distance=Math.min(...items.map(w=>conservative?w.rangeMin:w.rangeMax))*distanceFraction;
    const keyItems=items.map(w=>({w,offset:offsets(w,distance,conservative)}));
    const events=[];
    for(let tick=0;tick<300;tick++)for(const{w,offset}of keyItems)for(const delay of offset)
        events.push({time:tick+delay,kind:'hit',damage:(conservative?w.baseDamageMin:w.baseDamageMax)*hitFactor,id:w.id});
    for(let t=phase;t<300;t+=10)events.push({time:t,kind:'heal',damage:conservative?stats.droidMax:stats.droidMin});
    events.sort((a,b)=>a.time-b.time||((a.kind==='hit'?0:1)-(b.kind==='hit'?0:1)));
    const maxHull=stats.enemyDefense-stats.enemyShield;
    let hull=maxHull,shield=stats.enemyShield,totalFiredHits=0,healed=0;
    for(const event of events){
        if(event.kind==='heal'){const delta=Math.min(event.damage,maxHull-hull);hull+=delta;healed+=delta;continue;}
        totalFiredHits++;const absorbed=Math.min(shield,event.damage);shield-=absorbed;hull-=event.damage-absorbed;
        if(hull<=1e-8)return {seconds:event.time,landedHits:totalFiredHits,
            triggerCycles:Math.ceil(event.time-1e-10),weaponActivations:items.length*Math.ceil(event.time-1e-10),healed,distance};
    }
    throw new Error('No kill in horizon '+group.id);
}
function calculate(){
    const rows=[];
    for(let level=1;level<=10;level++){
        const groups=profile.proposedGroups.filter(g=>g.id.includes('ally_ranger_')&&
            g.id.includes('_L'+String(level).padStart(2,'0')+'_'));
        const values=[];
        for(const group of groups)for(const conservative of[false,true])for(const fraction of[.25,.75])
            for(let phase=1;phase<=10;phase++)for(const hitFactor of[1,.9]){
                const kill=killTime({group,level,distanceFraction:fraction,conservative,phase,hitFactor});
                values.push({group:group.id,conservative,distanceFraction:fraction,phase,hitFactor,...kill});
            }
        rows.push({level,cases:values.length,
            seconds:[Math.min(...values.map(x=>x.seconds)),Math.max(...values.map(x=>x.seconds))],
            landedHits:[Math.min(...values.map(x=>x.landedHits)),Math.max(...values.map(x=>x.landedHits))],
            triggerCycles:[Math.min(...values.map(x=>x.triggerCycles)),Math.max(...values.map(x=>x.triggerCycles))],
            maximumDroidHealing:Math.max(...values.map(x=>x.healed)),values});
    }
    return {version:'weapon-timeline-v0.9',numericalStatus:'ASSUMPTION',rows,visualSettings:[...visualCache.values()],
        parameters:{firstFireAt:0,firePeriod:1,beamDuration:.9,waveDuration:.8,
            missileInitialSpeed:60,missileFinalSpeed:220,missileCurve:.8,missileArrival:.25,missileFrameRate:60},
        limitations:['Stationary point targets, all guns in range; no movement or collision radii',
            'Single enemy only, no wave multi-target advantage or friendly coalition',
            '100% hits is the stationary source path; 90% is a comparison proxy, not a found accuracy field',
            'Read prefab timing/missile settings and fixed target route port; no Unity frame/order validation',
            'Heavy uses the earlier GameDayChanged resolution cutoff max(1,lifetime-1)',
            'Some pending heavy/missile hits from destroyed shooters may remain in full combat; not present in this outgoing-only duel',
            'Damage-before-heal is a tie-order assumption matching the earlier calculation convention']};
}
module.exports={calculate,killTime,offsets,runtimeWeapon};
if(require.main===module){const result=calculate();fs.writeFileSync(path.join(__dirname,
    'weapon_timeline_snapshot_v0_9.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify(result.rows.map(({values,...r})=>r))+'\n');}
