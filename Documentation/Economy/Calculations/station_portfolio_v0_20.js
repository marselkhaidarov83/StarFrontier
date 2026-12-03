// v0.20: station portfolio, recovery stress and science allocation.
// Run with Node; no game code/assets changed. Inputs from earlier calculation snapshots.
const fs=require('fs'),path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const d=read('retreat_sales_snapshot_v0_16.json'),v=read('liberation_wallet_snapshot_v0_16.json');
const sum=(a,f=x=>x)=>a.reduce((s,x)=>s+f(x),0);
const med=a=>{a=[...a].sort((a,b)=>a-b);return(a[(a.length-1)>>1]+a[a.length>>1])/2};
const rates=v.ordinaryRewardPerPersonalKill;
const runs=d.campaign.filter(r=>['holdout','independent'].includes(r.name)&&r.cleared===46);
const net=l=>l.sales+l.cash+l.paid*rates[l.level-1]-l.fuelRepair-l.loss;
const outcomes=runs.map(r=>({net:sum(r.sectorLedgers,net),astralites:r.resources}));
const N=med(outcomes.map(r=>r.net)),A=med(outcomes.map(r=>r.astralites));
const levels=Array.from({length:10},(_,i)=>i+1);
const types=['medical','military','ranger_base','science','trade'];
// Current configs read on 9adc62b6dc2d4147aab1791cfe757b77731a1e2b.
const recovery=[[900,6,45],[700,4,35],[600,3,30],[800,5,40],[500,2,25]];
const profiles=[
 ['allL1',()=>1],['cap3',s=>Math.min(s,3)],['cap5',s=>Math.min(s,5)],['cap10',s=>s],
 ['priority5',(s,t)=>['military','ranger_base','science'].includes(t)?Math.min(s,5):1],
 ['priority10',(s,t)=>['military','ranger_base','science'].includes(t)?s:1]
].map(([name,f])=>{
 const cells=levels.flatMap(s=>types.map((t,i)=>({s,t,l:f(s,t),k:recovery[i]})));
 const development=sum(cells,c=>500*c.l*(c.l+1));
 const D=development+585220+100500;
 const once=[0,1,2].map(i=>sum(cells,c=>c.k[i]*c.l));
 const astr=development/200+162+694, astrRec=astr+once[1];
 const target=32000+.7*D,targetRec=32000+.7*(D+once[0]);
 return {name,cells,development,D,science:sum(cells.filter(c=>c.t==='science'),c=>c.l),
 military:sum(cells.filter(c=>c.t==='military'),c=>c.l),
 recoveryOnce:once,baseCoverage:(N-32000)/D,recoveryCoverage:(N-32000)/(D+once[0]),
 gap70:Math.max(0,target-N),gap70Recovery:Math.max(0,targetRec-N),
 astr,astrRec,astrBalance:A-astrRec,
 passes:{baseCredits:outcomes.filter(r=>r.net>=target).length,
 recoveryCredits:outcomes.filter(r=>r.net>=targetRec).length,
 baseAstr:outcomes.filter(r=>r.astralites>=astr).length,
 recoveryAstr:outcomes.filter(r=>r.astralites>=astrRec).length,
 jointRecovery:outcomes.filter(r=>r.net>=targetRec&&r.astralites>=astrRec).length}};
});
const sectors=levels.slice(1).map(s=>{
 const led=runs.map(r=>r.sectorLedgers.find(l=>l.level===s));
 const income=med(led.map(l=>net(l)/l.cleared)),astr=med(led.map(l=>l.resources/l.cleared));
 return {s,income,astr,minutes:med(led.map(l=>l.seconds/60/l.cleared)),worstRecovery:900*s,
 netAfter:income-900*s,requiredIncomeFraction:900*s/income,astrAfter:astr-6*s};
});
const science=levels.map(s=>{
 const budget=500*s*(s+1),allocation=Array(s).fill(0);let spent=0;
 while(true){let i=allocation.reduce((best,l,j)=>l<s&&(best<0||l<allocation[best])?j:best,-1);
 if(i<0||spent+1000*(allocation[i]+1)>budget)break;
 spent+=1000*(++allocation[i]);}
 return {s,budget,oneStationRate:s,distributedRate:sum(allocation),spent,allocation};
});
const selfRepair=levels.map(l=>({l,hp:350+50*l,nearTotalRepairTicks:types.map((t,i)=>Math.ceil((349+50*l)/([3,2,1,1,1][i]*l)))}));
const result={version:'0.20',runs:runs.length,N,A,profiles,sectors,science,selfRepair};
fs.writeFileSync(path.join(__dirname,'station_portfolio_snapshot_v0_20.json'),JSON.stringify(result,null,2)+'\n');
