// Conditional offscreen attrition kernel; not Unity simulation.
// Node: node invasion_attrition_v0_47.js
function calculate(pop,health,combat,recap) {
 const mean=(a,b)=>(a+b)/2, roles=[0,10,20,30,40], types=['ranger','military','trade','science','medical'];
 const stationWeights={ai:[22,8,16,35,12],ancient:[22,35,12,16,8],infected:[16,8,22,12,35]};
 const rng=seed=>()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296};
 const sample=(r,a,b)=>a+Math.floor(r()*(b-a+1));
 const all=Object.fromEntries(pop.allies.map(x=>[x.id,x]));
 const stats=combat.profile.levels, h=health.healthRows;
 const output=[]; const stationHealth=[400,750,950,1700,2200,3500,4200,5900,6800,7850];
 function run(level,type,built,faction,rate,seed,stationLevel=1,healthMode='current') {
  let r=rng(seed), row=recap.profiles[level-1],spawn=pop.spawn.find(x=>x.path.endsWith('ally_spawn_'+type+'_01.asset')).rows[level-1];
  let allies=[],enemies=[],station= built?(healthMode==='scaled'?stationHealth[stationLevel-1]:400+50*(stationLevel-1)):0, destroyedAt=null,casualties=0,enemyDead=0,stationDamage=0,added=0;
  let id=0; const unit=(s,hull,shield,dps,role,source=false)=>({id:id++,hp:hull,max:hull,shield,dps,role,source,repair:mean(s.droidMin,s.droidMax),phase:sample(r,1,10)});
  function addAlly(entry,source=false){
   let a=all[entry.actorId],s=stats[level-1],hh=a.hulls[0].candidateFields,ss=h[level-1],group=a.groups[sample(r,0,a.groups.length-1)];
   let u=unit(s,Math.round(mean(hh.MaximumHullMin,hh.MaximumHullMax)),Math.round(mean(ss.shieldMin,ss.shieldMax)),group.meanNominalVolley,a.role,source);
   // Military in space; ranger chooses attack/other from raw threat weights, not filtered runtime.
   // Other roles shelter on planets (optimistic for their survival, do not block capture).
   let w=a.scenarios.find(s=>s.scenario===10).weights;let p=w.find(x=>x.behaviorType===10)?.weight??0,total=w.reduce((n,x)=>n+x.weight,0);
   u.fights=a.role===10||(a.role===0&&r()<p/total);
   u.space=u.fights; allies.push(u); return u;
  }
  for(let e of spawn.entries){let n=sample(r,e.min,e.max);for(let k=0;k<n;k++)addAlly(e);}
  let mil=spawn.entries.find(e=>e.actorId.includes('military'));
  if(built&&type==='military')for(let k=0;k<stationLevel;k++)addAlly(mil,true); // L1 station complement 1; station_military_spawn_L01.asset b555887118c32197383c5e28632573b19659791c
  for(let e of row.attack){let n=sample(r,e.min,e.max),s=stats[e.rank-1];for(let i=0;i<n;i++)enemies.push(unit(s,s.enemyDefense-s.enemyShield,s.enemyShield,s.enemyDamage/.9,-1));}
  const initialEnemies=enemies.length,initialDefenders=allies.filter(x=>x.space).length;
  function damage(u,d){let shield=Math.min(u.shield,d);u.shield-=shield;u.hp-=d-shield;}
  const alive=u=>u.hp>0;
  const choose=(arr)=>arr[sample(r,0,arr.length-1)];
  let ticks=0;
  for(let t=1;t<=1800;t++){
   ticks=t;
   // Actual spawn condition: ordinary enemy replenishment forbidden while invasion active.
   // Ordinary allies continue to spawn during invasion; per-entry 1/period.
   if(t%spawn.onlineSeconds===0)for(let e of spawn.entries)if(allies.filter(x=>alive(x)&&!x.source&&x.role===all[e.actorId].role).length<e.max){addAlly(e);added++;}
   if(type==='military'&&station>0&&t%(180-10*stationLevel)===0&&allies.filter(x=>alive(x)&&x.source).length<stationLevel){addAlly(mil,true);added++;}
   let ea=enemies.filter(alive),aa=allies.filter(alive),space=aa.filter(x=>x.space);
   if(!ea.length)return {outcome:'defended',ticks,initialEnemies,initialDefenders,enemyDead,casualties,station,stationDamage,destroyedAt,added};
   // At least one enemy, player absent, no military on any planet, no ally in space, no station.
   if(t>=5&&!aa.some(x=>x.role===10)&&!space.length&&station<=0)return {outcome:'captured',ticks,initialEnemies,initialDefenders,enemyDead,casualties,station,stationDamage,destroyedAt,added};
   // Common rate is delivered fraction of nominal volley per second; independent draws.
   // Rechoose station-vs-ship each 10s or if target no longer valid.
   let attacks=[];
   for(let e of ea){
    if(t%10===1||e.targetStation===undefined||(e.targetStation&&station<=0)||(!e.targetStation&&!space.length)){
     let sw=station>0?stationWeights[faction][types.indexOf(type)]:0;
     e.targetStation=sw>0&&(!space.length||r()<sw/(40+sw)); // other role-specific attack weights omitted; sensitivity
    }
    if(r()>=rate)continue;
    if(e.targetStation&&station>0)attacks.push([null,e.dps]);
    else if(space.length)attacks.push([choose(space),e.dps]);
   }
   for(let a of space)if(a.fights&&r()<rate)attacks.push([choose(ea),a.dps]);
   for(let [target,d] of attacks){if(target===null){let applied=Math.min(station,d);station-=applied;stationDamage+=applied;if(station<=0&&destroyedAt===null)destroyedAt=t;}else if(alive(target)){damage(target,d);if(!alive(target)){if(target.role===-1)enemyDead++;else casualties++;}}}
   for(let u of [...ea,...space])if(alive(u)&&t%10===u.phase%10)u.hp=Math.min(u.max,u.hp+u.repair);
  }
  return {outcome:'unresolved',ticks,initialEnemies,initialDefenders,enemyDead,casualties,station,stationDamage,destroyedAt,added};
 }
 for(let level=2;level<=10;level++)for(let type of [...types,'balanced'])for(let stationLevel=0;stationLevel<=(type==='balanced'?0:Math.min(5,level));stationLevel++)for(let mode of (stationLevel===0?['current']:['current','scaled'])){
  let rate=.25,built=stationLevel>0,count={captured:0,defended:0,unresolved:0},rows=[],n=0;
  for(let [fi,faction] of ['ai','ancient','infected'].entries())for(let seed=0;seed<12;seed++){let x=run(level,type,built,faction,rate,41001+level*10000+fi*1000+seed,Math.max(1,stationLevel),mode);count[x.outcome]++;n++;rows.push(x);}
  let quant=(a,p)=>{a=a.slice().sort((x,y)=>x-y);return a.length?a[Math.ceil(a.length*p)-1]:null;};
  output.push({level,type,built,stationLevel,mode,rate,n,samples:rows.map(x=>[x.outcome,x.ticks,x.destroyedAt]),...count,p50ResolvedSeconds:quant(rows.filter(x=>x.outcome!=='unresolved').map(x=>x.ticks),.5),p90ResolvedSeconds:quant(rows.filter(x=>x.outcome!=='unresolved').map(x=>x.ticks),.9),stationDestroyed:rows.filter(x=>x.destroyedAt!==null).length,meanAlliedLosses:rows.reduce((s,x)=>s+x.casualties,0)/n,meanReinforcements:rows.reduce((s,x)=>s+x.added,0)/n});
 }
 return output;
}
if(typeof require!=='undefined'&&typeof module!=='undefined'&&require.main===module){
 const fs=require('fs'),p=require('path'),read=n=>JSON.parse(fs.readFileSync(p.join(__dirname,n),'utf8'));
 const rows=calculate(read('campaign_inputs_snapshot_v0_13.json'),read('trio_calibration_snapshot_v0_12.json'),read('player_typical_profile_snapshot_v0_11.json'),read('recapture_population_inputs_v0_29.json'));
 fs.writeFileSync(p.join(__dirname,'invasion_campaign_kernel_v0_49.json'),JSON.stringify({rows},null,2)+'\n');
}
