const fs=require('fs'),path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const d=read('retreat_sales_snapshot_v0_16.json'),w=read('liberation_wallet_snapshot_v0_16.json'),{nodes}=read('research_nodes_snapshot_v0_21.json');
const runs=d.campaign.filter(r=>['holdout','independent'].includes(r.name)&&r.cleared===46);
const {worlds,defense,recap}=read('campaign_war_inputs_v0_25.json');

const {profiles}=read('recapture_population_inputs_v0_29.json');
const graph=read('route_graph_source_snapshot_v0_31.json');
const meanYield=(p,key)=>p.yields.reduce((a,x)=>a+x[key],0)/p.yields.length;
function minPop(entries){return entries.map(e=>e.min)}
function ordinary(entries,interval,ageSec){
 let dist=new Map([[minPop(entries).join(","),1]]);
 for(let k=0;k<Math.floor(ageSec/interval);k++){let next=new Map;for(let [key,p] of dist){let n=key.split(",").map(Number),elig=entries.map((e,i)=>n[i]<e.max?e.w:0),sum=elig.reduce((a,b)=>a+b,0);if(!sum){next.set(key,(next.get(key)||0)+p);continue;}for(let i=0;i<n.length;i++){if(!elig[i])continue;let v=n.slice();v[i]++;let k=v.join(",");next.set(k,(next.get(k)||0)+p*elig[i]/sum)}}dist=next;}
 return dist;
}
function choose(n,k){let r=1;for(let i=1;i<=k;i++)r=r*(n-i+1)/i;return r;}
function survivors(entries,q,retained){
 if(!retained)return new Map([[entries.map(()=>0).join(","),1]]);
 let d=new Map([["",1]]);for(let e of entries){let nmap=new Map;for(let n=e.min;n<=e.max;n++)for(let k=0;k<=n;k++){let p=choose(n,k)*q**k*(1-q)**(n-k)/(e.max-e.min+1);for(let [key,v] of d){let k2=key?key+","+k:String(k);nmap.set(k2,(nmap.get(k2)||0)+p*v)}}d=nmap;}
 let result=new Map([...d].filter(([k,p])=>k.split(",").some(Number)));let sum=[...result.values()].reduce((a,b)=>a+b,0);for(let [k,p] of result)result.set(k,p/sum);return result;
}
function distribution(profile,mode,ageMin,q,retained){
 let config=profile[mode],a=ordinary(config.entries,config.interval,ageMin*60),b=survivors(profile.attack,q,retained),tot=new Map,meanOrd=Array(10).fill(0),meanSurv=Array(10).fill(0),combined=Array(10).fill(0);
 for(let [k,v] of a)k.split(",").forEach((n,i)=>meanOrd[config.entries[i].rank-1]+=+n*v);
 for(let [k,v] of b)k.split(",").forEach((n,i)=>meanSurv[profile.attack[i].rank-1]+=+n*v);
 for(let [ka,pa] of a)for(let [kb,pb] of b){let total=ka.split(",").map(Number).reduce((a,b)=>a+b,0)+kb.split(",").map(Number).reduce((a,b)=>a+b,0);tot.set(total,(tot.get(total)||0)+pa*pb)}
 let sum=[...tot.values()].reduce((a,b)=>a+b,0);if(Math.abs(sum-1)>1e-10)throw Error("probability mass "+sum);for(let i=0;i<10;i++)combined[i]=meanOrd[i]+meanSurv[i];
 let sorted=[...tot].sort((a,b)=>a[0]-b[0]);function quantile(q){let s=0;for(let [n,p] of sorted){s+=p;if(s+1e-10>=q)return n}return sorted.at(-1)[0]}
 let mean=combined.reduce((a,b)=>a+b,0);
 return {ordinary:meanOrd.reduce((a,b)=>a+b,0),survivors:meanSurv.reduce((a,b)=>a+b,0),mean,p10:quantile(.1),p50:quantile(.5),p90:quantile(.9),max:sorted.at(-1)[0],byRank:combined,dist:sorted};
}
function economics(profiles,p,result){
 let gear=0,astr=0,cash=0;for(let i=0;i<10;i++){gear+=result.byRank[i]*meanYield(profiles[i],"gear")*.5;astr+=result.byRank[i]*meanYield(profiles[i],"astr")*.3;cash+=result.byRank[i]*meanYield(profiles[i],"cash")*.3}
 return {gearBeforeCargo:gear,astrBeforeCargo:astr,rawCreditsCandidateBeforeCargo:cash,expectedPersonalKillsIf30Percent:result.mean*.3};
}

const populationCache=new Map();
function dynamicRecapture(level,attackLevel,age,opt,profiles,recap){
 const p=profiles[level-1],cfg=p[opt.mode],steps=Math.min(cfg.entries.reduce((a,e)=>a+e.max-e.min,0),Math.max(0,Math.floor(age*60/cfg.interval+1e-8)));
 let key=[level,attackLevel,steps,opt.mode,opt.survivors,opt.q].join("|"),r=populationCache.get(key);
 if(r)return r;
 let pop=distribution({...p,attack:profiles[attackLevel-1].attack},opt.mode,(steps+.0001)*cfg.interval/60,opt.q,opt.survivors);
 let byRank=Array(10).fill(0);for(let e of p.candidate.entries)byRank[e.rank-1]+=e.max;
 let base=recap[level-1],n=byRank.reduce((a,b)=>a+b,0),countScale=pop.mean/n;
 const weightedRatio=k=>{let v=byRank.reduce((a,x,i)=>a+x*meanYield(profiles[i],k),0);let q=pop.byRank.reduce((a,x,i)=>a+x*meanYield(profiles[i],k),0);return v?q/v:countScale};
 r={t:Math.max(.5,base.t*countScale),cost:Math.max(1,Math.round(base.cost*countScale)),gear:Math.round(base.gear*weightedRatio("gear")),cash:Math.round(base.cash*weightedRatio("cash")),reward:Math.round(base.reward*countScale),astr:Math.round(base.astr*weightedRatio("astr")),count:pop.mean,countScale};populationCache.set(key,r);return r;
}
const tankMin=[38,52,66,80,94,108,122,136,150,152],tankMax=[39,53,67,81,95,109,123,137,151,154];
function treePaths(graph,level){
 const ids=graph.worlds.filter(x=>x.sector<=level).map(x=>x.id),set=new Set(ids),adj=new Map(ids.map(x=>[x,[]]));
 for(let e of graph.edges.filter(x=>set.has(x.from)&&set.has(x.to))){adj.get(e.from).push({to:e.to,fuel:e.candidateFuel,id:e.id});adj.get(e.to).push({to:e.from,fuel:e.candidateFuel,id:e.id});}
 const result=new Map();for(let start of ids){let found=new Map([[start,[]]]),queue=[start];for(let n of queue)for(let e of adj.get(n)){if(found.has(e.to))continue;found.set(e.to,[...found.get(n),e]);queue.push(e.to)}if(found.size!==ids.length)throw Error('Disconnected');for(let [to,edges] of found)result.set(start+'|'+to,edges)}
 return result;
}

const routeCache=new Map();
function pathOf(graph,level,from,to){let p=routeCache.get(level);if(!p){p=treePaths(graph,level);routeCache.set(level,p);}return p.get(from+'|'+to);}
function safeJourney(edges,capacity,unsafe){
 if(!edges.length)return {hops:0,fuel:0,stops:0,travelMin:0,returnReserve:0,lastHop:0};
 let tail=0;for(let i=edges.length-1;i>=0;i--){tail+=edges[i].fuel;if(i===0||!unsafe.has(edges[i-1].to))break;}
 let fuel=capacity,stops=0,sum=0;
 for(let i=0;i<edges.length;i++){
   let needed=0;for(let end=i;end<edges.length;end++){needed+=edges[end].fuel;if(end===edges.length-1){needed+=tail;break;}if(!unsafe.has(edges[end].to))break;}
   if(needed>capacity)return null;
   if(fuel<needed){if(i>0&&unsafe.has(edges[i-1].to))return null;fuel=capacity;stops++;}
   fuel-=edges[i].fuel;sum+=edges[i].fuel;if(fuel<0)throw Error('negative fuel');
 }
 if(fuel<tail)throw Error('retreat reserve');
 return {hops:edges.length,fuel:sum,stops,travelMin:(15*edges.length+35*stops)/60,returnReserve:tail,lastHop:edges.at(-1).fuel};
}
function logistics(graph,unlocked,kitLevel,from,to,systems,opt){
 let p=pathOf(graph,unlocked,from,to);if(!p)return null;
 let unsafe=new Set(systems.filter(s=>!s.ally||s.status!=='peace').map(s=>s.id));unsafe.add(to);
 let j=safeJourney(p,tankMax[kitLevel-1],unsafe);if(!j)return null;
 return {...j,travel:Math.max(.25,j.travelMin+j.hops*opt.localSeconds/60),cost:3*Math.max(0,j.fuel-(opt.excludeApproach?j.lastHop:0))};
}

const bootDrops=[[[1,2,0.31],[2,4,0.41],[3,6,0.51],[4,8,0.61],[5,10,0.71]],[[2,3,0.32],[4,6,0.42],[6,9,0.52],[8,12,0.62],[10,15,0.72]]];
function sampleBootAstr(level,pickup,rng){
 let total=0,n1=level===1?2+Math.floor(rng()*2):1+Math.floor(rng()*2),n2=level===2?2+Math.floor(rng()*2):0;
 for(let [rank,n] of [[1,n1],[2,n2]])for(let i=0;i<n;i++)for(let [lo,hi,p] of bootDrops[rank-1])if(rng()<p*pickup)total+=lo+Math.floor(rng()*(hi-lo+1));
 return total;
}
const simulate=function(run,nodes,w,opt,worlds,defense,recap,profiles,graph){
 const {days,daily,cap,share,vip,aph,reserve}=opt, rateBonus=vip?opt.bonus:0;
 const levels=Object.fromEntries(nodes.map(n=>[n.id,n.start]));
 let C=2000,A=opt.startAstr,active=0,earnC=0,earnA=0,carryC=0,carryA=0,externalMinutes=0,combatMinutes=0,completed=0,science=0,jobs=[],sector=1,unlocked=2,phase=opt.startAstr>=opt.bootTarget?"build":"bootstrap",pending=null,buildingIndex=0,winDay=null,winResearch=null,winActive=null,portfolioDay=null,firstResearch=null,marketDates={},entryDates={},firstBlock=null,deferred=[],expenses={kits:0,maps:0,station:0,research:0,recovery:0},astExpenses={maps:0,station:0,research:0,recovery:0},fightNet=0,fightAstr=0,eligible=0,bonusTotal=0,paidMission=0,clear=0,waiting={},time=0,at368=null,at368Day=null;
 let bootJob=null,bootDay=opt.startAstr>=opt.bootTarget?0:null,bootActive=bootDay===0?0:null,bootAttempts=0,bootGroups=0,bootCost=0,bootAstr=0,bootBattleMinutes=0,bootSeed=(Math.imul(run.seed,2246822519)+opt.seed+57241)>>>0; const bootRng=()=>{bootSeed=(Math.imul(bootSeed,1664525)+1013904223)>>>0;return bootSeed/4294967296}; let playerPos='s01_system_solaria_02',routeFuel=0,routeHops=0,routeStops=0,routeCost=0,routeBlocked=0,routeChecks=0,winRouteFuel=null,winRouteHops=null,winRouteStops=null,winRouteCost=null; let responseMinutes=0,combatWarMinutes=0,cancelledResponses=0,lateArrivals=0,unaffordableArrivals=0,recapturePopulationTotal=0,recapturePopulationN=0,recaptureSpend=0,recaptureAgeSum=0,winCaptures=null,winAttacks=null,winResponseMinutes=null,winSaleMinutes=null,winCombatWarMinutes=null,winExternalMinutes=null,winRecaptureSpend=null; let deferredGear=0,soldLater=0,saleMinutes=0,warSale=null,winUnsold=null,missionCount=0,tradeCount=0,peaceBonus=0,peaceWork=Array(10).fill(0),peaceCycles=Array(10).fill(0); let cycles=[1.25,1.5,2+1/3,2+5/6,3+11/12,4.75,6+1/12,6+1/12,6.7916666667,6+1/12],gross=[341,468,1220,1618,2685,3580,4891,5303,6289,6025]; let systems=worlds.map(x=>({...x,ally:x.sector===1,status:'peace',level:0,destroyed:false,restoreAt:null})),warJob=null,nextAttempt=3,seed=(Math.imul(run.seed,2654435761)+opt.seed)>>>0,kitLevel=1,initialDay=null,initialResearch=null,attacks=0,attempts=0,npcDefense=0,captures=0,defended=0,recleared=0,warMinutes=0,warNet=0,warAstr=0,restored=0,warAtWin=null,coverageWin=null;
 const rng=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296};
 const target=(s,t)=>systems.find(x=>x.sector===s&&x.type===t);
 function buildStation(s,x){let st=target(s,x.t);if(!st||st.level!==x.l-1||st.destroyed||!st.ally||st.status==='attack')throw Error('invalid build');pay(x.c,x.a,'station');st.level=x.l;if(x.t==='science')science++}
 function capture(st){st.status='captured';st.ally=false;st.capturedAt=active;captures++;if(st.level>0&&!st.destroyed){st.destroyed=true;if(st.type==='science')science-=st.level;}st.restoreAt=null;}
 function settleWar(){
  for(let st of systems.filter(x=>x.status==='attack'&&x.until<=active+1e-8)){if(rng()<opt.captureProb){if(playerPos===st.id&&!pending&&warJob?.stage!=='travel'){st.until=active+opt.grace;}else capture(st);}else{st.status='peace';npcDefense++}}
  while(active>=nextAttempt-1e-8){nextAttempt+=3;if(phase==="bootstrap"){bootAttempts++;if(!bootJob&&bootRng()<opt.bootP&&C>=opt.bootCost){C-=opt.bootCost;fightNet-=opt.bootCost;bootCost+=opt.bootCost;bootJob={left:opt.bootMinutes,astr:sampleBootAstr(2,opt.bootPickup,bootRng)};}continue;}if(kitLevel<2||winDay!==null)continue;attempts++;if(systems.filter(s=>s.status==='attack'||s.status==='defending').length>=2||rng()>=opt.pStart)continue;let cand=systems.filter(s=>s.ally&&s.status==='peace'&&s.restoreAt===null);if(!cand.length)continue;let st=cand[Math.floor(rng()*cand.length)];st.status='attack';st.until=active+opt.grace;st.invaderLevel=unlocked;attacks++}
 }
 function recovery(t){for(let st of systems.filter(x=>x.ally&&x.status==='peace'&&x.destroyed&&x.restoreAt===null)){let v={medical:[900,6],military:[700,4],ranger:[600,3],science:[800,5],trade:[500,2]}[st.type];if(!v)throw Error('recovery type');let [c,a]=v.map(x=>x*st.level);if(!afford(c,a))continue;pay(c,a,'recovery');st.restoreAt=t+opt.recoveryHours*60;}}
 function restore(t){for(let st of systems.filter(x=>x.restoreAt!==null&&x.restoreAt<=t+1e-8)){st.restoreAt=null;st.destroyed=false;if(st.type==='science')science+=st.level;restored++}}

 function profileFor(st,at){return st.status==="captured"?dynamicRecapture(unlocked,st.invaderLevel||unlocked,Math.max(0,at-(st.capturedAt??at)),opt,profiles,recap):defense[(st.invaderLevel||unlocked)-1];}

 function startWar(){
  if(warJob||pending||kitLevel<2||winDay!==null)return false;
  let candidates=[];
  for(let st of systems.filter(x=>x.status==='attack'||x.status==='captured')){
   routeChecks++;let j=logistics(graph,unlocked,kitLevel,playerPos,st.id,systems,opt);if(!j){routeBlocked++;continue;}
   let at=active+j.travel,r=profileFor(st,at),reserve=r.cost;
   if(st.status==='attack'&&at>=st.until){reserve=Math.max(reserve,dynamicRecapture(unlocked,st.invaderLevel||unlocked,Math.max(0,at-st.until),opt,profiles,recap).cost);}
   if(!afford(j.cost+reserve,0))continue;
   candidates.push({st,j,reserve,priority:st.status==='attack'?0:1});
  }
  candidates.sort((a,b)=>a.priority-b.priority||a.j.travel-b.j.travel||a.st.id.localeCompare(b.st.id));
  if(!candidates.length)return false;
  let {st,j,reserve}=candidates[0];C-=j.cost;fightNet-=j.cost;warNet-=j.cost;
  routeFuel+=j.fuel;routeHops+=j.hops;routeStops+=j.stops;routeCost+=j.cost;
  warJob={st,stage:"travel",left:j.travel,reserve,origin:playerPos,departedDuringAttack:st.status==="attack"};return true
 }
 function arriveWar(){
  let j=warJob,st=j.st;playerPos=st.id;if(st.status==="peace"){cancelledResponses++;warJob=null;return;}
  if(st.status!=="attack"&&st.status!=="captured")throw Error("arrival state "+st.status);
  let isRec=st.status==="captured",r=profileFor(st,active);
  if(isRec&&j.departedDuringAttack)lateArrivals++;
  let cost=r.cost,nominalGear=r.gear,gear=Math.round(nominalGear*opt.realization),cash=r.cash,reward=Math.round(r.reward*(1+.01*levels[97])),astr=r.astr;
  if(C<cost){unaffordableArrivals++;playerPos=j.origin;warJob=null;return;}
  if(isRec){recapturePopulationTotal+=r.count;recapturePopulationN++;recaptureSpend+=cost;recaptureAgeSum+=active-(st.capturedAt??active);}
  C-=cost;fightNet-=cost;warNet-=cost;st.status=isRec?'reclearing':'defending';
  warJob={st,isRec,stage:"combat",left:r.t,saleGear:nominalGear-gear,gross:gear+cash+reward+Math.round(rateBonus*(gear+reward)),astr,eligible:gear+reward,bonus:Math.round(rateBonus*(gear+reward)),reward};
 }
 function finishWar(){let j=warJob;C+=j.gross;A+=j.astr;fightNet+=j.gross;fightAstr+=j.astr;warNet+=j.gross;warAstr+=j.astr;eligible+=j.eligible;bonusTotal+=j.bonus;paidMission+=j.reward;j.st.status='peace';j.st.ally=true;if(j.isRec)recleared++;else defended++;if(j.saleGear>0){if(warSale)throw Error('sale backlog');deferredGear+=j.saleGear;warSale={left:opt.saleTime,gear:j.saleGear};}warJob=null;}
 function checkWin(t){if(winDay===null&&initialDay!==null&&!systems.some(x=>x.status!=='peace')&&!warJob){winDay=t/1440;winResearch=completed;winActive=active/60;warAtWin=warMinutes/60;winUnsold=deferredGear;winRouteFuel=routeFuel;winRouteHops=routeHops;winRouteStops=routeStops;winRouteCost=routeCost;winCaptures=captures;winAttacks=attacks;winResponseMinutes=responseMinutes;winSaleMinutes=saleMinutes;winCombatWarMinutes=combatWarMinutes;winExternalMinutes=externalMinutes;winRecaptureSpend=recaptureSpend;coverageWin=(earnC+fightNet-32000)/1284620;}}
 const duration=(l)=>Math.max(1,Math.round(10*l**3*(1-.05*levels[63])));
 const stations=s=>{let arr=[];for(let t of ["science","military","ranger","trade","medical"]){let L=opt.profile==="priority"? (["science","military","ranger"].includes(t)?Math.min(s,cap):1):Math.min(s,cap);for(let l=1;l<=L;l++)arr.push({t,l,c:1000*l,a:5*l})}return arr};
 const afford=(c,a)=>C-(warJob?.stage==='travel'?warJob.reserve:0)>=c&&A>=a;
 const pay=(c,a,type)=>{if(!afford(c,a))throw Error("negative wallet");C-=c;A-=a;expenses[type]+=c;if(a)astExpenses[type]+=a};
 const capSlots=()=>Math.min(5,Math.max(1,Math.floor((levels[62]+1)/2)));
 const canStart=(n,l)=>l<=n.max&&!jobs.some(j=>j.id===n.id)&&n.steps[l-1].gate<=unlocked&&(n.id!==25||l<=unlocked)&&n.steps[l-1].deps.every(([id,l])=>levels[id]>=l);
 function required(){
  if(phase==="bootstrap")return [0,0];if(phase==="build"){let x=stations(sector)[buildingIndex];return x?[x.c,x.a]:[0,0]} if(phase==="deferred"){let x=deferred[0];return x?[x.c,x.a]:[0,0]}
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
  for(let k=0;k<200;k++){if(phase==="bootstrap")return "bootstrap";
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
 function activeWindow(start,end){let t=start;while(t<end-1e-8){settleWar();recovery(t);checkWin(t);fill(true,t);let kind=bootJob?"bootBattle":warSale?"sale":(warJob||startWar()?"war":act(t));if(kind!=="combat"&&kind!=="war"&&kind!=="finished"&&firstBlock===null)firstBlock=kind;
  let dt=Math.min(end-t,3,nextAttempt-active,bootJob?bootJob.left:Infinity,pending?pending.left:Infinity,warJob?warJob.left:Infinity,warSale?warSale.left:Infinity,...systems.filter(x=>x.status==="attack").map(x=>x.until-active));if(dt<1e-8)throw Error("zero step "+dt);
  advance(t,t+dt,true);t+=dt;active+=dt;
  if(kind==="bootBattle"){bootJob.left-=dt;bootBattleMinutes+=dt;if(bootJob.left<1e-8){A+=bootJob.astr;fightAstr+=bootJob.astr;bootAstr+=bootJob.astr;bootGroups++;bootJob=null;if(A>=opt.bootTarget){bootDay=t/1440;bootActive=active/60;phase="build"}}}else if(kind==="sale"){warSale.left-=dt;saleMinutes+=dt;if(warSale.left<1e-8){let g=warSale.gear,b=Math.round(g*rateBonus);C+=g+b;fightNet+=g+b;warNet+=g+b;eligible+=g;bonusTotal+=b;soldLater+=g;deferredGear-=g;warSale=null;}}else if(kind==="war"){let traveling=warJob.stage==="travel";warJob.left-=dt;warMinutes+=dt;if(traveling)responseMinutes+=dt;else combatWarMinutes+=dt;if(warJob.left<1e-8){if(traveling){settleWar();arriveWar()}else finishWar()}} else if(kind==="combat"){pending.left-=dt;combatMinutes+=dt;if(pending.left<1e-8){C+=pending.net;A+=pending.astr;fightNet+=pending.net;fightAstr+=pending.astr;eligible+=pending.eligible;bonusTotal+=pending.bonus;paidMission+=pending.reward;clear+=pending.count;pending=null;for(let st of systems.filter(x=>x.sector===sector)){st.ally=true;st.status="peace"} let last=graph.edges.slice(0,46).filter(e=>e.to.startsWith("s"+String(sector).padStart(2,"0")+"_")).at(-1);if(last)playerPos=last.to;if(sector===10){initialDay=t/1440;initialResearch=completed}phase="build";buildingIndex=0}}
  else if(kind!=="finished"||winDay===null){
   waiting[kind]=(waiting[kind]||0)+dt;
   // Conditional outside net earning: no VIP bonus on outside credits, no free time.
   let l=Math.min(10,Math.max(1,phase==="map"||phase==="kit"?sector-1:sector));peaceWork[l-1]+=dt*share;let c=0;while(peaceWork[l-1]+1e-8>=cycles[l-1]){peaceWork[l-1]-=cycles[l-1];let mission=peaceCycles[l-1]++%2===0;let net=Math.round(w.otherIncomeRates[l-1]*cycles[l-1]);let b=mission?Math.round(gross[l-1]*rateBonus):0;c+=net+b;peaceBonus+=b;if(mission)missionCount++;else tradeCount++;}carryA+=dt*aph/60;let a=Math.floor(carryA+1e-8);carryA-=a;C+=c;A+=a;earnC+=c;earnA+=a;externalMinutes+=dt;
  }checkWin(t);
 }}
 let prev=0;for(let day=0;day<days;day++){if(!daily&&day%6>=4)continue;for(let h of [0,6,12]){let start=day*1440+h*60,end=start+30;if(start>prev)advance(prev,Math.min(start,prev+720),false);activeWindow(start,end);prev=end;}}
 advance(prev,Math.min(days*1440,prev+720),false);
 if(C<0||A<0||Math.abs(C-(2000+earnC+fightNet-Object.values(expenses).reduce((a,b)=>a+b,0)))>1e-6||Math.abs(A-(opt.startAstr+earnA+fightAstr-Object.values(astExpenses).reduce((a,b)=>a+b,0)))>1e-6)throw Error("ledger mismatch");
 return {bootDay,bootActive,bootAttempts,bootGroups,bootCost,bootAstr,bootBattleMinutes,playerPos,routeFuel,routeHops,routeStops,routeCost,routeBlocked,routeChecks,winRouteFuel,winRouteHops,winRouteStops,winRouteCost,responseMinutes,combatWarMinutes,cancelledResponses,lateArrivals,unaffordableArrivals,recapturePopulationTotal,recapturePopulationN,recaptureSpend,recaptureAgeSum,winCaptures,winAttacks,winResponseMinutes,winSaleMinutes,winCombatWarMinutes,winExternalMinutes,winRecaptureSpend,deferredGear,soldLater,saleMinutes,winUnsold,missionCount,tradeCount,peaceBonus,initialDay,initialResearch,attacks,attempts,npcDefense,captures,defended,recleared,restored,warMinutes,warNet,warAstr,warAtWin,coverageWin,unresolved:systems.filter(x=>x.status!=="peace").length,deferredCount:deferred.length,seed:run.seed,split:run.name,opt,winDay,winResearch,winActive,portfolioDay,firstResearch,completed,at368,at368Day,market:levels[25],clear,sector,phase,C,A,science,expenses,astExpenses,earnC,earnA,fightNet,fightAstr,eligible,bonusTotal,paidMission,externalMinutes,combatMinutes,active:active/60,waiting,marketDates,entryDates,firstBlock};
};






const options={"days":150,"daily":false,"cap":5,"profile":"all","share":0.075,"vip":false,"aph":0,"reserve":0.1,"bonus":0.25,"researchC":0.12,"researchA":0.18,"startAstr":0,"pStart":0.05,"captureProb":0.5,"grace":6,"recoveryHours":12,"seed":88421,"realization":0,"saleTime":6,"mode":"candidate","survivors":true,"q":0.5,"excludeApproach":true,"bootTarget":9,"bootP":0.05,"bootCost":470,"bootMinutes":6,"bootPickup":0.2,"localSeconds":30};const scenarios=[{"id":"old_conditional_nine","startAstr":9},{"id":"zero_early_group_10pct","bootP":0.1},{"id":"zero_early_group_5pct"},{"id":"zero_early_group_2pct","bootP":0.02},{"id":"zero_pickup10pct","bootPickup":0.1},{"id":"zero_cost_double","bootCost":940,"bootMinutes":9},{"id":"zero_intensive","days":105,"daily":true}];
const med=a=>{a=a.filter(v=>v!==null&&v!==undefined&&Number.isFinite(v)).sort((a,b)=>a-b);return a.length?(a[(a.length-1)>>1]+a[a.length>>1])/2:null};
const summarize=(rr,cfg,vip)=>{let b=rr.filter(x=>x.bootDay!==null),win=rr.filter(x=>x.winDay!==null),m=k=>med(win.map(r=>r[k])),bm=k=>med(b.map(r=>r[k]));return {id:cfg.id,vip,n:rr.length,boot:b.length,bootDay:bm("bootDay"),bootActiveHours:bm("bootActive"),bootGroups:bm("bootGroups"),bootAttempts:bm("bootAttempts"),bootCost:bm("bootCost"),bootAstr:bm("bootAstr"),win:win.length,day:m("winDay"),active:m("winActive"),research:m("winResearch"),coverage:m("coverageWin"),coverageEnd:med(rr.map(r=>(r.earnC+r.fightNet-32000)/1284620)),unaffordable:rr.reduce((a,r)=>a+r.unaffordableArrivals,0),unresolved:med(rr.map(r=>r.unresolved))}};
let rows=[];
for(let cfg of scenarios)for(let vip of [false,true]){let o={...options,...cfg,vip};let rr=runs.map(r=>simulate(r,nodes,w,o,worlds,defense,recap,profiles,graph));rows.push(summarize(rr,cfg,vip))}
fs.writeFileSync(path.join(__dirname,'campaign_zero_astralite_summary_v0_33.json'),JSON.stringify({rows},null,2)+'\n');
