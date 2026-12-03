const fs=require('fs'),path=require('path');
const names=["campaign_exact_system_replay_v0_60.js","campaign_unseen_validation_v0_58.js","starter_recovery_and_delivery_v0_61.js","campaign_invasion_period_v0_51.js","retreat_sales_snapshot_v0_16.json","liberation_wallet_snapshot_v0_16.json","research_nodes_snapshot_v0_21.json","campaign_war_inputs_v0_25.json","recapture_population_inputs_v0_29.json","route_graph_source_snapshot_v0_31.json","invasion_campaign_kernel_v0_49.json","starter_frontier_inputs_v0_34.json","starter_allied_engagement_v0_44.json","starter_threshold_budget_snapshot_v0_36.json","campaign_individual_systems_v0_59.json","death_loss_inputs_v0_8.json","post_death_repair_snapshot_v0_8.json","emergency_mobility_snapshot_v0_8.json"];
const files=Object.fromEntries(names.map(n=>[n,fs.readFileSync(path.join(__dirname,n),'utf8')]));
const runCombined=function runCombined(files){
 const starterSource=files["starter_recovery_and_delivery_v0_61.js"];let f=starterSource.slice(starterSource.indexOf("const calculate=")+16,starterSource.indexOf("\n const median="))+"\nreturn {run,configs,compositions};}";const sf=new Function("return ("+f+")")();let input={};for(let n of JSON.parse(starterSource.match(/const names=(\[[^\n]+\]);/)[1]))input[n]=JSON.parse(files[n]);const sampler=sf(input);
 const starterFunded=(seed,p)=>{let r=(Math.imul(seed+811,2654435761)>>>0);r=(Math.imul(r,1664525)+1013904223)>>>0;let comp=sampler.compositions[Math.floor(r/4294967296*4)];let x=sampler.run(seed,comp,p,sampler.configs.find(c=>c.id==="paid_recovery_delivery_10"));return {...x,composition:comp,astr:x.A,cost:x.expenses-x.income,minutes:x.t};};
 let combined=[];
 for(let kind of ["exact","aggregate"]){
  let script=files[kind==="exact"?"campaign_exact_system_replay_v0_60.js":"campaign_unseen_validation_v0_58.js"];
  let patchInsert=`
 patch=patch.replace('let prev=0;for(let day=0;day<days;day++)','let remainingPrelude=opt.prelude?.minutes||0;let prev=0;for(let day=0;day<days;day++)').replace('let start=day*1440+h*60+(day===0&&h===0?(opt.prelude?.minutes||0):0),end=day*1440+h*60+30;','let consumed=Math.min(remainingPrelude,30);remainingPrelude-=consumed;let start=day*1440+h*60+consumed,end=day*1440+h*60+30;');
 patch=patch.replace("activeWindow(start,end);prev=end;","if(start<end)activeWindow(start,end);prev=end;");
 patch=patch.replace("C-(warJob?.stage==='travel'?warJob.reserve:0)>=c","C-(warJob?.stage==='travel'?warJob.reserve:0)-Math.max(0,-(pending?.net??0))>=c");
 if(!patch.includes("remainingPrelude-=consumed")||!patch.includes("Math.max(0,-(pending?.net??0))"))throw Error("calendar or reserve");
`;
  script=script.replace(' if(!patch.includes("investScience();fill")',patchInsert+' if(!patch.includes("investScience();fill")');
  let variants=kind==="exact"?`const variants=["old_start","earned_start"].map(id=>({id,mode:"v16_reconciled_solo",price:.8,splitPrimary:true,profile:"all",pooled:true,scale:.10,rc:.35,ra:.30,share:.06,sciencePriority:true,bonus:.15}));`:`const variants=["old_start","earned_start"].map(id=>({id,price:.8,splitPrimary:true,profile:"all",pooled:true,scale:.10,rc:.35,ra:.30,share:.06,sciencePriority:true,bonus:.15}));`;
  script=script.replace(/const variants=.*?;\n let rows=/s,variants+"\n let rows=");
  if(kind==="exact")script=script.replace('x.mode===v.id&&x.seed===rr0.seed),prelude=starter(r.seed,.5);','x.mode===v.mode&&x.seed===rr0.seed),prelude=v.id==="earned_start"?starterFunded(r.seed,.5):starter(r.seed,.5);');
  else script=script.replace('let prelude=starter(r.seed,.5);','let prelude=v.id==="earned_start"?starterFunded(r.seed,.5):starter(r.seed,.5);');
  if(!script.includes('starterFunded(r.seed,.5)'))throw Error("starter injection");
  script=script.slice(0,script.lastIndexOf("fs.writeFileSync("))+"\nreturn run(files);\n";
  const fake=n=>n==="fs"?{readFileSync:p=>files[p]}:{join:(_,n)=>n};
  let x=new Function("require","__dirname","starterFunded",script)(fake,"",starterFunded);combined.push({kind,summary:x.summary,rows:x.rows});
 }
 return {version:"v0.62",sourceRef:"404e1bf3529a05159ec433f533efe1f9c6a0ca4e",assumptions:"v0.61 funded recovery sampled using seed-specific composition, conditional available delivery, 10 attempts/90 active min. Starter cost=expenses-income and actual time across first three sessions, no free resources. Same post-start price and research candidates, both comparison modes protect negative pending net; exact 12 historical fit/audit with v16 reconciled prices, aggregate 26 v0.58 previously unseen successful primary histories. Separate cohorts, no claim of unbiased validation. Startup funding is conditional, no persistent enemies or actual item loot on early trips.",combined};
};
fs.writeFileSync(path.join(__dirname,'campaign_funded_start_v0_62.json'),JSON.stringify(runCombined(files),null,2)+'\n');
