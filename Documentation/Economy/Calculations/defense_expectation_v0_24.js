const fs=require('fs'),path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const calc=function(source,prices,combat,w,profile){
const med=a=>{a=[...a].sort((a,b)=>a-b);return(a[(a.length-1)>>1]+a[a.length>>1])/2};
const sum=(a,f=x=>x)=>a.reduce((s,x)=>s+f(x),0);
const p=new Map(prices.catalog.map(r=>[r.equipmentId,r.NewPrice]));
const groups=new Map(profile.proposedGroups.map(g=>[g.id,g]));
const actorRows=source.actors.filter(a=>a.enemy).map(a=>{let tab=source.tables[a.lootTable],value=0,astr=0,diam=0;for(let r of tab.rules){for(let x of r.generated){if(x.kind===40)astr+=(x.low+x.high)/2*x.chance;else if(x.kind===30)diam+=(x.low+x.high)/2*x.chance}
for(let h of a.hulls)for(let c of r.equipment){if(c.isComponent){let slot=h.slots.find(s=>s.slot===c.slot);if(slot)for(let id of slot.equipment){if(!p.has(id))throw Error(id);value+=p.get(id)*c.chance/a.hulls.length/slot.equipment.length}}
else for(let g of a.weaponGroups){let id=(groups.get(g)||source.weaponGroups[g]).weapons.slice(0,h.weaponSlots)[c.slot];if(id){if(!p.has(id))throw Error(id);value+=p.get(id)*c.chance/a.hulls.length/a.weaponGroups.length}}}}
return {id:a.id,level:a.level,dropValue:value,astr,diam,proposedCash:(200+40*(a.level-1))*.5}});
const byId=new Map(actorRows.map(r=>[r.id,r]));
const rows=[];const runs=prices.campaign.filter(r=>["holdout","independent"].includes(r.name)&&r.cleared===46);
for(let s=1;s<=10;s++){let inv=source.invasionGroups.filter(g=>g.galaxyLevel===s&&g.ruleId==="enemy_group_spawn_ai_01");let eq=sum(inv,g=>sum(g.entries,e=>(e.minimum+e.maximum)/2*byId.get(e.actorId).dropValue)) / inv.length,astr=sum(inv,g=>sum(g.entries,e=>(e.minimum+e.maximum)/2*byId.get(e.actorId).astr))/inv.length,raw=sum(inv,g=>sum(g.entries,e=>(e.minimum+e.maximum)/2*byId.get(e.actorId).proposedCash))/inv.length;
let count=sum(inv,g=>sum(g.entries,e=>(e.minimum+e.maximum)/2))/inv.length;
let solo=combat.outcomes.filter(r=>r.level===s&&r.policy==="solo"&&r.cleared&&r.personal>0),mixed=combat.outcomes.filter(r=>r.level===s&&r.policy==="three-late"&&r.cleared&&r.personal>0);
let soloCost=med(solo.map(r=>(r.fuel+r.repair+r.loss)/r.personal)),mixedCost=med(mixed.map(r=>(r.fuel+r.repair+r.loss)/r.personal));
let costPer=Math.max(soloCost,mixedCost),t=4+(s-1)*5/9,k=Math.max(1,Math.round(count*.3)),cost=Math.ceil(k*costPer),loot=eq*.2,cash=raw*.3;
let recon=[null,271,489,513,612,643,675,708,781,832][s-1],peace=w.otherIncomeRates[s-1],minTarget=(recon??peace)*1.1;
let lib;
if(s===1){let e=prices.results.filter(r=>r.level===1&&["holdout","independent"].includes(r.name));lib=sum(e,r=>r.allSales+r.cash+r.paid*w.ordinaryRewardPerPersonalKill[0]-r.costs-r.loss)/(sum(e,r=>r.seconds)/60)}
else{lib=med(runs.map(r=>{let l=r.sectorLedgers.find(l=>l.level===s);return(l.sales+l.cash+l.paid*w.ordinaryRewardPerPersonalKill[s-1]-l.fuelRepair-l.loss)/(l.seconds/60)}))}
let reward=Math.max(Math.ceil(cost/k),Math.ceil((minTarget*t+cost-loot-cash)/k)),maxReward=Math.floor((lib*t+cost-loot-cash-1)/k);
let net=(reward*k+loot+cash-cost)/t, vipNet=((reward*k+loot)*1.25+cash-cost)/t;
rows.push({s,count,k,t,gearBeforePickup:eq,gear:loot,astr20:astr*.2,astr30:astr*.3,proposedCash:cash,soloCost,mixedCost,cost,reward,maxReward,net,vipNet,lib,recon,peace,feasible:reward<=maxReward,gearOnlyNet:loot/t})
}return {actorRows,rows}};
const result=calc(read('loot_source_snapshot_v0_3.json'),read('retreat_sales_snapshot_v0_16.json'),read('liberation_interval_snapshot_v0_15.json'),read('liberation_wallet_snapshot_v0_16.json'),read('integer_profile_snapshot_v0_2.json'));
fs.writeFileSync(path.join(__dirname,'defense_expectation_snapshot_v0_24.json'),JSON.stringify(result,null,2)+'\n');
