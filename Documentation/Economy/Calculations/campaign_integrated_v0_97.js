// Integrated calculation only; no Unity execution.
function makeSource(src,plan,guard,starter,range){
let s=src;
// skip expensive redundant audit, use actual same sampler
let a=s.indexOf(" let starterAudit=[];"),b=s.indexOf(" let script=",a);if(a<0||b<a)throw Error("audit bounds");s=s.slice(0,a)+" let starterAudit=[];\n"+s.slice(b);
if(starter){s=s.replace('samplers[d]=sf(input);','samplers[d]=sf(input);').replace('src.slice(src.indexOf("const calculate=")+16,src.indexOf("\\n const median="))','src.slice(src.indexOf("const calculate=")+16,src.indexOf("\\n const median=")).replace("pay(bill);continue;","pay(bill);if(comp===\\"max\\")comp=\\"two_weak\\";continue;")');}
const marker=" if(!patch.includes('opt.kitPlan.levels[sector-1].peak')";
if(guard){
const insertion=`
 patch=patch.replace(' function required(){',' function nextFightReserve(){let l=primaryLedger(),reward=l.paid*w.ordinaryRewardPerPersonalKill[sector-1],net=l.sales+l.cash+reward-l.fuelRepair-l.loss+Math.round(rateBonus*l.sales);return Math.max(0,Math.ceil(reserve*(l.fuelRepair+l.loss)),-net);} function required(){');
 patch=patch.replace('if(phase==="kit")return [opt.kitPlan.levels[sector-1].peak,0];','if(phase==="kit"){let p=opt.kitPlan.levels[sector-1];return [Math.max(p.peak,p.net+nextFightReserve()),0];}');
 if(!patch.includes('p.net+nextFightReserve()'))throw Error("guard patch");
`;
s=s.replace(marker,insertion+marker).replace("if(!patch.includes('opt.kitPlan.levels[sector-1].peak')||!patch.includes('pay(opt.kitPlan.levels[sector-1].net'))","if(!patch.includes('nextFightReserve()')||!patch.includes('pay(opt.kitPlan.levels[sector-1].net'))");}
const match=s.match(/const variants=(\[[^\n]+\]);\\n let rows=/);if(!match)throw Error("variants not found");
let v=JSON.parse(match[1]).find(x=>x.id===plan);v={...v,id:plan+(guard?"_guard":"_base")+(starter?"_start240":""),time:starter?240:180};s=s.replace(match[1],JSON.stringify([v]));
// narrow cohort in inner source, not in external simulation engine
s=s.replace("script=script.slice(0,script.lastIndexOf",`script=script.replace('for(let r of runs){let prelude=', 'for(let r of runs.slice(${range[0]},${range[1]})){let prelude='); if(!script.includes('runs.slice(${range[0]},${range[1]})'))throw Error("batch");\n script=script.slice(0,script.lastIndexOf`);
s=s.replace('fs.writeFileSync(path.join(__dirname,\'campaign_kit_resale_v0_80.json\'),JSON.stringify(run(files))+\'\\n\');','return run(files);');
return s;
}

function timingSources(files,parallel){
 const f={...files};let e=f["campaign_invasion_period_v0_51.js"];const prior="if(opt.priority==='progress'&&initialDay===null){if(phase!=='map')return false;let prev=systems.filter(x=>x.sector===sector-1);if(prev.filter(x=>x.ally&&x.status==='peace').length>=Math.ceil(.8*prev.length))return false;}";const filter="&&!(opt.priority==='progress'&&initialDay===null&&x.sector!==sector-1)";
 if(!e.includes(prior)||!e.includes(filter))throw Error("markers");f["campaign_invasion_period_v0_51.js"]=e.replace(prior,"if(opt.priority==='progress'&&initialDay===null&&phase!=='map'&&phase!=='build'&&phase!=='kit'&&phase!=='fight')return false;").replace(filter,"&&!(opt.priority==='progress'&&initialDay===null&&(x.sector>=sector||x.status!=='captured'))");
 const counts=[[184,271],[199,377],[227,438],[272,515],[278,587],[152,656],[109,654],[125,718],[114,846]];
 let x=f["campaign_unseen_validation_v0_58.js"];let old="Math.round(l.paid*(4+(l.level-1)*5/9)*60)";let repl=`Math.round(l.paid*Math.max(1,(${JSON.stringify(counts)}[l.level-2][1]/${JSON.stringify(counts)}[l.level-2][0])/${parallel})*(4+(l.level-1)*5/9)*60)`;if(!x.includes(old))throw Error("time floor");x=x.replace(old,repl);
 // preserve original time budget and output actual played hours/other actions as of win
 x=x.replace("rows.push({variant:v.id,seed:r.seed,split:r.name,vip,prelude,winDay:x.winDay","rows.push({winActive:x.winActive,winRouteHops:x.winRouteHops,winResponseMinutes:x.winResponseMinutes,winCombatWarMinutes:x.winCombatWarMinutes,winSaleMinutes:x.winSaleMinutes,variant:v.id,seed:r.seed,split:r.name,vip,prelude,winDay:x.winDay");
 f["campaign_unseen_validation_v0_58.js"]=x;return f;
}
function calculate(files,from,to,scale=.24,parallel=2){
 const exact=JSON.parse(files["campaign_system_reserves_v0_97.json"]),ledger=JSON.parse(files["campaign_ledger_reconciled_v0_96.json"]);
 const d=JSON.parse(files["retreat_sales_snapshot_v0_16.json"]), graph=JSON.parse(files["route_graph_source_snapshot_v0_31.json"]);
 const map=new Map(exact.rows.map(a=>{let r=Object.fromEntries(exact.keys.map((k,i)=>[k,a[i]]));return [r.seed+"/"+r.systemId,r]}));
 const keys=["seconds","paid","resources","fuelRepair","loss","cash","sales"];
 const counts=[[184,271],[199,377],[227,438],[272,515],[278,587],[152,656],[109,654],[125,718],[114,846]];
 d.campaign=ledger.campaign.map(r=>({...r,systemLedgers:r.sectorLedgers.flatMap(l=>{
  let ids=graph.edges.slice(0,46).filter(e=>e.sector===l.level).map(e=>e.to);
  let rows=ids.map(id=>map.get(r.seed+"/"+id)??null),n=rows.filter(x=>!x).length,i=0;
  let rem=Object.fromEntries(keys.map(k=>[k,l[k]-rows.reduce((s,x)=>s+(x?.[k]??0),0)]));
  let out=rows.map((x,j)=>{if(x)return {...x,cleared:1,count:ids.length,exact:true};let z={level:l.level,systemId:ids[j],cleared:1,count:ids.length,exact:false,peak:null};for(let k of keys)z[k]=Math.floor((i+1)*rem[k]/n)-Math.floor(i*rem[k]/n);i++;return z});
  for(let k of keys)if(out.reduce((s,x)=>s+x[k],0)!==l[k])throw Error("system ledger sum");
  // Same conditional v0.89 timing floor, distributed proportional to historical seconds.
  let ratio=counts[l.level-2][1]/counts[l.level-2][0],total=Math.max(l.seconds,Math.round(l.paid*Math.max(1,ratio/parallel)*(4+(l.level-1)*5/9)*60)),cum=0;
  for(let x of out){let start=cum;cum+=x.seconds;x.seconds=Math.floor(cum*total/l.seconds)-Math.floor(start*total/l.seconds);}
  if(out.reduce((s,x)=>s+x.seconds,0)!==total)throw Error("time sum");return out;
 })}));
 let f=timingSources({...files,"retreat_sales_snapshot_v0_16.json":JSON.stringify(d)},parallel);
 function once(s,a,b){if(s.split(a).length!==2)throw Error("marker "+a);return s.replace(a,b);}
 let e=f["campaign_invasion_period_v0_51.js"];
 e=once(e,"if(!afford(c,a))continue;pay(c,a,'recovery');","let [rc,ra]=required();if(!afford(c+rc,a+ra))continue;pay(c,a,'recovery');");
 e=once(e,"if(!mandatory&&(blocked||!afford(x.c+rc,x.a+ra)||sector===1))",'if(!mandatory&&(x.t!=="science"||blocked||!afford(x.c+rc,x.a+ra)||sector===1))');
 e=once(e,"Math.max(0,Math.ceil(reserve*(l.fuelRepair+l.loss)),-net)","Math.max(0,Math.ceil(reserve*(l.fuelRepair+l.loss)),-net,l.peak??0)");
 e=once(e,'pending={left:l.seconds/60,net,','pending={left:l.seconds/60,reserve:c,net,');
 // Reserve already held by afford() even during offline research; no double debit.
 f["campaign_invasion_period_v0_51.js"]=e;
 let x=f["campaign_unseen_validation_v0_58.js"];
 x=once(x,'let z={...l,cleared:1,systemId:ids[primaryIndex],count:n};','let actual=run.systemLedgers?.find(q=>q.systemId===ids[primaryIndex]);if(actual)return actual;let z={...l,cleared:1,systemId:ids[primaryIndex],count:n};');
 // Previously used seeds are included for complete cohort diagnosis, not independent validation.
 x=once(x,'&&!used.includes(r.seed)','');
 f["campaign_unseen_validation_v0_58.js"]=x;
 let kit=files["campaign_kit_resale_v0_80.js"];
 kit=once(kit,"-Math.max(0,-(pending?.net??0))>=c","-(pending?.reserve??0)>=c");
 kit=once(kit,'patch.includes("Math.max(0,-(pending?.net??0))")','patch.includes("pending?.reserve??0")');
 let src=makeSource(kit,"sequence25",true,true,[from,to]).replace('"scale":0.08','"scale":'+scale);
 // Kit guard also reserves exact upcoming system peak.
 src=once(src,'Math.max(0,Math.ceil(reserve*(l.fuelRepair+l.loss)),-net);','Math.max(0,Math.ceil(reserve*(l.fuelRepair+l.loss)),-net,l.peak??0);');
 const result=new Function("require","__dirname",src)(n=>n==="fs"?{readFileSync:p=>f[p]}:{join:(_,n)=>n},"");
 return {version:"v0.97",from,to,scale,parallel,summary:result.summary,rows:result.rows};
}
module.exports={calculate};
