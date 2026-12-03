const fs=require('fs'),path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const d=read('retreat_sales_snapshot_v0_16.json'),w=read('liberation_wallet_snapshot_v0_16.json'),{nodes}=read('research_nodes_snapshot_v0_21.json');
const runs=d.campaign.filter(r=>['holdout','independent'].includes(r.name)&&r.cleared===46);
const simulate=function(run,nodes,w,opt){
 const {days,daily,cap,share,vip,aph,reserve}=opt, rateBonus=vip?opt.bonus:0;
 const levels=Object.fromEntries(nodes.map(n=>[n.id,n.start]));
 let C=2000,A=opt.startAstr,active=0,earnC=0,earnA=0,carryC=0,carryA=0,externalMinutes=0,combatMinutes=0,completed=0,science=0,jobs=[],sector=1,unlocked=2,phase="build",pending=null,buildingIndex=0,winDay=null,winResearch=null,winActive=null,portfolioDay=null,firstResearch=null,marketDates={},entryDates={},firstBlock=null,deferred=[],expenses={kits:0,maps:0,station:0,research:0},astExpenses={maps:0,station:0,research:0},fightNet=0,fightAstr=0,eligible=0,bonusTotal=0,paidMission=0,clear=0,waiting={},time=0,at368=null,at368Day=null;
 const duration=(l)=>Math.max(1,Math.round(10*l**3*(1-.05*levels[63])));
 const stations=s=>{let arr=[];for(let t of ["science","military","ranger","trade","medical"]){let L=opt.profile==="priority"? (["science","military","ranger"].includes(t)?Math.min(s,cap):1):Math.min(s,cap);for(let l=1;l<=L;l++)arr.push({t,l,c:1000*l,a:5*l})}return arr};
 const afford=(c,a)=>C>=c&&A>=a;
 const pay=(c,a,type)=>{if(!afford(c,a))throw Error("negative wallet");C-=c;A-=a;expenses[type]+=c;if(a)astExpenses[type]+=a};
 const capSlots=()=>Math.min(5,Math.max(1,Math.floor((levels[62]+1)/2)));
 const canStart=(n,l)=>l<=n.max&&!jobs.some(j=>j.id===n.id)&&n.steps[l-1].gate<=unlocked&&(n.id!==25||l<=unlocked)&&n.steps[l-1].deps.every(([id,l])=>levels[id]>=l);
 function required(){
  if(phase==="build"){let x=stations(sector)[buildingIndex];return x?[x.c,x.a]:[0,0]} if(phase==="deferred"){let x=deferred[0];return x?[x.c,x.a]:[0,0]}
  if(phase==="map")return [w.mapCredits[sector-1],w.mapAstralites[sector-1]];
  if(phase==="kit")return [w.equipment[sector-1],0];
  if(phase==="fight"){let l=run.sectorLedgers.find(x=>x.level===sector),reward=l.paid*w.ordinaryRewardPerPersonalKill[sector-1];let net=l.sales+l.cash+reward-l.fuelRepair-l.loss+Math.round(rateBonus*(l.sales+reward));return [Math.max(0,Math.ceil(reserve*(l.fuelRepair+l.loss)),-net),0]}
  return [0,0];
 }
 function fill(online,t){
  if(!science||(!online&&!vip))return;
  while(jobs.length<capSlots()){
   let candidates=[];
   for(let n of nodes){let l=levels[n.id]+1;if(!canStart(n,l))continue;let c=90*l,a=Math.ceil(c/200),must=(n.id===25&&l<=unlocked)||(n.id===93&&l<=3);
    let [rc,ra]=required();
    // Optional research has a tested cumulative allocation ceiling, not a game rule.
    if(!must && (expenses.research+c>opt.researchC*(2000+earnC+Math.max(0,fightNet))||astExpenses.research+a>opt.researchA*(opt.startAstr+earnA+fightAstr)))continue;
    if(!afford(c+(must?0:rc),a+(must?0:ra)))continue;
    let pri=n.id===25?0:n.id===93&&l<=3?1:n.id===62&&l<=9?2:n.id===63?3:4;
    candidates.push({id:n.id,l,c,a,pri,d:duration(l)});
   }
   if(!candidates.length)break;candidates.sort((a,b)=>a.pri-b.pri||a.d-b.d||a.id-b.id);let j=candidates[0];pay(j.c,j.a,"research");jobs.push({...j,left:j.d});if(firstResearch===null)firstResearch=t/1440;
  }
 }
 function advance(start,end,online){let t=start;while(t<end-1e-8){fill(online,t);let dt=Math.min(end-t,...jobs.map(j=>science?j.left/science:Infinity));if(dt<1e-9)dt=Math.min(end-t,1e-6);for(let j of jobs)j.left-=science*dt;t+=dt;let f=jobs.filter(j=>j.left<1e-7);jobs=jobs.filter(j=>j.left>=1e-7);for(let j of f){levels[j.id]=j.l;completed++;if(j.id===25)marketDates[j.l]=t/1440;if(completed===368){at368=[expenses.research,astExpenses.research];at368Day=t/1440}}}}
 function act(t){
  // Zero-time payment checkpoints. Actual construction, market shopping, travel omitted.
  for(let k=0;k<200;k++){
   if(phase==="build"){let x=stations(sector)[buildingIndex];if(x){let next=sector+1;let rc=next<=10?w.mapCredits[next-1]+w.equipment[next-1]+90*next:0;let ra=next<=10?w.mapAstralites[next-1]+Math.ceil(90*next/200):0;let mandatory=sector===1&&x.t==="science"&&x.l===1;let blocked=deferred.some(z=>z.s===sector&&z.t===x.t);if(mandatory&&!afford(x.c,x.a))return "station";if(!mandatory&&(blocked||!afford(x.c+rc,x.a+ra)||sector===1)){deferred.push({...x,s:sector});buildingIndex++;continue}pay(x.c,x.a,"station");if(x.t==="science")science++;buildingIndex++;continue}
    if(sector===10){phase="deferred";continue}
    sector++;phase=sector===2?"kit":"map";continue;
   }
   if(phase==="map"){let [c,a]=required();if(!afford(c,a))return "map";pay(c,a,"maps");unlocked=sector;phase="kit";continue}
   if(phase==="kit"){if(levels[25]<sector)return "market";if(levels[93]<3)return "mission";let [c,a]=required();if(!afford(c,a))return "equipment";pay(c,a,"kits");phase="fight";entryDates[sector]=t/1440;continue}
   if(phase==="fight"){let l=run.sectorLedgers.find(x=>x.level===sector),[c,a]=required();if(!afford(c,a))return "combatReserve";let reward=l.paid*w.ordinaryRewardPerPersonalKill[sector-1],bonus=Math.round(rateBonus*(l.sales+reward)),net=l.sales+l.cash+reward-l.fuelRepair-l.loss+bonus;pending={left:l.seconds/60,net,astr:l.resources,eligible:l.sales+reward,bonus,reward,count:l.cleared};phase="combat";return "combat"}
   if(phase==="combat")return "combat";
   if(phase==="deferred"){let x=deferred[0];if(!x){portfolioDay=t/1440;phase="finished";continue}if(!afford(x.c,x.a))return "deferred";pay(x.c,x.a,"station");if(x.t==="science")science++;deferred.shift();continue} if(phase==="finished")return "finished";
  }throw Error("checkpoint loop");
 }
 function activeWindow(start,end){let t=start;while(t<end-1e-8){fill(true,t);let kind=act(t);if(kind!=="combat"&&kind!=="finished"&&firstBlock===null)firstBlock=kind;
  let dt=Math.min(end-t,5,pending?pending.left:Infinity);
  advance(t,t+dt,true);t+=dt;active+=dt;
  if(kind==="combat"){pending.left-=dt;combatMinutes+=dt;if(pending.left<1e-8){C+=pending.net;A+=pending.astr;fightNet+=pending.net;fightAstr+=pending.astr;eligible+=pending.eligible;bonusTotal+=pending.bonus;paidMission+=pending.reward;clear+=pending.count;pending=null;if(sector===10){winDay=t/1440;winResearch=completed;winActive=active/60}phase="build";buildingIndex=0}}
  else if(kind!=="finished"){
   waiting[kind]=(waiting[kind]||0)+dt;
   // Conditional outside net earning: no VIP bonus on outside credits, no free time.
   let l=Math.min(10,Math.max(1,phase==="map"||phase==="kit"?sector-1:sector));carryC+=dt*w.otherIncomeRates[l-1]*share;carryA+=dt*aph/60;let c=Math.floor(carryC+1e-8),a=Math.floor(carryA+1e-8);carryC-=c;carryA-=a;C+=c;A+=a;earnC+=c;earnA+=a;externalMinutes+=dt;
  }
 }}
 let prev=0;for(let day=0;day<days;day++){if(!daily&&day%6>=4)continue;for(let h of [0,6,12]){let start=day*1440+h*60,end=start+30;if(start>prev)advance(prev,Math.min(start,prev+720),false);activeWindow(start,end);prev=end;}}
 advance(prev,Math.min(days*1440,prev+720),false);
 if(C<0||A<0||Math.abs(C-(2000+earnC+fightNet-Object.values(expenses).reduce((a,b)=>a+b,0)))>1e-6||Math.abs(A-(opt.startAstr+earnA+fightAstr-Object.values(astExpenses).reduce((a,b)=>a+b,0)))>1e-6)throw Error("ledger mismatch");
 return {deferredCount:deferred.length,seed:run.seed,split:run.name,opt,winDay,winResearch,winActive,portfolioDay,firstResearch,completed,at368,at368Day,market:levels[25],clear,sector,phase,C,A,science,expenses,astExpenses,earnC,earnA,fightNet,fightAstr,eligible,bonusTotal,paidMission,externalMinutes,combatMinutes,active:active/60,waiting,marketDates,entryDates,firstBlock};
};
const opts=[];for(let startAstr of [0,9,29])for(let share of [.075,.115])for(let [days,daily] of [[150,false],[105,true]])for(let vip of [false,true])opts.push({days,daily,cap:5,profile:'all',share,vip,aph:0,reserve:.1,bonus:.25,researchC:.12,researchA:.18,startAstr});
const rows=[];for(let opt of opts)for(let run of runs)rows.push(simulate(run,nodes,w,opt));
const med=a=>{a=[...a].filter(v=>v!==null).sort((a,b)=>a-b);return a.length?(a[(a.length-1)>>1]+a[a.length>>1])/2:null};
const summarize=(rows,opts)=>opts.map(opt=>{let rr=rows.filter(r=>JSON.stringify(r.opt)===JSON.stringify(opt));let win=rr.filter(r=>r.winDay!==null);return {opt,n:rr.length,win:win.length,portfolio:rr.filter(r=>r.portfolioDay!==null).length,winDay:med(win.map(r=>r.winDay)),winResearch:med(win.map(r=>r.winResearch)),winActive:med(win.map(r=>r.winActive)),done:med(rr.map(r=>r.completed)),external:med(rr.map(r=>r.externalMinutes/60)),combat:med(rr.map(r=>r.combatMinutes/60)),credits:med(rr.map(r=>r.C)),astr:med(rr.map(r=>r.A)),earns:med(rr.map(r=>r.earnC)),stationPaid:med(rr.map(r=>r.expenses.station)),science:med(rr.map(r=>r.science)),deferred:med(rr.map(r=>r.deferredCount)),market10:rr.filter(r=>r.market===10).length,at368:rr.filter(r=>r.completed>=368).length,coverage:med(rr.map(r=>(r.earnC+r.fightNet-32000)/1284620))}});
fs.writeFileSync(path.join(__dirname,'campaign_bootstrap_snapshot_v0_24.json'),JSON.stringify({summary:summarize(rows,opts),rows},null,2)+'\n');
