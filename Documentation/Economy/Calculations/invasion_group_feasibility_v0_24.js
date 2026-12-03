const fs=require('fs'),path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const calc=function(ex,cargo,source,prices,w){
const med=a=>{a=[...a].sort((a,b)=>a-b);return(a[(a.length-1)>>1]+a[a.length>>1])/2};
const avg=a=>a.reduce((s,x)=>s+x,0)/a.length;
const runs=prices.campaign.filter(r=>["holdout","independent"].includes(r.name)&&r.cleared===46);
const lib=[];
for(let s=1;s<=10;s++){let rows=s===1?prices.results.filter(r=>r.level===1&&["holdout","independent"].includes(r.name)).map(r=>({sales:r.allSales,cash:r.cash,paid:r.paid,cost:r.costs+r.loss,seconds:r.seconds})):runs.map(r=>{let l=r.sectorLedgers.find(l=>l.level===s);return {sales:l.sales,cash:l.cash,paid:l.paid,cost:l.fuelRepair+l.loss,seconds:l.seconds}});
lib.push([0,.25].map(b=>med(rows.map(r=>((r.sales+r.paid*w.ordinaryRewardPerPersonalKill[s-1])*(1+b)+r.cash-r.cost)/(r.seconds/60)))))}
const actorByRank=Array.from({length:10},(_,i)=>{let a=ex.actorRows.filter(r=>r.level===i+1);return {g:avg(a.map(x=>x.dropValue))*.2,raw:avg(a.map(x=>x.proposedCash))*.3,astr:avg(a.map(x=>x.astr))*.2}});
const rows=[];for(let s=1;s<=10;s++){let r=ex.rows[s-1],g=source.invasionGroups.find(g=>g.galaxyLevel===s&&g.ruleId==="enemy_group_spawn_ai_01");let ranks=g.entries.map(e=>({l:ex.actorRows.find(a=>a.id===e.actorId).level,min:e.minimum,max:e.maximum}));let candidates=[];
function walk(i,counts){if(i<ranks.length){for(let n=1;n<=ranks[i].max;n+=.5)walk(i+1,counts.concat(n));return}let total=counts.reduce((s,x)=>s+x,0),k=Math.max(1,Math.round(total*.3)),cost=Math.ceil(k*Math.max(r.soloCost,r.mixedCost)),gear=counts.reduce((x,n,i)=>x+n*actorByRank[ranks[i].l-1].g,0),cash=counts.reduce((x,n,i)=>x+n*actorByRank[ranks[i].l-1].raw,0),astr=counts.reduce((x,n,i)=>x+n*actorByRank[ranks[i].l-1].astr,0);
let reward=Math.max(Math.ceil(cost/k),Math.ceil(((r.recon??r.peace)*1.1*r.t+cost-gear-cash)/k)),net=(reward*k+gear+cash-cost)/r.t,vipNet=((reward*k+gear)*1.25+cash-cost)/r.t;
if(net<lib[s-1][0]&&vipNet<lib[s-1][1])candidates.push({counts,total,k,cost,reward,net,vipNet,astr,gear,cash});
}walk(0,[]);
candidates.sort((a,b)=>b.total-a.total||a.reward-b.reward||a.net-b.net);
rows.push({s,ranks,baseLib:lib[s-1][0],vipLib:lib[s-1][1],maxFeasible:candidates[0]??null,candidates});
}
let paths=[{last:0,counts:[],score:0}];for(let row of rows){let next=new Map;for(let p of paths)for(let c of row.candidates){if(c.total<p.last)continue;let v={last:c.total,counts:p.counts.concat(c),score:p.score+c.total};if(!next.has(v.last)||next.get(v.last).score<v.score)next.set(v.last,v)}paths=[...next.values()]}paths.sort((a,b)=>b.score-a.score);return {actorByRank,rows,bestMonotonic:paths[0]??null}};
const result=calc(read('defense_expectation_snapshot_v0_24.json'),read('defense_cargo_snapshot_v0_24.json'),read('loot_source_snapshot_v0_3.json'),read('retreat_sales_snapshot_v0_16.json'),read('liberation_wallet_snapshot_v0_16.json'));
fs.writeFileSync(path.join(__dirname,'invasion_group_feasibility_snapshot_v0_24.json'),JSON.stringify(result,null,2)+'\n');
