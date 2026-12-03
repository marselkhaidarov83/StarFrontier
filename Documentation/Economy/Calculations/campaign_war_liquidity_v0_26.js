const fs=require('fs'),path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const d=read('retreat_sales_snapshot_v0_16.json'),w=read('liberation_wallet_snapshot_v0_16.json'),{nodes}=read('research_nodes_snapshot_v0_21.json');
const runs=d.campaign.filter(r=>['holdout','independent'].includes(r.name)&&r.cleared===46);
const {worlds,defense,recap}=read('campaign_war_inputs_v0_25.json');

const base=(()=>{const simulate=function(run,nodes,w,opt,worlds,defense,recap){
 const {days,daily,cap,share,vip,aph,reserve}=opt, rateBonus=vip?opt.bonus:0;
 const levels=Object.fromEntries(nodes.map(n=>[n.id,n.start]));
 let C=2000,A=opt.startAstr,active=0,earnC=0,earnA=0,carryC=0,carryA=0,externalMinutes=0,combatMinutes=0,completed=0,science=0,jobs=[],sector=1,unlocked=2,phase="build",pending=null,buildingIndex=0,winDay=null,winResearch=null,winActive=null,portfolioDay=null,firstResearch=null,marketDates={},entryDates={},firstBlock=null,deferred=[],expenses={kits:0,maps:0,station:0,research:0,recovery:0},astExpenses={maps:0,station:0,research:0,recovery:0},fightNet=0,fightAstr=0,eligible=0,bonusTotal=0,paidMission=0,clear=0,waiting={},time=0,at368=null,at368Day=null;
 let systems=worlds.map(x=>({...x,ally:x.sector===1,status:'peace',level:0,destroyed:false,restoreAt:null})),warJob=null,nextAttempt=3,seed=(Math.imul(run.seed,2654435761)+opt.seed)>>>0,kitLevel=1,initialDay=null,initialResearch=null,attacks=0,attempts=0,npcDefense=0,captures=0,defended=0,recleared=0,warMinutes=0,warNet=0,warAstr=0,restored=0,warAtWin=null,coverageWin=null;
 const rng=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296};
 const target=(s,t)=>systems.find(x=>x.sector===s&&x.type===t);
 function buildStation(s,x){let st=target(s,x.t);if(!st||st.level!==x.l-1||st.destroyed||!st.ally||st.status==='attack')throw Error('invalid build');pay(x.c,x.a,'station');st.level=x.l;if(x.t==='science')science++}
 function capture(st){st.status='captured';st.ally=false;captures++;if(st.level>0&&!st.destroyed){st.destroyed=true;if(st.type==='science')science-=st.level;}st.restoreAt=null;}
 function settleWar(){
  for(let st of systems.filter(x=>x.status==='attack'&&x.until<=active+1e-8)){if(rng()<opt.captureProb)capture(st);else{st.status='peace';npcDefense++}}
  while(active>=nextAttempt-1e-8){nextAttempt+=3;if(kitLevel<2||winDay!==null)continue;attempts++;if(systems.filter(s=>s.status==='attack'||s.status==='defending').length>=2||rng()>=opt.pStart)continue;let cand=systems.filter(s=>s.ally&&s.status==='peace'&&s.restoreAt===null);if(!cand.length)continue;let st=cand[Math.floor(rng()*cand.length)];st.status='attack';st.until=active+opt.grace;attacks++}
 }
 function recovery(t){for(let st of systems.filter(x=>x.ally&&x.status==='peace'&&x.destroyed&&x.restoreAt===null)){let v={medical:[900,6],military:[700,4],ranger:[600,3],science:[800,5],trade:[500,2]}[st.type];if(!v)throw Error('recovery type');let [c,a]=v.map(x=>x*st.level);if(!afford(c,a))continue;pay(c,a,'recovery');st.restoreAt=t+opt.recoveryHours*60;}}
 function restore(t){for(let st of systems.filter(x=>x.restoreAt!==null&&x.restoreAt<=t+1e-8)){st.restoreAt=null;st.destroyed=false;if(st.type==='science')science+=st.level;restored++}}
 function startWar(){
  if(warJob||pending||kitLevel<2||winDay!==null)return false;
  let st=systems.find(x=>x.status==='attack')||systems.find(x=>x.status==='captured');if(!st)return false;let isRec=st.status==='captured',r=(isRec?recap:defense)[unlocked-1],frac=isRec?opt.repeatReceipts:1;
  let cost=r.cost,gear=Math.round(r.gear*frac),cash=Math.round(r.cash*frac),reward=Math.round(r.reward*frac*(1+.01*levels[97])),astr=Math.round(r.astr*frac);
  if(!afford(cost,0))return false;
  C-=cost;fightNet-=cost;warNet-=cost;st.status=isRec?'reclearing':'defending';warJob={st,isRec,left:r.t,gross:gear+cash+reward+Math.round(rateBonus*(gear+reward)),astr,eligible:gear+reward,bonus:Math.round(rateBonus*(gear+reward)),reward};return true
 }
 function finishWar(){let j=warJob;C+=j.gross;A+=j.astr;fightNet+=j.gross;fightAstr+=j.astr;warNet+=j.gross;warAstr+=j.astr;eligible+=j.eligible;bonusTotal+=j.bonus;paidMission+=j.reward;j.st.status='peace';j.st.ally=true;if(j.isRec)recleared++;else defended++;warJob=null;}
 function checkWin(t){if(winDay===null&&initialDay!==null&&!systems.some(x=>x.status!=='peace')&&!warJob){winDay=t/1440;winResearch=completed;winActive=active/60;warAtWin=warMinutes/60;coverageWin=(earnC+fightNet-32000)/1284620;}}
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
 function advance(start,end,online){let t=start;while(t<end-1e-8){restore(t);fill(online,t);let dt=Math.min(end-t,...systems.filter(x=>x.restoreAt!==null).map(x=>x.restoreAt-t),...jobs.map(j=>science?j.left/science:Infinity));if(dt<1e-9)dt=Math.min(end-t,1e-6);for(let j of jobs)j.left-=science*dt;t+=dt;restore(t);let f=jobs.filter(j=>j.left<1e-7);jobs=jobs.filter(j=>j.left>=1e-7);for(let j of f){levels[j.id]=j.l;completed++;if(j.id===25)marketDates[j.l]=t/1440;if(completed===368){at368=[expenses.research,astExpenses.research];at368Day=t/1440}}}}
 function act(t){
  // Zero-time payment checkpoints. Actual construction, market shopping, travel omitted.
  for(let k=0;k<200;k++){
   if(phase==="build"){let x=stations(sector)[buildingIndex];if(x){let next=sector+1;let rc=next<=10?w.mapCredits[next-1]+w.equipment[next-1]+90*next:0;let ra=next<=10?w.mapAstralites[next-1]+Math.ceil(90*next/200):0;let mandatory=sector===1&&x.t==="science"&&x.l===1;let st=target(sector,x.t);let blocked=deferred.some(z=>z.s===sector&&z.t===x.t)||!st?.ally||st.destroyed||st.status==='attack';if(mandatory&&!afford(x.c,x.a))return "station";if(!mandatory&&(blocked||!afford(x.c+rc,x.a+ra)||sector===1)){deferred.push({...x,s:sector});buildingIndex++;continue}buildStation(sector,x);buildingIndex++;continue}
    if(sector===10){phase="deferred";continue}
    sector++;phase=sector===2?"kit":"map";continue;
   }
   if(phase==="map"){let [c,a]=required();if(!afford(c,a))return "map";pay(c,a,"maps");unlocked=sector;phase="kit";continue}
   if(phase==="kit"){if(levels[25]<sector)return "market";if(levels[93]<3)return "mission";let [c,a]=required();if(!afford(c,a))return "equipment";pay(c,a,"kits");kitLevel=sector;phase="fight";entryDates[sector]=t/1440;continue}
   if(phase==="fight"){let l=run.sectorLedgers.find(x=>x.level===sector),[c,a]=required();if(!afford(c,a))return "combatReserve";let reward=l.paid*w.ordinaryRewardPerPersonalKill[sector-1],bonus=Math.round(rateBonus*(l.sales+reward)),net=l.sales+l.cash+reward-l.fuelRepair-l.loss+bonus;pending={left:l.seconds/60,net,astr:l.resources,eligible:l.sales+reward,bonus,reward,count:l.cleared};phase="combat";return "combat"}
   if(phase==="combat")return "combat";
   if(phase==="deferred"){let x=deferred[0];if(!x){portfolioDay=t/1440;phase="finished";continue}let st=target(x.s,x.t);if(!afford(x.c,x.a)||!st.ally||st.destroyed||st.status==="attack")return "deferred";buildStation(x.s,x);deferred.shift();continue} if(phase==="finished")return "finished";
  }throw Error("checkpoint loop");
 }
 function activeWindow(start,end){let t=start;while(t<end-1e-8){settleWar();recovery(t);checkWin(t);fill(true,t);let kind=warJob||startWar()?"war":act(t);if(kind!=="combat"&&kind!=="war"&&kind!=="finished"&&firstBlock===null)firstBlock=kind;
  let dt=Math.min(end-t,3,nextAttempt-active,pending?pending.left:Infinity,warJob?warJob.left:Infinity,...systems.filter(x=>x.status==="attack").map(x=>x.until-active));if(dt<1e-8)throw Error("zero step "+dt);
  advance(t,t+dt,true);t+=dt;active+=dt;
  if(kind==="war"){warJob.left-=dt;warMinutes+=dt;if(warJob.left<1e-8)finishWar()} else if(kind==="combat"){pending.left-=dt;combatMinutes+=dt;if(pending.left<1e-8){C+=pending.net;A+=pending.astr;fightNet+=pending.net;fightAstr+=pending.astr;eligible+=pending.eligible;bonusTotal+=pending.bonus;paidMission+=pending.reward;clear+=pending.count;pending=null;for(let st of systems.filter(x=>x.sector===sector)){st.ally=true;st.status="peace"}if(sector===10){initialDay=t/1440;initialResearch=completed}phase="build";buildingIndex=0}}
  else if(kind!=="finished"){
   waiting[kind]=(waiting[kind]||0)+dt;
   // Conditional outside net earning: no VIP bonus on outside credits, no free time.
   let l=Math.min(10,Math.max(1,phase==="map"||phase==="kit"?sector-1:sector));carryC+=dt*w.otherIncomeRates[l-1]*share;carryA+=dt*aph/60;let c=Math.floor(carryC+1e-8),a=Math.floor(carryA+1e-8);carryC-=c;carryA-=a;C+=c;A+=a;earnC+=c;earnA+=a;externalMinutes+=dt;
  }checkWin(t);
 }}
 let prev=0;for(let day=0;day<days;day++){if(!daily&&day%6>=4)continue;for(let h of [0,6,12]){let start=day*1440+h*60,end=start+30;if(start>prev)advance(prev,Math.min(start,prev+720),false);activeWindow(start,end);prev=end;}}
 advance(prev,Math.min(days*1440,prev+720),false);
 if(C<0||A<0||Math.abs(C-(2000+earnC+fightNet-Object.values(expenses).reduce((a,b)=>a+b,0)))>1e-6||Math.abs(A-(opt.startAstr+earnA+fightAstr-Object.values(astExpenses).reduce((a,b)=>a+b,0)))>1e-6)throw Error("ledger mismatch");
 return {initialDay,initialResearch,attacks,attempts,npcDefense,captures,defended,recleared,restored,warMinutes,warNet,warAstr,warAtWin,coverageWin,unresolved:systems.filter(x=>x.status!=="peace").length,deferredCount:deferred.length,seed:run.seed,split:run.name,opt,winDay,winResearch,winActive,portfolioDay,firstResearch,completed,at368,at368Day,market:levels[25],clear,sector,phase,C,A,science,expenses,astExpenses,earnC,earnA,fightNet,fightAstr,eligible,bonusTotal,paidMission,externalMinutes,combatMinutes,active:active/60,waiting,marketDates,entryDates,firstBlock};
};

return simulate;})();
const simulate=function(run,nodes,w,opt,worlds,defense,recap){
 const {days,daily,cap,share,vip,aph,reserve}=opt, rateBonus=vip?opt.bonus:0;
 const levels=Object.fromEntries(nodes.map(n=>[n.id,n.start]));
 let C=2000,A=opt.startAstr,active=0,earnC=0,earnA=0,carryC=0,carryA=0,externalMinutes=0,combatMinutes=0,completed=0,science=0,jobs=[],sector=1,unlocked=2,phase="build",pending=null,buildingIndex=0,winDay=null,winResearch=null,winActive=null,portfolioDay=null,firstResearch=null,marketDates={},entryDates={},firstBlock=null,deferred=[],expenses={kits:0,maps:0,station:0,research:0,recovery:0},astExpenses={maps:0,station:0,research:0,recovery:0},fightNet=0,fightAstr=0,eligible=0,bonusTotal=0,paidMission=0,clear=0,waiting={},time=0,at368=null,at368Day=null;
 let deferredGear=0,missionCount=0,tradeCount=0,peaceBonus=0,peaceWork=Array(10).fill(0),peaceCycles=Array(10).fill(0); let cycles=[1.25,1.5,2+1/3,2+5/6,3+11/12,4.75,6+1/12,6+1/12,6.7916666667,6+1/12],gross=[341,468,1220,1618,2685,3580,4891,5303,6289,6025]; let systems=worlds.map(x=>({...x,ally:x.sector===1,status:'peace',level:0,destroyed:false,restoreAt:null})),warJob=null,nextAttempt=3,seed=(Math.imul(run.seed,2654435761)+opt.seed)>>>0,kitLevel=1,initialDay=null,initialResearch=null,attacks=0,attempts=0,npcDefense=0,captures=0,defended=0,recleared=0,warMinutes=0,warNet=0,warAstr=0,restored=0,warAtWin=null,coverageWin=null;
 const rng=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296};
 const target=(s,t)=>systems.find(x=>x.sector===s&&x.type===t);
 function buildStation(s,x){let st=target(s,x.t);if(!st||st.level!==x.l-1||st.destroyed||!st.ally||st.status==='attack')throw Error('invalid build');pay(x.c,x.a,'station');st.level=x.l;if(x.t==='science')science++}
 function capture(st){st.status='captured';st.ally=false;captures++;if(st.level>0&&!st.destroyed){st.destroyed=true;if(st.type==='science')science-=st.level;}st.restoreAt=null;}
 function settleWar(){
  for(let st of systems.filter(x=>x.status==='attack'&&x.until<=active+1e-8)){if(rng()<opt.captureProb)capture(st);else{st.status='peace';npcDefense++}}
  while(active>=nextAttempt-1e-8){nextAttempt+=3;if(kitLevel<2||winDay!==null)continue;attempts++;if(systems.filter(s=>s.status==='attack'||s.status==='defending').length>=2||rng()>=opt.pStart)continue;let cand=systems.filter(s=>s.ally&&s.status==='peace'&&s.restoreAt===null);if(!cand.length)continue;let st=cand[Math.floor(rng()*cand.length)];st.status='attack';st.until=active+opt.grace;attacks++}
 }
 function recovery(t){for(let st of systems.filter(x=>x.ally&&x.status==='peace'&&x.destroyed&&x.restoreAt===null)){let v={medical:[900,6],military:[700,4],ranger:[600,3],science:[800,5],trade:[500,2]}[st.type];if(!v)throw Error('recovery type');let [c,a]=v.map(x=>x*st.level);if(!afford(c,a))continue;pay(c,a,'recovery');st.restoreAt=t+opt.recoveryHours*60;}}
 function restore(t){for(let st of systems.filter(x=>x.restoreAt!==null&&x.restoreAt<=t+1e-8)){st.restoreAt=null;st.destroyed=false;if(st.type==='science')science+=st.level;restored++}}
 function startWar(){
  if(warJob||pending||kitLevel<2||winDay!==null)return false;
  let st=systems.find(x=>x.status==='attack')||systems.find(x=>x.status==='captured');if(!st)return false;let isRec=st.status==='captured',r=(isRec?recap:defense)[unlocked-1],frac=isRec?opt.repeatReceipts:1;
  let cost=r.cost,nominalGear=Math.round(r.gear*frac),gear=Math.round(nominalGear*opt.realization),cash=Math.round(r.cash*frac),reward=Math.round(r.reward*frac*(1+.01*levels[97])),astr=Math.round(r.astr*frac);
  if(!afford(cost,0))return false;
  C-=cost;fightNet-=cost;warNet-=cost;deferredGear+=nominalGear-gear;st.status=isRec?'reclearing':'defending';warJob={st,isRec,left:r.t+opt.travel,gross:gear+cash+reward+Math.round(rateBonus*(gear+reward)),astr,eligible:gear+reward,bonus:Math.round(rateBonus*(gear+reward)),reward};return true
 }
 function finishWar(){let j=warJob;C+=j.gross;A+=j.astr;fightNet+=j.gross;fightAstr+=j.astr;warNet+=j.gross;warAstr+=j.astr;eligible+=j.eligible;bonusTotal+=j.bonus;paidMission+=j.reward;j.st.status='peace';j.st.ally=true;if(j.isRec)recleared++;else defended++;warJob=null;}
 function checkWin(t){if(winDay===null&&initialDay!==null&&!systems.some(x=>x.status!=='peace')&&!warJob){winDay=t/1440;winResearch=completed;winActive=active/60;warAtWin=warMinutes/60;coverageWin=(earnC+fightNet-32000)/1284620;}}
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
 function advance(start,end,online){let t=start;while(t<end-1e-8){restore(t);fill(online,t);let dt=Math.min(end-t,...systems.filter(x=>x.restoreAt!==null).map(x=>x.restoreAt-t),...jobs.map(j=>science?j.left/science:Infinity));if(dt<1e-9)dt=Math.min(end-t,1e-6);for(let j of jobs)j.left-=science*dt;t+=dt;restore(t);let f=jobs.filter(j=>j.left<1e-7);jobs=jobs.filter(j=>j.left>=1e-7);for(let j of f){levels[j.id]=j.l;completed++;if(j.id===25)marketDates[j.l]=t/1440;if(completed===368){at368=[expenses.research,astExpenses.research];at368Day=t/1440}}}}
 function act(t){
  // Zero-time payment checkpoints. Actual construction, market shopping, travel omitted.
  for(let k=0;k<200;k++){
   if(phase==="build"){let x=stations(sector)[buildingIndex];if(x){let next=sector+1;let rc=next<=10?w.mapCredits[next-1]+w.equipment[next-1]+90*next:0;let ra=next<=10?w.mapAstralites[next-1]+Math.ceil(90*next/200):0;let mandatory=sector===1&&x.t==="science"&&x.l===1;let st=target(sector,x.t);let blocked=deferred.some(z=>z.s===sector&&z.t===x.t)||!st?.ally||st.destroyed||st.status==='attack';if(mandatory&&!afford(x.c,x.a))return "station";if(!mandatory&&(blocked||!afford(x.c+rc,x.a+ra)||sector===1)){deferred.push({...x,s:sector});buildingIndex++;continue}buildStation(sector,x);buildingIndex++;continue}
    if(sector===10){phase="deferred";continue}
    sector++;phase=sector===2?"kit":"map";continue;
   }
   if(phase==="map"){let previous=systems.filter(x=>x.sector===sector-1);if(previous.filter(x=>x.ally&&x.status==="peace").length<Math.ceil(.8*previous.length))return "security";let [c,a]=required();if(!afford(c,a))return "map";pay(c,a,"maps");unlocked=sector;phase="kit";continue}
   if(phase==="kit"){if(levels[25]<sector)return "market";if(levels[93]<3)return "mission";let [c,a]=required();if(!afford(c,a))return "equipment";pay(c,a,"kits");kitLevel=sector;phase="fight";entryDates[sector]=t/1440;continue}
   if(phase==="fight"){let l=run.sectorLedgers.find(x=>x.level===sector),[c,a]=required();if(!afford(c,a))return "combatReserve";let reward=l.paid*w.ordinaryRewardPerPersonalKill[sector-1],bonus=Math.round(rateBonus*(l.sales+reward)),net=l.sales+l.cash+reward-l.fuelRepair-l.loss+bonus;pending={left:l.seconds/60,net,astr:l.resources,eligible:l.sales+reward,bonus,reward,count:l.cleared};phase="combat";return "combat"}
   if(phase==="combat")return "combat";
   if(phase==="deferred"){let x=deferred[0];if(!x){portfolioDay=t/1440;phase="finished";continue}let st=target(x.s,x.t);if(!afford(x.c,x.a)||!st.ally||st.destroyed||st.status==="attack")return "deferred";buildStation(x.s,x);deferred.shift();continue} if(phase==="finished")return "finished";
  }throw Error("checkpoint loop");
 }
 function activeWindow(start,end){let t=start;while(t<end-1e-8){settleWar();recovery(t);checkWin(t);fill(true,t);let kind=warJob||startWar()?"war":act(t);if(kind!=="combat"&&kind!=="war"&&kind!=="finished"&&firstBlock===null)firstBlock=kind;
  let dt=Math.min(end-t,3,nextAttempt-active,pending?pending.left:Infinity,warJob?warJob.left:Infinity,...systems.filter(x=>x.status==="attack").map(x=>x.until-active));if(dt<1e-8)throw Error("zero step "+dt);
  advance(t,t+dt,true);t+=dt;active+=dt;
  if(kind==="war"){warJob.left-=dt;warMinutes+=dt;if(warJob.left<1e-8)finishWar()} else if(kind==="combat"){pending.left-=dt;combatMinutes+=dt;if(pending.left<1e-8){C+=pending.net;A+=pending.astr;fightNet+=pending.net;fightAstr+=pending.astr;eligible+=pending.eligible;bonusTotal+=pending.bonus;paidMission+=pending.reward;clear+=pending.count;pending=null;for(let st of systems.filter(x=>x.sector===sector)){st.ally=true;st.status="peace"}if(sector===10){initialDay=t/1440;initialResearch=completed}phase="build";buildingIndex=0}}
  else if(kind!=="finished"||winDay===null){
   waiting[kind]=(waiting[kind]||0)+dt;
   // Conditional outside net earning: no VIP bonus on outside credits, no free time.
   let l=Math.min(10,Math.max(1,phase==="map"||phase==="kit"?sector-1:sector));peaceWork[l-1]+=dt*share;let c=0;while(peaceWork[l-1]+1e-8>=cycles[l-1]){peaceWork[l-1]-=cycles[l-1];let mission=peaceCycles[l-1]++%2===0;let net=Math.round(w.otherIncomeRates[l-1]*cycles[l-1]);let b=mission?Math.round(gross[l-1]*rateBonus):0;c+=net+b;peaceBonus+=b;if(mission)missionCount++;else tradeCount++;}carryA+=dt*aph/60;let a=Math.floor(carryA+1e-8);carryA-=a;C+=c;A+=a;earnC+=c;earnA+=a;externalMinutes+=dt;
  }checkWin(t);
 }}
 let prev=0;for(let day=0;day<days;day++){if(!daily&&day%6>=4)continue;for(let h of [0,6,12]){let start=day*1440+h*60,end=start+30;if(start>prev)advance(prev,Math.min(start,prev+720),false);activeWindow(start,end);prev=end;}}
 advance(prev,Math.min(days*1440,prev+720),false);
 if(C<0||A<0||Math.abs(C-(2000+earnC+fightNet-Object.values(expenses).reduce((a,b)=>a+b,0)))>1e-6||Math.abs(A-(opt.startAstr+earnA+fightAstr-Object.values(astExpenses).reduce((a,b)=>a+b,0)))>1e-6)throw Error("ledger mismatch");
 return {deferredGear,missionCount,tradeCount,peaceBonus,initialDay,initialResearch,attacks,attempts,npcDefense,captures,defended,recleared,restored,warMinutes,warNet,warAstr,warAtWin,coverageWin,unresolved:systems.filter(x=>x.status!=="peace").length,deferredCount:deferred.length,seed:run.seed,split:run.name,opt,winDay,winResearch,winActive,portfolioDay,firstResearch,completed,at368,at368Day,market:levels[25],clear,sector,phase,C,A,science,expenses,astExpenses,earnC,earnA,fightNet,fightAstr,eligible,bonusTotal,paidMission,externalMinutes,combatMinutes,active:active/60,waiting,marketDates,entryDates,firstBlock};
};

const options={"days":150,"daily":false,"cap":5,"profile":"all","share":0.075,"vip":false,"aph":0,"reserve":0.1,"bonus":0.25,"researchC":0.12,"researchA":0.18,"startAstr":9,"pStart":0.05,"captureProb":0.5,"grace":6,"recoveryHours":12,"repeatReceipts":0.5,"seed":88421}; const scenarios=[{"id":"v25","legacy":true,"travel":0,"realization":1},{"id":"transactions","travel":0,"realization":1},{"id":"travel6","travel":6,"realization":1},{"id":"travel6_sale50","travel":6,"realization":0.5},{"id":"travel12_sale25","travel":12,"realization":0.25}]; const selected=runs.filter((r,i)=>i%3===0);
const med=a=>{a=a.filter(v=>v!==null&&v!==undefined).sort((a,b)=>a-b);return a.length?(a[(a.length-1)>>1]+a[a.length>>1])/2:null};
let rows=[];
for(let cfg of scenarios)for(let vip of [false,true]){let opt={...options,...cfg,vip};let rr=selected.map(r=>(cfg.legacy?base:simulate)(r,nodes,w,opt,worlds,defense,recap));let win=rr.filter(x=>x.winDay!==null);rows.push({id:cfg.id,vip,n:rr.length,win:win.length,day:med(win.map(r=>r.winDay)),active:med(win.map(r=>r.winActive)),research:med(win.map(r=>r.winResearch)),coverage:med(win.map(r=>r.coverageWin)),coverageEnd:med(rr.map(r=>(r.earnC+r.fightNet-32000)/1284620)),warHours:med(rr.map(r=>r.warMinutes/60)),attacks:med(rr.map(r=>r.attacks)),warNet:med(rr.map(r=>r.warNet)),restore:med(rr.map(r=>r.expenses.recovery)),unsold:med(rr.map(r=>r.deferredGear)),missions:med(rr.map(r=>r.missionCount)),trade:med(rr.map(r=>r.tradeCount)),peaceBonus:med(rr.map(r=>r.peaceBonus))})}
fs.writeFileSync(path.join(__dirname,'campaign_war_liquidity_summary_v0_26.json'),JSON.stringify({summary:rows},null,2)+'\n');
