const fs=require('fs'),path=require('path');
const names=["starter_threshold_budget_snapshot_v0_36.json","starter_allied_engagement_v0_44.json","starter_frontier_inputs_v0_34.json","death_loss_inputs_v0_8.json","post_death_repair_snapshot_v0_8.json","emergency_mobility_snapshot_v0_8.json"];
const inputs=Object.fromEntries(names.map(n=>[n,JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'))]));
const calculate=function calculate(files){
 const solo=files["starter_threshold_budget_snapshot_v0_36.json"].outcomes,all=files["starter_allied_engagement_v0_44.json"].outcomes,drops=files["starter_frontier_inputs_v0_34.json"].drops,loss=files["death_loss_inputs_v0_8.json"],repair=files["post_death_repair_snapshot_v0_8.json"].rows[0],delivery=files["emergency_mobility_snapshot_v0_8.json"].shortestDeliveryExample[0];
 const items=Object.entries(loss.rows[0]).filter(([k])=>k!=="level").map(([kind,cost])=>({kind,cost}));let n=items.length;
 const countDist=p=>[(1-p)**n,n*p*(1-p)**(n-1),1-(1-p)**n-n*p*(1-p)**(n-1)];
 let lo=0,hi=1;for(let i=0;i<60;i++){let p=(lo+hi)/2,d=countDist(p);if(d[1]+2*d[2]<Math.min(n*loss.targetLossFractionOfEligibleValue,loss.maximumExpectedInstalledLostCount))lo=p;else hi=p;}
 const lossP=countDist((lo+hi)/2),maxReplacement=items.map(x=>x.cost).sort((a,b)=>b-a).slice(0,2).reduce((a,b)=>a+b,0);
 const compositions=["min","two_weak","two_strong","max"],pools=Object.fromEntries(compositions.map(c=>[c,[solo.filter(x=>x.threshold===100&&x.lootSeconds===5&&x.composition===c),all.filter(x=>x.variant==="oneEarly"&&x.composition===c)]]));if(compositions.some(c=>pools[c].some(x=>x.length!==90)))throw Error("unexpected sample count");
 const configs=[{id:"fatal_5",recovery:false,free:false,earn:false,limit:5,time:30,duel:false},{id:"recovery_5",recovery:true,free:false,earn:false,limit:5,time:30,duel:false},{id:"recovery_first_free_5",recovery:true,free:true,earn:false,limit:5,time:30,duel:false},{id:"paid_recovery_delivery_5",recovery:true,free:false,earn:true,limit:5,time:30,duel:true},{id:"paid_recovery_delivery_10",recovery:true,free:false,earn:true,limit:10,time:90,duel:true}];
 function run(seed,comp,pHelp,opt){
 let z=Math.imul(seed+811,2654435761)>>>0,other=Math.imul(seed+7111,2246822519)>>>0;
 const rng=()=>{z=(Math.imul(z,1664525)+1013904223)>>>0;return z/4294967296},draw=()=>{other=(Math.imul(other,1664525)+1013904223)>>>0;return other/4294967296};
 let C=2000,A=0,t=0,trips=0,deaths=0,help=0,expenses=0,income=0,jobs=0,freeUsed=false,fail=null,loanEligible=false;
 const pay=c=>{if(c>C)throw Error("negative cash");C-=c;expenses+=c};
 const job=()=>{if(C<delivery.futureRoundTripFuelCredits||t+4>opt.time)return false;pay(delivery.futureRoundTripFuelCredits);C+=delivery.grossCurrentFormulaCredits;income+=delivery.grossCurrentFormulaCredits;t+=4;jobs++;return true;};
 for(;trips<opt.limit&&A<9;){
  const maxNeed=114+Math.max(repair.fullOrdinaryRepairCredits,...pools[comp].flat().map(x=>Math.ceil(x.repair||0)))+maxReplacement;
  if(opt.earn){while(C<maxNeed){if(!job()){fail="delivery_or_time";break;}}if(fail)break;}
  let h=rng()<pHelp,x=pools[comp][Number(h)][Math.floor(rng()*90)];
  let minutes=opt.duel?Math.max(x.seconds/60,x.collectedRank?4+(x.collectedRank-1)*5/9:0):x.seconds/60;
  if(t+minutes>opt.time){fail="time";break;}if(C<Math.ceil(x.fuel)){fail="fuel";break;}
  trips++;help+=Number(h);t+=minutes;pay(Math.ceil(x.fuel));
  if(x.death){deaths++;if(!opt.recovery){fail="death";break;}
   let r=draw(),k=r<lossP[0]?0:r<lossP[0]+lossP[1]?1:2;
   let options=items.slice(),lost=[];for(let i=0;i<k;i++)lost.push(options.splice(Math.floor(draw()*options.length),1)[0]);
   let replacement=lost.reduce((a,b)=>a+b.cost,0);if(k&&opt.free&&!freeUsed){replacement=0;freeUsed=true;}
   // Ordinary full repair is charged even if equipment restoration is free.
   let bill=Math.max(Math.ceil(x.repair||0),repair.fullOrdinaryRepairCredits)+replacement;
   if(C<bill){loanEligible=lost.some(x=>x.kind==="engine"||x.kind==="tank")&&C<replacement;fail=loanEligible?"mobility_fallback_not_full_recovery":"repair_or_replacement";break;}
   pay(bill);continue;
  }
  if(!x.safe){fail="timeout_or_no_return";break;}
  let c=Math.ceil(x.repair||0);if(C<c){fail="repair";break;}pay(c);
  if(x.collectedRank)for(let [low,high,p] of drops[x.collectedRank-1].slice(0,x.thresholdCount))if(rng()<p*(h?.3:.5))A+=low+Math.floor(rng()*(high-low+1));
 }
 if(C!==2000+income-expenses||C<0||A<0||t>opt.time+1e-8)throw Error("ledger");
 return {C,A,t,trips,help,deaths,expenses,income,jobs,loanEligible,success:A>=9&&!fail,fail:fail||(A<9?"attempts":null)};
 }
 const median=a=>{a=a.slice().sort((a,b)=>a-b);return a.length?(a[Math.floor((a.length-1)/2)]+a[Math.floor(a.length/2)])/2:null};
 let rows=[];for(let opt of configs)for(let comp of compositions)for(let p of [0,.5,1]){let outcomes=Array.from({length:1000},(_,i)=>run(10000+i,comp,p,opt)),ok=outcomes.filter(x=>x.success),f={};for(let x of outcomes.filter(x=>!x.success))f[x.fail]=(f[x.fail]||0)+1;rows.push({id:opt.id,comp,p,n:outcomes.length,success:ok.length,stationAffordable:ok.filter(x=>x.C>=1000).length,medianMinutes:median(ok.map(x=>x.t)),medianCash:median(ok.map(x=>x.C)),medianJobs:median(ok.map(x=>x.jobs)),deaths:outcomes.reduce((s,x)=>s+x.deaths,0),loanCases:outcomes.filter(x=>x.loanEligible).length,fail:f});}
 return {version:"v0.61",sourceRef:"125e5a8ff7ef281cd31b2fa217dbac2137c589d7",assumptions:"1000 Monte Carlo resamples per composition and conditional help probability; reused v0.36/v0.44 combat outcomes, not fresh simulated fights. Conditional delivery always available, 4 min per completed roundtrip, historical 600 gross/72 fuel, cash reserve pre-funded; not guaranteed actual mission supply. Cash-only replacement and ordinary repair, no diamonds assumed; first free restoration variant explicitly provisional. No free astralites/credits; no double counting mission fuel. Loan candidate is flagged rather than giving full combat capability; current game cannot be inferred. No credits from combat loot, no persistent target or inventory, no extra respawn time; 30/90 minute separate observations, not directly integrated in full campaign.",inputs:{lossP,items,maxReplacement,repair:repair.fullOrdinaryRepairCredits,delivery,configs},rows};
};
fs.writeFileSync(path.join(__dirname,'starter_recovery_and_delivery_v0_61.json'),JSON.stringify(calculate(inputs),null,2)+'\n');
