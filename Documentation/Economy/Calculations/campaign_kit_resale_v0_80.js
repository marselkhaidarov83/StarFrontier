const fs=require('fs'),path=require('path');
const names=["campaign_unseen_validation_v0_58.js","starter_recovery_and_delivery_v0_61.js","campaign_invasion_period_v0_51.js","retreat_sales_snapshot_v0_16.json","liberation_wallet_snapshot_v0_16.json","research_nodes_snapshot_v0_21.json","campaign_war_inputs_v0_25.json","recapture_population_inputs_v0_29.json","route_graph_source_snapshot_v0_31.json","invasion_campaign_kernel_v0_49.json","starter_frontier_inputs_v0_34.json","starter_allied_engagement_v0_44.json","starter_threshold_budget_snapshot_v0_36.json","death_loss_inputs_v0_8.json","post_death_repair_snapshot_v0_8.json","emergency_mobility_snapshot_v0_8.json","campaign_income_inputs_v0_78.json"];
const files=Object.fromEntries(names.map(n=>[n,fs.readFileSync(path.join(__dirname,n),'utf8')]));
function buildPlans(files){
 const budgets=JSON.parse(files["liberation_wallet_snapshot_v0_16.json"]).equipment;
 const input=JSON.parse(files["death_loss_inputs_v0_8.json"]).rows;
 const expectedHull=[562,1413,3025,5040,7909,11036,15046,19313,24430,29835];
 const kits=input.map((r,i)=>{
  let parts=Object.entries(r).filter(([k])=>!["level","silverWeapon"].includes(k)).map(([kind,price])=>({kind,price}));
  for(let j=0;j<Math.ceil(r.level/2);j++)parts.push({kind:"weapon",price:r.silverWeapon});
  let hull=budgets[i]-parts.reduce((s,x)=>s+x.price,0);if(hull!==expectedHull[i])throw Error("kit price mismatch L"+r.level+" "+hull);
  return [{kind:"hull",price:hull},...parts];
 });
 const plans={};
 for(let condition of [0,.25,.5,.75,1])for(let policy of ["bulk","sequence"]){
  const levels=Array.from({length:10},(_,i)=>{
   let current=kits[i],old=i>=2?kits[i-1]:[],transactions=[];
   const sale=x=>condition>0?Math.max(1,Math.round(x.price*condition)):0;
   if(policy==="bulk"){transactions.push(...current.map(x=>({buy:x.price,sell:0,kind:x.kind})));transactions.push(...old.map(x=>({buy:0,sell:sale(x),kind:x.kind})));}
   else{
    let oldRemaining=old.slice(),newRemaining=current.slice();
    const pair=(kind)=>{let ni=newRemaining.findIndex(x=>x.kind===kind);if(ni<0)throw Error("missing "+kind);let n=newRemaining.splice(ni,1)[0],oi=oldRemaining.findIndex(x=>x.kind===kind),o=oi>=0?oldRemaining.splice(oi,1)[0]:null;return {kind,buy:n.price,sell:o?sale(o):0}};
    transactions.push(pair("hull"));
    while(oldRemaining.length){let o=oldRemaining.slice().sort((a,b)=>sale(b)-sale(a))[0];transactions.push(pair(o.kind));}
    transactions.push(...newRemaining.map(x=>({kind:x.kind,buy:x.price,sell:0})));
   }
   let net=0,peak=0,gross=0,sales=0;for(let t of transactions){net+=t.buy;gross+=t.buy;peak=Math.max(peak,net);net-=t.sell;sales+=t.sell}
   if(gross!==budgets[i]||net!==gross-sales||peak<net||net<0)throw Error("transaction ledger");
   return {level:i+1,gross,sales,net,peak,transactions};
  });
  plans[policy+Math.round(condition*100)]={policy,condition,levels,netKit:levels.slice(1).reduce((a,b)=>a+b.net,0),grossKit:levels.slice(1).reduce((a,b)=>a+b.gross,0),sales:levels.slice(1).reduce((a,b)=>a+b.sales,0)};
 }
 return plans;
}
const run=function run(files){
 const kitPlans=buildPlans(files);
 const {market,rateInputs}=JSON.parse(files["campaign_income_inputs_v0_78.json"]);
 const src=files["starter_recovery_and_delivery_v0_61.js"],f=src.slice(src.indexOf("const calculate=")+16,src.indexOf("\n const median="))+"\nreturn {run,configs,compositions};}";
 const sf=new Function("return ("+f+")")(),samplers={};
 for(let d of [10,15,20]){let input={};for(let n of JSON.parse(src.match(/const names=(\[[^\n]+\]);/)[1]))input[n]=JSON.parse(files[n]);let delivery=input["emergency_mobility_snapshot_v0_8.json"].shortestDeliveryExample[0];delivery.grossCurrentFormulaCredits=12*d;delivery.futureRoundTripFuelCredits=72;samplers[d]=sf(input);}
 const sample=(seed,comp,d,p=.5,time=90)=>{let s=samplers[d];return s.run(seed,comp,p,{...s.configs.find(c=>c.id==="paid_recovery_delivery_10"),time});};
 const starterFunded=(seed,p,d,time)=>{let r=(Math.imul(seed+811,2654435761)>>>0);r=(Math.imul(r,1664525)+1013904223)>>>0;let comp=samplers[d].compositions[Math.floor(r/4294967296*4)];let x=sample(seed,comp,d,p,time);return {...x,composition:comp,astr:x.A,cost:x.expenses-x.income,minutes:x.t};};
 let starterAudit=[];for(let d of [10,15,20])for(let comp of samplers[d].compositions){let a=Array.from({length:1000},(_,i)=>sample(10000+i,comp,d)),ok=a.filter(x=>x.success);starterAudit.push({deflator:d,comp,n:a.length,success:ok.length,afford1000:ok.filter(x=>x.C>=1000).length,failures:a.filter(x=>!x.success).reduce((o,x)=>(o[x.fail]=(o[x.fail]||0)+1,o),{})});}
 for(let time of [120,180])for(let comp of samplers[10].compositions){let a=Array.from({length:1000},(_,i)=>sample(10000+i,comp,10,.5,time)),ok=a.filter(x=>x.success);starterAudit.push({deflator:10,time,comp,n:a.length,success:ok.length,afford1000:ok.filter(x=>x.C>=1000).length,failures:a.filter(x=>!x.success).reduce((o,x)=>(o[x.fail]=(o[x.fail]||0)+1,o),{})});}
 let script=files["campaign_unseen_validation_v0_58.js"];
 let patchInsert=`
 patch=patch.replace('if(phase==="kit")return [w.equipment[sector-1],0];','if(phase==="kit")return [opt.kitPlan.levels[sector-1].peak,0];').replace('pay(c,a,"kits");kitLevel=sector;','pay(opt.kitPlan.levels[sector-1].net,a,"kits");kitLevel=sector;').replace('w.mapCredits[next-1]+w.equipment[next-1]+','w.mapCredits[next-1]+opt.kitPlan.levels[next-1].peak+');
 if(!patch.includes('opt.kitPlan.levels[sector-1].peak')||!patch.includes('pay(opt.kitPlan.levels[sector-1].net'))throw Error('kit plan patch');

 patch=patch.replace('let prev=0;for(let day=0;day<days;day++)','let remainingPrelude=opt.prelude?.minutes||0;let prev=0;for(let day=0;day<days;day++)').replace('let start=day*1440+h*60+(day===0&&h===0?(opt.prelude?.minutes||0):0),end=day*1440+h*60+30;','let consumed=Math.min(remainingPrelude,30);remainingPrelude-=consumed;let start=day*1440+h*60+consumed,end=day*1440+h*60+30;');
 patch=patch.replace("activeWindow(start,end);prev=end;","if(start<end)activeWindow(start,end);prev=end;");
 patch=patch.replace("C-(warJob?.stage==='travel'?warJob.reserve:0)>=c","C-(warJob?.stage==='travel'?warJob.reserve:0)-Math.max(0,-(pending?.net??0))>=c");
 if(!patch.includes("remainingPrelude-=consumed")||!patch.includes("Math.max(0,-(pending?.net??0))"))throw Error("calendar or reserve");
 let i=patch.indexOf("peaceWork[l-1]+=dt;let c=0;"),j=patch.indexOf("carryA+=dt*aph/60;",i);if(i<0||j<0)throw Error("peace segment");
 let old=patch.slice(i,j).replace("let c=0;","");
 patch=patch.replace("const afford=(c,a)=>","const liquid=(c,a)=>").replace("const pay=(c,a,type)=>","const afford=(c,a)=>liquid(c+(opt.market?opt.market[Math.max(0,Math.min(9,Math.min(sector,levels[25])-1))].fuel:0),a); const pay=(c,a,type)=>");
 if(!patch.includes("const liquid=")||!patch.includes("const afford=(c,a)=>liquid"))throw Error("liquidity patch");
 i=patch.indexOf("peaceWork[l-1]+=dt;let c=0;");j=patch.indexOf("carryA+=dt*aph/60;",i);
 patch=patch.slice(0,i)+"let c=0;if(!opt.market){"+old+"}else{peaceWork[l-1]+=dt;while(peaceWork[l-1]+1e-8>=opt.cycle){peaceWork[l-1]-=opt.cycle;let m=Math.max(1,Math.min(l,levels[25])),cfg=opt.market[m-1],mission=peaceCycles[l-1]++%2===0;let offers=cfg.inter.rows.filter(x=>x.net>0&&liquid(x.buy+cfg.fuel,0)).sort((a,b)=>a.net-b.net);let pick=offers[Math.floor((offers.length-1)/2)];if(opt.incomeMode&&opt.incomeMode!=='baseline'){let ri=opt.rateInputs[m-1],tier=ri.tiers.filter(x=>liquid(x.wallet,0)).slice(-1)[0];let rate=0;if(tier){rate=tier.wallet>=2000?tier.longRate:tier.mediumRate;if(opt.incomeMode==='short')rate=tier.mediumRate;if(opt.incomeMode==='mixedRecon'||opt.incomeMode==='mixedNoRecon'){if(tier.wallet>=(m===1?2000:20000)){rate=opt.incomeMode==='mixedRecon'?ri.mixedRecon:ri.mixedNoRecon;}}}c+=Math.floor(rate*opt.cycle+1e-8);if(rate>0)tradeCount++;}else{let reward=Math.ceil(cfg.fuel/6*opt.regular),net=reward-cfg.fuel;if((mission||!pick)&&net>=0&&liquid(cfg.fuel,0)){c+=net;missionCount++;}else if(pick){c+=pick.net;tradeCount++;}}}}"+patch.slice(j);
`;
 script=script.replace(' if(!patch.includes("investScience();fill")',patchInsert+' if(!patch.includes("investScience();fill")');
 script=script.replace(/const variants=.*?;\n let rows=/s,`const variants=[{"id":"bulk0","deflator":10,"regular":10,"cycle":4,"time":180,"market":true,"price":0.8,"splitPrimary":true,"profile":"all","pooled":true,"scale":0.08,"rc":0.35,"ra":0.3,"share":0.06,"sciencePriority":true,"bonus":0.15,"incomeMode":"mixedRecon","plan":"bulk0"},{"id":"bulk25","deflator":10,"regular":10,"cycle":4,"time":180,"market":true,"price":0.8,"splitPrimary":true,"profile":"all","pooled":true,"scale":0.08,"rc":0.35,"ra":0.3,"share":0.06,"sciencePriority":true,"bonus":0.15,"incomeMode":"mixedRecon","plan":"bulk25"},{"id":"sequence25","deflator":10,"regular":10,"cycle":4,"time":180,"market":true,"price":0.8,"splitPrimary":true,"profile":"all","pooled":true,"scale":0.08,"rc":0.35,"ra":0.3,"share":0.06,"sciencePriority":true,"bonus":0.15,"incomeMode":"mixedRecon","plan":"sequence25"},{"id":"bulk50","deflator":10,"regular":10,"cycle":4,"time":180,"market":true,"price":0.8,"splitPrimary":true,"profile":"all","pooled":true,"scale":0.08,"rc":0.35,"ra":0.3,"share":0.06,"sciencePriority":true,"bonus":0.15,"incomeMode":"mixedRecon","plan":"bulk50"},{"id":"sequence50","deflator":10,"regular":10,"cycle":4,"time":180,"market":true,"price":0.8,"splitPrimary":true,"profile":"all","pooled":true,"scale":0.08,"rc":0.35,"ra":0.3,"share":0.06,"sciencePriority":true,"bonus":0.15,"incomeMode":"mixedRecon","plan":"sequence50"},{"id":"bulk75","deflator":10,"regular":10,"cycle":4,"time":180,"market":true,"price":0.8,"splitPrimary":true,"profile":"all","pooled":true,"scale":0.08,"rc":0.35,"ra":0.3,"share":0.06,"sciencePriority":true,"bonus":0.15,"incomeMode":"mixedRecon","plan":"bulk75"},{"id":"sequence75","deflator":10,"regular":10,"cycle":4,"time":180,"market":true,"price":0.8,"splitPrimary":true,"profile":"all","pooled":true,"scale":0.08,"rc":0.35,"ra":0.3,"share":0.06,"sciencePriority":true,"bonus":0.15,"incomeMode":"mixedRecon","plan":"sequence75"}];\n let rows=`);
 script=script.replace('let prelude=starter(r.seed,.5);','let prelude=starterFunded(r.seed,.5,v.deflator,v.time);').replace('bonus:v.bonus};let x=','bonus:v.bonus,market:v.market?market:null,deflator:v.deflator,regular:v.regular,cycle:v.cycle,incomeMode:v.incomeMode,rateInputs};let x=').replace('fightNet:x.fightNet,fightAstr:x.fightAstr','missionCount:x.missionCount,tradeCount:x.tradeCount,fightNet:x.fightNet,fightAstr:x.fightAstr');
 if(!script.includes('starterFunded(r.seed,.5,v.deflator,v.time)')||!script.includes('market:v.market?market:null'))throw Error("injection");

 script=script.replace('rateInputs};let x=','rateInputs,kitPlan:kitPlans[v.plan]};let x=').replace('p5=kit+maps+station(5)+candidateResearch,p6=kit+maps+station(6)+candidateResearch,p10=kit+maps+station(10)+candidateResearch','p5=kitPlans[v.plan].netKit+maps+station(5)+candidateResearch,p6=kitPlans[v.plan].netKit+maps+station(6)+candidateResearch,p10=kitPlans[v.plan].netKit+maps+station(10)+candidateResearch').replace('netWin,coverage5:','netWin,coverageExMaps:netWin==null?null:(netWin-maps)/(p6-maps),coverageGross:netWin==null?null:(netWin-maps)/(kit+station(6)+candidateResearch),sector:x.sector,coverage5:').replace('coverage6:median(w.map(x=>x.coverage6)),','coverage6:median(w.map(x=>x.coverage6)),coverageExMaps:median(w.map(x=>x.coverageExMaps)),coverageGross:median(w.map(x=>x.coverageGross)),');
 if(!script.includes('kitPlan:kitPlans[v.plan]')||!script.includes('coverageGross:'))throw Error('plan injection');
 script=script.slice(0,script.lastIndexOf("fs.writeFileSync("))+"\nreturn run(files);\n";
 const fake=n=>n==="fs"?{readFileSync:p=>files[p]}:{join:(_,n)=>n};
 let x=new Function("require","__dirname","starterFunded","market","rateInputs","kitPlans",script)(fake,"",starterFunded,market,rateInputs,kitPlans);
 return {version:"v0.80",sourceRef:"f73adec39cc86c75ae80253b5b4cfbe0bcc187fc",assumptions:"Seven paired gross-kit resale policies. Historical silver per-item candidate prices and hull residual verified against total. No sale of tutorial kit; for L3–10 assume full previous kit exists, equal condition 0/25/50/75%, compatible market, no repair expense added; replacement losses in old combat history already charged as expected money, not actual inventory. Bulk pays gross before sale; sequence buys new hull then matched components/weapon one at a time, extra slots last. Campaign uses peak financing guard then atomically books net kit cost; no partial purchase schedule, actual availability, travel, condition distribution, repair, or inventory persistence. No sale counted as loot or VIP premium. Coverage net-kit denominator and gross comparator both exclude map payment. Same mixedRecon proxy and 26 histories, not approved pricing.",kitPlans,starterAudit,variants:x.variants,summary:x.summary,rows:x.rows};
};
fs.writeFileSync(path.join(__dirname,'campaign_kit_resale_v0_80.json'),JSON.stringify(run(files))+'\n');
