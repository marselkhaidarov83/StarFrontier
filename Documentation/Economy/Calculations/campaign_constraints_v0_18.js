// v0.18: static paired-cohort audit; no combat or Unity execution.
// Run from any cwd: node Documentation/Economy/Calculations/campaign_constraints_v0_18.js
const fs=require('fs'), path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const sum=(a,f)=>a.reduce((s,x)=>s+f(x),0);
const med=a=>{a=[...a].sort((a,b)=>a-b);return (a[(a.length-1)>>1]+a[a.length>>1])/2};
const data=read('liberation_interval_snapshot_v0_15.json').outcomes;
const retreat=read('retreat_sales_snapshot_v0_16.json');
const wallet=read('liberation_wallet_snapshot_v0_16.json');
const levels=Array.from({length:9},(_,i)=>i+2);
const policies=['solo','three-now','three-late'];
const fit=[0,1,2,3,4,5], audit=[41,42,43,44,45,46];
const describe=rows=>{
  let initial=sum(rows,r=>r.initial),personal=sum(rows,r=>r.personal),kills=sum(rows,r=>r.enemyKills);
  return {systems:rows.length,clear:rows.filter(r=>r.cleared).length,initial,
    respawn:sum(rows,r=>r.respawn),personal,kills,paid:sum(rows,r=>r.paid),
    seconds:sum(rows,r=>r.seconds),alliedDeaths:sum(rows,r=>r.alliedDeaths),
    personalInitial:personal/initial,personalAllKills:personal/kills};
};
const comparison=['solo-original-period',...policies].map(policy=>{
  let rows=data.filter(r=>r.level>1&&r.policy===policy);
  return {policy,all:describe(rows),successful:describe(rows.filter(r=>r.cleared)),
    levels:levels.map(level=>({level,...describe(rows.filter(r=>r.level===level))}))};
});
const tab=new Map();
for(const level of levels)for(const p of policies)for(const seed of [...fit,...audit]){
  let rows=data.filter(r=>r.level===level&&r.policy===p&&r.seed===seed).sort((a,b)=>a.site-b.site);
  let stop=rows.findIndex(r=>!r.cleared),prefix=stop<0?rows:rows.slice(0,stop+1);
  tab.set([level,p,seed].join('/'),{all:describe(rows),prefix:describe(prefix),complete:stop<0});
}
function score(vec,seeds){
  let k=0,personal=0,n=0,total=0,complete=0,pathN=0,pathSeconds=0,pathKills=0,pathPersonal=0,allyDeaths=0,initial=0;
  for(const seed of seeds){
    let active=true;
    for(let i=0;i<levels.length;i++){
      const x=tab.get([levels[i],vec[i],seed].join('/'));
      k+=x.all.kills;personal+=x.all.personal;initial+=x.all.initial;n+=x.all.clear;total+=x.all.systems;allyDeaths+=x.all.alliedDeaths;
      if(active){pathN+=x.prefix.clear;pathSeconds+=x.prefix.seconds;pathKills+=x.prefix.kills;pathPersonal+=x.prefix.personal;if(!x.complete)active=false;}
    }
    if(active)complete++;
  }
  return {complete,n,total,share:personal/k,shareInitial:personal/initial,allyDeaths,pathN,meanPathMinutes:pathSeconds/seeds.length/60,pathShare:pathPersonal/pathKills};
}
const all=[];
for(let i=0;i<3**9;i++){let t=i,v=[];for(let j=0;j<9;j++){v.push(policies[t%3]);t=Math.floor(t/3)}all.push({v,f:score(v,fit)})}
const cmp=(a,b)=>b.f.complete-a.f.complete||b.f.n-a.f.n||Math.abs(a.f.share-.3)-Math.abs(b.f.share-.3);
const within=all.filter(r=>r.f.share>=.25&&r.f.share<=.35).sort(cmp);
const best=all.sort(cmp)[0];
const nearest=[...all].sort((a,b)=>Math.abs(a.f.share-.3)-Math.abs(b.f.share-.3)||cmp(a,b))[0];
const withAudit=x=>({...x,audit:score(x.v,audit)});
const control=retreat.results.filter(r=>['holdout','independent'].includes(r.name));
if(control.some(r=>r.otherSales!==0||r.allSales!==r.enemyGear))throw Error('VIP sales classification has changed');
const runs=retreat.campaign.filter(r=>['holdout','independent'].includes(r.name)&&r.cleared===46);
const monetary=runs.map(r=>{
  const reward=sum(r.sectorLedgers,b=>b.paid*wallet.ordinaryRewardPerPersonalKill[b.level-1]);
  const eligible=r.sales+reward;
  return {eligible,net:eligible+r.cash-r.costs-r.loss,reward,sales:r.sales,cash:r.cash,costs:r.costs,loss:r.loss,seconds:r.seconds};
});
const stat=a=>({median:med(a),min:Math.min(...a),max:Math.max(...a)});
const vip={runs:monetary.length,stats:Object.fromEntries(Object.keys(monetary[0]).map(k=>[k,stat(monetary.map(r=>r[k]))])),
  targets:[945720,1085720,1235720,1385720,1785720].map(D=>({D,delta:.3*D,coefficient:stat(monetary.map(r=>.3*D/r.eligible))})),
  sensitivity:[.1,.2,.3,.4,.5].map(b=>({b,increment:med(monetary.map(r=>b*r.eligible)),net:med(monetary.map(r=>r.net+b*r.eligible))}))};
const out={version:'0.18',comparison,combinations:all.length,withinCount:within.length,bestWithin:withAudit(within[0]),bestUnconstrained:withAudit(best),closest:withAudit(nearest),
  constant:policies.map(p=>withAudit({v:Array(9).fill(p),f:score(Array(9).fill(p),fit)})),vip};
fs.writeFileSync(path.join(__dirname,'campaign_constraints_snapshot_v0_18.json'),JSON.stringify(out,null,2)+'\n');
