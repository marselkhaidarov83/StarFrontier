const fs=require('fs'),path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const {createFullLootModel}=require('./full_loot_v0_3');
const calc=function(create,source,cap,budget,prices,plan){
const p=new Map(prices.catalog.map(r=>[r.equipmentId,r.NewPrice]));
const avg=a=>a.reduce((s,x)=>s+x,0)/a.length;
const rows=[];for(let s=1;s<=10;s++){let c=cap.rows[s-1],choice=plan.best.counts[s-1],inv=source.invasionGroups.filter(g=>g.galaxyLevel===s&&g.ruleId==="enemy_group_spawn_ai_01");let maxMass=source.equipment['ship_grabber_advanced_L'+String(s).padStart(2,'0')+'_01'].grabberStrengthMin;let model=create({equipmentBudgets:budget.equipmentBudgets,cargoCapacity:c.requiredFreeCapacity,carriedAstralites:c.carriedReserve,gearQuota:c.candidateQuota,maxObjectMass:maxMass});
 for(let series of [0,1]){let sample=[];for(let i=0;i<2000;i++){let seed=(Math.imul(i+1+series*2000,2246822519)+s*19937)>>>0;let rng=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296};let g=inv[Math.floor(rng()*inv.length)];let ids=g.entries.flatMap((e,j)=>Array(Math.floor(choice.counts[j])+(rng()<choice.counts[j]%1?1:0)).fill(e.actorId));let st=model.createState(seed);let loot=model.resolve({state:st,actorIds:ids,collectionChance:.2,traceItems:true});
 let gear=loot.soldItems.reduce((sum,item)=>{if(!p.has(item.id))throw Error(item.id);return sum+p.get(item.id)*item.quantity},0);
 sample.push({gear,cash:loot.rawCredits,astr:loot.astralites.reduce((a,b)=>a+b,0),selected:loot.equipmentSelectedBeforeCargo,picked:loot.weapons+loot.components,count:ids.length});}
 let gear=avg(sample.map(r=>r.gear)),cash=avg(sample.map(r=>r.cash)),astr=avg(sample.map(r=>r.astr)),t=4+(s-1)*5/9,k=choice.k,cost=choice.cost;
 let nets=plan.cases.map(({vip,mission})=>((choice.reward*k*(1+mission)+gear)*(1+vip)+cash-cost)/t),lib=plan.rows[s-1].lib;
 rows.push({s,series,n:sample.length,count:avg(sample.map(r=>r.count)),gear,cash,astr,retained:sample.reduce((s,r)=>s+r.picked,0)/sample.reduce((s,r)=>s+r.selected,0),cost,k,t,reward:choice.reward,nets,lib,minRatio:Math.min(...nets.map((v,i)=>lib[i]/v)),passOrder:nets.every((n,i)=>n<lib[i]),passMargin:nets.every((n,i)=>n*1.1<=lib[i])});}
 }return rows
};
const plan=read('invasion_group_margin_summary_v0_24.json');
let last=0;for(let c of plan.best.counts){c.reward=Math.max(last,c.reward);last=c.reward}plan.best.counts[9].counts=[1,1.5,2];
const result=calc(createFullLootModel,read('loot_source_snapshot_v0_3.json'),read('loot_cargo_fit_v0_4.json'),read('retreat_price_fit_v0_6.json'),read('retreat_sales_snapshot_v0_16.json'),plan);
fs.writeFileSync(path.join(__dirname,'invasion_group_final_cargo_v0_24.json'),JSON.stringify(result,null,2)+'\n');
