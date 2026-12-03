const fs=require('fs'),path=require('path');
const names=["campaign_unseen_validation_v0_58.js","starter_recovery_and_delivery_v0_61.js","campaign_invasion_period_v0_51.js","retreat_sales_snapshot_v0_16.json","liberation_wallet_snapshot_v0_16.json","research_nodes_snapshot_v0_21.json","campaign_war_inputs_v0_25.json","recapture_population_inputs_v0_29.json","route_graph_source_snapshot_v0_31.json","invasion_campaign_kernel_v0_49.json","starter_frontier_inputs_v0_34.json","starter_allied_engagement_v0_44.json","starter_threshold_budget_snapshot_v0_36.json","death_loss_inputs_v0_8.json","post_death_repair_snapshot_v0_8.json","emergency_mobility_snapshot_v0_8.json","market_candidate_scarcity_v0_64.json"];
const files=Object.fromEntries(names.map(n=>[n,fs.readFileSync(path.join(__dirname,n),'utf8')]));
const run=function run(files){
 const market=JSON.parse(files["market_candidate_scarcity_v0_64.json"]).byLevel;
 const src=files["starter_recovery_and_delivery_v0_61.js"],f=src.slice(src.indexOf("const calculate=")+16,src.indexOf("\n const median="))+"\nreturn {run,configs,compositions};}";
 const sf=new Function("return ("+f+")")(),samplers={};
 for(let d of [10,15,20]){let input={};for(let n of JSON.parse(src.match(/const names=(\[[^\n]+\]);/)[1]))input[n]=JSON.parse(files[n]);let delivery=input["emergency_mobility_snapshot_v0_8.json"].shortestDeliveryExample[0];delivery.grossCurrentFormulaCredits=12*d;delivery.futureRoundTripFuelCredits=72;samplers[d]=sf(input);}
 const sample=(seed,comp,d,p=.5)=>{let s=samplers[d];return s.run(seed,comp,p,s.configs.find(c=>c.id==="paid_recovery_delivery_10"));};
 const starterFunded=(seed,p,d)=>{let r=(Math.imul(seed+811,2654435761)>>>0);r=(Math.imul(r,1664525)+1013904223)>>>0;let comp=samplers[d].compositions[Math.floor(r/4294967296*4)];let x=sample(seed,comp,d,p);return {...x,composition:comp,astr:x.A,cost:x.expenses-x.income,minutes:x.t};};
 let starterAudit=[];for(let d of [10,15,20])for(let comp of samplers[d].compositions){let a=Array.from({length:1000},(_,i)=>sample(10000+i,comp,d)),ok=a.filter(x=>x.success);starterAudit.push({deflator:d,comp,n:a.length,success:ok.length,afford1000:ok.filter(x=>x.C>=1000).length,failures:a.filter(x=>!x.success).reduce((o,x)=>(o[x.fail]=(o[x.fail]||0)+1,o),{})});}
 let script=files["campaign_unseen_validation_v0_58.js"];
 let patchInsert=`
 patch=patch.replace('let prev=0;for(let day=0;day<days;day++)','let remainingPrelude=opt.prelude?.minutes||0;let prev=0;for(let day=0;day<days;day++)').replace('let start=day*1440+h*60+(day===0&&h===0?(opt.prelude?.minutes||0):0),end=day*1440+h*60+30;','let consumed=Math.min(remainingPrelude,30);remainingPrelude-=consumed;let start=day*1440+h*60+consumed,end=day*1440+h*60+30;');
 patch=patch.replace("activeWindow(start,end);prev=end;","if(start<end)activeWindow(start,end);prev=end;");
 patch=patch.replace("C-(warJob?.stage==='travel'?warJob.reserve:0)>=c","C-(warJob?.stage==='travel'?warJob.reserve:0)-Math.max(0,-(pending?.net??0))>=c");
 if(!patch.includes("remainingPrelude-=consumed")||!patch.includes("Math.max(0,-(pending?.net??0))"))throw Error("calendar or reserve");
 let i=patch.indexOf("peaceWork[l-1]+=dt;let c=0;"),j=patch.indexOf("carryA+=dt*aph/60;",i);if(i<0||j<0)throw Error("peace segment");
 let old=patch.slice(i,j).replace("let c=0;","");
 patch=patch.replace("const afford=(c,a)=>","const liquid=(c,a)=>").replace("const pay=(c,a,type)=>","const afford=(c,a)=>liquid(c+(opt.market?opt.market[Math.max(0,Math.min(9,Math.min(sector,levels[25])-1))].fuel:0),a); const pay=(c,a,type)=>");
 if(!patch.includes("const liquid=")||!patch.includes("const afford=(c,a)=>liquid"))throw Error("liquidity patch");
 i=patch.indexOf("peaceWork[l-1]+=dt;let c=0;");j=patch.indexOf("carryA+=dt*aph/60;",i);
 patch=patch.slice(0,i)+"let c=0;if(!opt.market){"+old+"}else{peaceWork[l-1]+=dt;while(peaceWork[l-1]+1e-8>=4){peaceWork[l-1]-=4;let m=Math.max(1,Math.min(l,levels[25])),cfg=opt.market[m-1],mission=peaceCycles[l-1]++%2===0;let offers=cfg.inter.rows.filter(x=>x.net>0&&liquid(x.buy+cfg.fuel,0)).sort((a,b)=>a.net-b.net);let pick=offers[Math.floor((offers.length-1)/2)];let reward=Math.ceil(cfg.fuel/6*opt.deflator),net=reward-cfg.fuel;if((mission||!pick)&&net>=0&&liquid(cfg.fuel,0)){c+=net;missionCount++;}else if(pick){c+=pick.net;tradeCount++;}}}"+patch.slice(j);
`;
 script=script.replace(' if(!patch.includes("investScience();fill")',patchInsert+' if(!patch.includes("investScience();fill")');
 script=script.replace(/const variants=.*?;\n let rows=/s,`const variants=[{id:"reserve10",deflator:10,market:true},{id:"reserve15",deflator:15,market:true},{id:"reserve20",deflator:20,market:true}].map(v=>({...v,price:.8,splitPrimary:true,profile:"all",pooled:true,scale:.10,rc:.35,ra:.30,share:.06,sciencePriority:true,bonus:.15}));\n let rows=`);
 script=script.replace('let prelude=starter(r.seed,.5);','let prelude=starterFunded(r.seed,.5,v.deflator);').replace('bonus:v.bonus};let x=','bonus:v.bonus,market:v.market?market:null,deflator:v.deflator};let x=').replace('fightNet:x.fightNet,fightAstr:x.fightAstr','missionCount:x.missionCount,tradeCount:x.tradeCount,fightNet:x.fightNet,fightAstr:x.fightAstr');
 if(!script.includes('starterFunded(r.seed,.5,v.deflator)')||!script.includes('market:v.market?market:null'))throw Error("injection");
 script=script.slice(0,script.lastIndexOf("fs.writeFileSync("))+"\nreturn run(files);\n";
 const fake=n=>n==="fs"?{readFileSync:p=>files[p]}:{join:(_,n)=>n};
 let x=new Function("require","__dirname","starterFunded","market",script)(fake,"",starterFunded,market);
 return {version:"v0.66",sourceRef:"cd22c71513b201b3f55fca8209bdf54cc37c9a5a",assumptions:"Single delivery deflator 10/15/20 at starter and later paid routes; one round-trip fuel working-capital reserve protected before discretionary payments and combat; no cash grants. Candidate uses v0.64 four-minute sustainable intersystem trade batch, lower median profitable affordable pair, alternating delivery/trade with fallback, no VIP trade bonus; min(sector,market unlock) reference level. Charge roundtrip fuel 3 credits/unit; check upfront cash, settle full cycle net. Conditional always available reference mission/trade and no exact route/planet geometry; local trade excluded, no actual mission offer simulation. 26 previously successful primary histories, not unconditional population. 12000 starter resamples. No Unity changes.",starterAudit,variants:x.variants,summary:x.summary,rows:x.rows};
};
fs.writeFileSync(path.join(__dirname,'campaign_market_delivery_v0_65.json'),JSON.stringify(run(files),null,2)+'\n');
