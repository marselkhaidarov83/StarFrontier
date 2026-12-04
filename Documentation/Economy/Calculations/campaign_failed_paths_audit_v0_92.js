// STAR FRONTIER v0.92: audit all primary campaigns and conditional same-site retry.
const fs=require('fs'),path=require('path');
const names=["retreat_sales_snapshot_v0_16.json","liberation_interval_snapshot_v0_15.json","liberation_wallet_snapshot_v0_16.json","route_graph_source_snapshot_v0_31.json"];
function calculate(inputs){
 const [a,b,w,g]=names.map(n=>inputs[n]), med=xs=>{let s=xs.slice().sort((x,y)=>x-y);return s.length?(s[Math.floor((s.length-1)/2)]+s[Math.floor(s.length/2)])/2:null;}, q90=xs=>{let s=xs.slice().sort((x,y)=>x-y);return s.length?s[Math.ceil(s.length*.9)-1]:null;};
 const fail=a.campaign.filter(x=>x.cleared<46);
 if(a.campaign.length!==132||fail.length!==49||g.edges.length<46)throw Error('cohort mismatch');
 const rows=fail.map(x=>{
  let l=x.sectorLedgers.find(l=>l.systems>l.cleared),site=x.cleared;
  if(!l||l.systems!==l.cleared+1||Number(g.edges[site].to.slice(1,3))!==l.level)throw Error('route or ledger mismatch');
  let same=b.outcomes.filter(r=>r.site===site&&r.level===l.level&&r.seed!==x.seed),stats={};
  for(let policy of ['solo','three-now','three-late']){
   let group=same.filter(r=>r.policy===policy),success=group.filter(r=>r.cleared),cost=r=>r.fuel+r.repair+r.loss;
   if(!success.length)throw Error('no conditional donor');
   stats[policy]={n:group.length,success:success.length,medianCost:med(success.map(cost)),p90Cost:q90(success.map(cost)),maxCost:Math.max(...success.map(cost)),medianSeconds:med(success.map(r=>r.seconds)),medianHistoricalNet:med(success.map(r=>r.loot+r.paid*w.ordinaryRewardPerPersonalKill[l.level-1]-cost(r)))};
  }
  return {seed:x.seed,split:x.name,site,system:g.edges[site].to,level:l.level,cleared:x.cleared,failedSectorNet:l.cash+l.sales+l.paid*w.ordinaryRewardPerPersonalKill[l.level-1]-l.fuelRepair-l.loss,failedSectorLoss:l.loss,failedSectorSeconds:l.seconds,stats};
 });
 const byLevel=Array.from({length:9},(_,i)=>{let level=i+2,attempt=a.campaign.filter(x=>x.sectorLedgers.find(l=>l.level===level).systems>0).length,r=rows.filter(x=>x.level===level);return {level,attempt,fail:r.length,negativeSectorNet:r.filter(x=>x.failedSectorNet<0).length,loss:r.filter(x=>x.failedSectorLoss>0).length,medianSectorNet:med(r.map(x=>x.failedSectorNet)),medianSeconds:med(r.map(x=>x.failedSectorSeconds))};});
 const bySite=[...new Set(rows.map(r=>r.site))].sort((a,b)=>a-b).map(site=>({site,system:g.edges[site].to,attempt:a.campaign.filter(x=>x.cleared>=site).length,fail:rows.filter(r=>r.site===site).length}));
 const retry=Object.fromEntries(['solo','three-now','three-late'].map(p=>[p,{medianOfSiteMedians:med(rows.map(r=>r.stats[p].medianCost)),medianOfSiteP90:med(rows.map(r=>r.stats[p].p90Cost)),maxObservedSuccessfulCost:Math.max(...rows.map(r=>r.stats[p].maxCost)),medianOfSiteSeconds:med(rows.map(r=>r.stats[p].medianSeconds)),medianOfSiteHistoricalNet:med(rows.map(r=>r.stats[p].medianHistoricalNet))}]));
 const historical=b.outcomes.filter(x=>x.level>1&&x.policy==='solo'&&!x.cleared).map(x=>({...x,remaining:x.initial+x.respawn-x.enemyKills}));
 return {version:'v0.92',campaigns:a.campaign.length,failed:fail.length,split:['fit','audit','holdout','independent'].map(s=>({split:s,total:a.campaign.filter(x=>x.name===s).length,failed:rows.filter(x=>x.split===s).length})),byLevel,bySite,retry,historical,rows,limitations:['Conditional successful fresh-target donors from 12 historical v0.15 seeds; matching site and excluding identical seed; no guarantees of available allies, actual recovery, preserved enemy HP or campaign victory.','Historical donor receipts before v0.16 repricing; cost is gross fuel+repair+loss, not peak cash or incremental reserve.','Sector net includes earlier successful systems in the failed sector, not just failed sortie.']};
}
module.exports={calculate};
if(require.main===module)fs.writeFileSync(path.join(__dirname,'campaign_failed_paths_audit_v0_92.json'),JSON.stringify(calculate(Object.fromEntries(names.map(n=>[n,JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'))]))),null,2)+'\n');
