const fs=require('fs'),path=require('path');
const src=fs.readFileSync(path.join(__dirname,'campaign_kit_resale_v0_80.js'),'utf8');
const names=JSON.parse(src.match(/const names=(\[[^\n]+\]);/)[1]);
const files=Object.fromEntries(names.map(n=>[n,fs.readFileSync(path.join(__dirname,n),'utf8')]));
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
const [plan='sequence25',guard='1',starter='1',from='0',to='13']=process.argv.slice(2);
const o=new Function('require','__dirname',makeSource(src,plan,guard==='1',starter==='1',[Number(from),Number(to)]))(n=>n==='fs'?{readFileSync:p=>files[p]}:{join:(_,n)=>n},'');
const fields=["variant","seed","split","vip","prelude","winDay","winResearch","coverageExMaps","sector","phase","C","A","waiting","unresolved","expenses"];
fs.writeFileSync(path.join(__dirname,'campaign_local_reserve_v0_85_'+plan+'_'+guard+'_'+starter+'_'+from+'.json'),JSON.stringify({version:'v0.85',sourceRef:'53a9b50bd9bae56ba0519973eb98448aab004be0',summary:o.summary,rowFields:fields,rows:o.rows.map(x=>fields.map(k=>x[k]))})+'\n');
