const fs=require('fs'),path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const calc=function(ex,source,prices,w){
const med=a=>{a=[...a].sort((a,b)=>a-b);return(a[(a.length-1)>>1]+a[a.length>>1])/2};
const avg=a=>a.reduce((s,x)=>s+x,0)/a.length;
const runs=prices.campaign.filter(r=>["holdout","independent"].includes(r.name)&&r.cleared===46);
const cases=[{vip:0,mission:0},{vip:0,mission:.1},{vip:.25,mission:0},{vip:.25,mission:.1}];
const lib=[];for(let s=1;s<=10;s++){let rows=s===1?prices.results.filter(r=>r.level===1&&["holdout","independent"].includes(r.name)).map(r=>({sales:r.allSales,cash:r.cash,paid:r.paid,cost:r.costs+r.loss,seconds:r.seconds})):runs.map(r=>{let l=r.sectorLedgers.find(l=>l.level===s);return {sales:l.sales,cash:l.cash,paid:l.paid,cost:l.fuelRepair+l.loss,seconds:l.seconds}});
lib.push(cases.map(({vip,mission})=>med(rows.map(r=>((r.sales+r.paid*w.ordinaryRewardPerPersonalKill[s-1]*(1+mission))*(1+vip)+r.cash-r.cost)/(r.seconds/60)))))}
const actorByRank=Array.from({length:10},(_,i)=>{let a=ex.actorRows.filter(r=>r.level===i+1);return {g:avg(a.map(x=>x.dropValue))*.2,raw:avg(a.map(x=>x.proposedCash))*.3,astr:avg(a.map(x=>x.astr))*.2}});
const rows=[];for(let s=1;s<=10;s++){let r=ex.rows[s-1],g=source.invasionGroups.find(g=>g.galaxyLevel===s&&g.ruleId==="enemy_group_spawn_ai_01");let ranks=g.entries.map(e=>({l:ex.actorRows.find(a=>a.id===e.actorId).level,min:e.minimum,max:e.maximum}));let old=ranks.map(x=>(x.min+x.max)/2);let candidates=[];
function walk(i,counts){if(i<ranks.length){for(let n=1;n<=(ranks[i].min+ranks[i].max)/2;n+=.5)walk(i+1,counts.concat(n));return}if(s<=2&&counts.some((n,i)=>n!==old[i]))return;
let total=counts.reduce((s,x)=>s+x,0),k=Math.max(1,Math.round(total*.3)),cost=Math.ceil(k*Math.max(r.soloCost,r.mixedCost)),gear=counts.reduce((x,n,i)=>x+n*actorByRank[ranks[i].l-1].g,0),cash=counts.reduce((x,n,i)=>x+n*actorByRank[ranks[i].l-1].raw,0),astr=counts.reduce((x,n,i)=>x+n*actorByRank[ranks[i].l-1].astr,0);
let reward=Math.max(Math.ceil(cost/k),Math.ceil(((r.recon??r.peace)*1.1*r.t+cost-gear-cash)/k));
let nets=cases.map(({vip,mission})=>((reward*k*(1+mission)+gear)*(1+vip)+cash-cost)/r.t);
if(nets.every((n,i)=>n*1.1<=lib[s-1][i]))candidates.push({counts,total,k,cost,reward,nets,astr,gear,cash});
}walk(0,[]);
rows.push({s,ranks,old,lib:lib[s-1],candidates});
}
let paths=[{last:0,counts:[],score:0,rankScore:0}];for(let row of rows){let next=new Map;for(let p of paths)for(let c of row.candidates){if(c.total<p.last)continue;let v={last:c.total,counts:p.counts.concat(c),score:p.score+c.total,rankScore:p.rankScore+c.counts.reduce((sum,n,i)=>sum+n*row.ranks[i].l,0)};if(!next.has(v.last)||next.get(v.last).score<v.score||(next.get(v.last).score===v.score&&next.get(v.last).rankScore<v.rankScore))next.set(v.last,v)}paths=[...next.values()]}paths.sort((a,b)=>b.score-a.score||b.rankScore-a.rankScore);return {cases,rows,best:paths[0]??null}};
const result=calc(read('defense_expectation_snapshot_v0_24.json'),read('loot_source_snapshot_v0_3.json'),read('retreat_sales_snapshot_v0_16.json'),read('liberation_wallet_snapshot_v0_16.json'));
fs.writeFileSync(path.join(__dirname,'invasion_group_margin_snapshot_v0_24.json'),JSON.stringify(result,null,2)+'\n');
