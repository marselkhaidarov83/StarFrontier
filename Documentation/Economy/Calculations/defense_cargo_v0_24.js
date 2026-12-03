const fs=require('fs'),path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const {createFullLootModel}=require('./full_loot_v0_3');
const calc=function(create,source,cap,budget,prices,bounds){
const p=new Map(prices.catalog.map(r=>[r.equipmentId,r.NewPrice]));
const med=a=>{a=[...a].sort((a,b)=>a-b);return(a[(a.length-1)>>1]+a[a.length>>1])/2};
const avg=a=>a.reduce((s,x)=>s+x,0)/a.length;
const rows=[];for(let s=1;s<=10;s++){let c=cap.rows[s-1],bound=bounds[s-1],inv=source.invasionGroups.filter(g=>g.galaxyLevel===s&&g.ruleId==="enemy_group_spawn_ai_01");let maxMass=source.equipment['ship_grabber_advanced_L'+String(s).padStart(2,'0')+'_01'].grabberStrengthMin;let model=create({equipmentBudgets:budget.equipmentBudgets,cargoCapacity:c.requiredFreeCapacity,carriedAstralites:c.carriedReserve,gearQuota:c.candidateQuota,maxObjectMass:maxMass});
 for(let series of [0,1]){let sample=[];for(let i=0;i<2000;i++){let seed=(Math.imul(i+1+series*2000,2654435761)+s*19937)>>>0;let rng=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296};let g=inv[Math.floor(rng()*inv.length)];let ids=g.entries.flatMap(e=>Array(e.minimum+Math.floor(rng()*(e.maximum-e.minimum+1))).fill(e.actorId));let st=model.createState(seed);let loot=model.resolve({state:st,actorIds:ids,collectionChance:.2,traceItems:true});
 let gear=loot.soldItems.reduce((sum,item)=>{if(!p.has(item.id))throw Error(item.id);return sum+p.get(item.id)*item.quantity},0);
 sample.push({gear,cash:loot.rawCredits,astr:loot.astralites.reduce((a,b)=>a+b,0),selected:loot.equipmentSelectedBeforeCargo,picked:loot.weapons+loot.components,count:ids.length});}
 let gear=avg(sample.map(r=>r.gear)),cash=avg(sample.map(r=>r.cash)),astr=avg(sample.map(r=>r.astr)),t=bound.t,k=bound.k,cost=bound.cost,target=(bound.recon??bound.peace)*1.1;
 let reward=Math.max(Math.ceil(cost/k),Math.ceil((target*t+cost-gear-cash)/k)),maxReward=Math.floor((bound.lib*t+cost-gear-cash-1)/k);
 rows.push({s,series,n:sample.length,count:avg(sample.map(r=>r.count)),gear,medianGear:med(sample.map(r=>r.gear)),cash,astr,retained:sample.reduce((s,r)=>s+r.picked,0)/sample.reduce((s,r)=>s+r.selected,0),cost,k,t,reward,maxReward,net:(k*reward+gear+cash-cost)/t,netVIP:((k*reward+gear)*1.25+cash-cost)/t,lib:bound.lib,feasible:reward<=maxReward,breakEvenMinutes:(k*reward+gear+cash-cost)/bound.lib});}
 }return rows
};
const result=calc(createFullLootModel,read('loot_source_snapshot_v0_3.json'),read('loot_cargo_fit_v0_4.json'),read('retreat_price_fit_v0_6.json'),read('retreat_sales_snapshot_v0_16.json'),read('defense_expectation_snapshot_v0_24.json').rows);
fs.writeFileSync(path.join(__dirname,'defense_cargo_snapshot_v0_24.json'),JSON.stringify(result,null,2)+'\n');
