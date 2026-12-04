// Targeted v0.93 replay from frozen numerical inputs, no Unity checkout required.
function calculate(f,from=0,to=49){
const j=n=>JSON.parse(f[n+".json"]);
const m={exports:{}};new Function("require","module","function replaceOnce(s,a,b){if(s.split(a).length!==2)throw Error('Missing/ambiguous patch: '+a);return s.replace(a,b);}\nfunction validPending(hits){\n for(const [frame,events] of hits){const valid=events.filter(h=>h.target.hull>0&&(!h.beam||h.shooter.hull>0));if(valid.length)hits.set(frame,valid);else hits.delete(frame);}\n return hits.size;\n}\nfunction patchSortie(s){\n // Extend ONLY the terminal projectile drain, never the active encounter horizon.\n s=replaceOnce(s,'for(let frame=0;frame<=60*240;frame++){','for(let frame=0;frame<=60*240 || (!enemies.some(e=>e.hull>0)&&hits.size>0);frame++){');\n s=replaceOnce(s,'if(!foes.length && !hits.size){ended=true;break;}','if(!foes.length && !validPending(hits)){ended=true;break;} if(frame>=60*240&&!foes.length)continue;');\n s=replaceOnce(s,'const enemyDead=deaths.filter(d=>d.victim.side===\\'enemy\\');','if(!ended&&!retreated&&player.hull>0&&!enemies.some(e=>e.hull>0)&&!validPending(hits))ended=true;\\n    const enemyDead=deaths.filter(d=>d.victim.side===\\'enemy\\');');\n // Avoid declaring victory if a newly added target exists; valid hostile hits still resolve in frame order.\n return 'const validPending='+validPending.toString()+';\\n'+s;\n}\nfunction patchBudget(s,maxTrips){\n if(!Number.isInteger(maxTrips)||maxTrips<18||maxTrips>180)throw Error('invalid trip budget');\n s=replaceOnce(s,'for(let trip=0;trip<18;trip++){','for(let trip=0;trip<'+maxTrips+';trip++){');\n s=replaceOnce(s,'let ranks=full.slice(),clock=(seed*17+systemIndex*23)%period;','let ranks=full.slice(),clock=(seed*17+systemIndex*23)%period;');\n s=replaceOnce(s,'if(b.timeout)break;','if(b.timeout){out.terminal=\"timeout\";break;}');\n s=replaceOnce(s,'return out;\\n}', 'out.remainingRanks=ranks.slice();out.clock=clock;out.terminal=out.cleared?\"cleared\":(out.terminal||\"trip_budget\");return out;\\n}');\n return s;\n}\n\nmodule.exports={validPending,patchSortie,patchBudget};")(n=>({}),m);
const c=j("recovery_runtime_v0_95"),visuals=new Map(c.visuals.map(({guid,metaBlob,...v})=>[guid,v])),raw=new Map(c.rows.map(x=>[x.id,x]));
const p=j("player_typical_profile_snapshot_v0_11"),weapons=new Map(p.proposedWeapons.map(w=>[w.id,w]));
const runtimeWeapon=w=>{let r=raw.get(w.id);if(!r)throw Error("missing "+w.id);let visual=r.prefab?visuals.get(r.prefab):{sequence:1,gap:.02,initial:60,final:220,arrival:.25,curve:.8,lane:.45,waveDuration:.8};if(!visual)throw Error("visual");return {...w,rangeMin:r.rangeMin,rangeMax:r.rangeMax,lifeMin:r.lifeMin,lifeMax:r.lifeMax,visual};};
const catalog={get:id=>runtimeWeapon(weapons.get(id))};
let s=f["trio_events_v0_11.js"];const buildCase=new Function("candidate","catalog",s.slice(s.indexOf("function buildCase("),s.indexOf("function simulate("))+"\nreturn buildCase;")(p,catalog);
s=f["weapon_timeline_v0_9.js"];const offsets=new Function(s.slice(s.indexOf("const missileCache="),s.indexOf("function killTime("))+"\nreturn offsets;")();
s=f["full_loot_v0_3.js"];const lm={exports:{}};new Function("require","module",s)(n=>n.includes("loot_source")?j("loot_source_snapshot_v0_3"):n.includes("integer_profile")?j("integer_profile_snapshot_v0_2"):null,lm);
const cargo=j("loot_cargo_fit_v0_4").rows,atomic=j("atomic_time_budget_v0_5");s=f["timed_loot_campaign_v0_5.js"];
const createServiceTiming=new Function("atomic","cargo",s.slice(s.indexOf("function createServiceTiming("),s.indexOf("\nfunction calculate("))+"\nreturn createServiceTiming;")(atomic,cargo.find(x=>x.level===10));
const source=j("loot_source_snapshot_v0_3"),garrisons=j("level_garrisons_snapshot_v0_7").rows,motion=j("engine_speed_snapshot_v0_10").motion,campaign=j("campaign_inputs_snapshot_v0_13");
const dm={exports:{}};new Function("require","module",f["death_loss_v0_8.js"])(n=>n.includes("death_loss_inputs")?j("death_loss_inputs_v0_8"):n.includes("integer_profile")?j("integer_profile_snapshot_v0_2"):n.includes("loot_source")?source:n.includes("level_garrisons")?j("level_garrisons_snapshot_v0_7"):{},dm);
const old=f["mixed_sortie_v0_14.js"],fixed=m.exports.patchSortie(old);
function create(src){return new Function("validPending","buildCase","motion","campaign","permitted","population","offsets","healthScales","catalog",src.slice(src.indexOf("const digit ="),src.indexOf("function calculate(n=30)"))+"\nreturn scenario;")(m.exports.validPending,buildCase,motion,campaign,new Set(c.transition.permitted),garrisons,offsets,{1:1.10,2:1.02,3:.92},catalog)}
const oldScenario=create(old),newScenario=create(fixed);
function createRun(src,scenario){return new Function("garrisons","scenario",src.slice(src.indexOf("function runSystem("),src.indexOf("\nfunction calculate("))+"\nreturn runSystem;")(garrisons,scenario)}
const baseline=createRun(f["liberation_budget_v0_14.js"],oldScenario),retry=createRun(m.exports.patchBudget(f["liberation_budget_v0_14.js"],54),newScenario);
const rows=[],quotes=new Map(c.quotes.map(x=>[x.id,x]));
const expectedKnown={3:{cleared:false,trips:1,personal:10,seconds:285,respawn:2},43:{cleared:false,trips:1,personal:10,seconds:285,respawn:2},5:{cleared:false,trips:18,personal:18,seconds:2069,respawn:8}};
for(const item of c.cases.slice(from,to)){
 const {seed,site,level}=item,period=c.periods[level-1],cap=cargo[level-1],grab=source.equipment["ship_grabber_advanced_L"+String(level).padStart(2,"0")+"_01"];
 const timing=createServiceTiming({maximumRange:c.grabbers[level].maximumRange});
 const policy={count:0,delay:0,period,perimeter:true,adjustRange:true,runtimeHold:true,withdrawAtLimit:true};
 const reward=[150,150,150,300,300,550,1150,2050,2300,4200][level-1];
 function replay(run){
  let manifests=[];
  const loot=lm.exports.createFullLootModel({equipmentBudgets:j("retreat_price_fit_v0_6").equipmentBudgets,cargoCapacity:cap.requiredFreeCapacity,carriedAstralites:cap.carriedReserve,gearQuota:cap.candidateQuota,maxObjectMass:grab.grabberStrengthMin});
  const resolve=loot.resolve;
  loot.resolve=args=>{let r=resolve(args);if(r.soldItems.reduce((s,x)=>s+x.value,0)!==r.saleCredits)throw Error("sale accounting");
   let sales=r.soldItems.reduce((s,x)=>{let q=quotes.get(x.id);if(!q)return s+x.value;if(x.quantity!==1||q.oldPrice!==x.value)throw Error("quote mismatch "+x.id);return s+q.newPrice;},0);
   manifests.push({oldSales:r.saleCredits,sales,cash:r.rawCredits});return r;
  };
  const x=run(level,site,seed,policy,{loot,timing,deathEquipment:dm.exports.enumerate(dm.exports.makeLoadout(level)).expectedReplacementCost});
  if(x.events.length!==manifests.length)throw Error("manifest count");
  let net=0,peak=0,sales=0,cash=0,oldSales=0,events=x.events.map((e,i)=>{let r=manifests[i],cost=e.cost+e.repair+e.loss;
   if(e.loot!==r.oldSales+r.cash)throw Error("loot accounting");
   peak=Math.max(peak,cost-net);let delta=r.sales+r.cash+e.paid*reward-cost;net+=delta;sales+=r.sales;cash+=r.cash;oldSales+=r.oldSales;return {...e,...r,net:delta};});
  const {events:discard,...totals}=x;
  if(net!==sales+cash+x.paid*reward-x.fuel-x.repair-x.loss||oldSales+cash!==x.loot)throw Error("wallet invariant");
  return {...totals,sales,cash,net,peak,events};
 }
 const x=item.first?replay(baseline):null,y=replay(retry);
 if(x&&x.cleared)throw Error("baseline unexpectedly successful "+seed);
 for(const [k,v] of Object.entries(item.first?expectedKnown[seed]??{}:{}))if(x[k]!==v)throw Error("known baseline mismatch "+seed+" "+k);
 if(y.initial+y.respawn!==y.enemyKills+y.remainingRanks.length||y.paid>y.personal)throw Error("population or reward");
 rows.push({...item,period,baseline:x,fixed:y});
}
return {version:"v0.95",historicalRef:c.historicalRef,from,to,rows,limitations:["First failed system plus ordered suffix; no full campaign wallet until ledger reconciliation.","Original AI approximation and reset surviving-rank health between sorties; no ranger help.","Actual item-level v0.16 sale prices, no hypothetical new prices. Peak assumes all costs of each sortie paid before proceeds."]};
}
module.exports={calculate};
if(require.main===module){
 const fs=require('fs'),path=require('path');const names=["mixed_sortie_v0_14.js","liberation_budget_v0_14.js","trio_events_v0_11.js","weapon_timeline_v0_9.js","full_loot_v0_3.js","timed_loot_campaign_v0_5.js","campaign_inputs_snapshot_v0_13.json","player_typical_profile_snapshot_v0_11.json","engine_speed_snapshot_v0_10.json","level_garrisons_snapshot_v0_7.json","loot_cargo_fit_v0_4.json","retreat_price_fit_v0_6.json","loot_source_snapshot_v0_3.json","integer_profile_snapshot_v0_2.json","atomic_time_budget_v0_5.json","recovery_runtime_v0_95.json","death_loss_v0_8.js","death_loss_inputs_v0_8.json"];
 const f=Object.fromEntries(names.map(n=>[n,fs.readFileSync(path.join(__dirname,n),'utf8')]));
 const [from="0",to="49"]=process.argv.slice(2);
 fs.writeFileSync(path.join(__dirname,"campaign_suffix_replay_v0_95_"+from+"_"+to+".json"),JSON.stringify(calculate(f,Number(from),Number(to)),null,2)+"\n");
}
