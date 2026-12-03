const fs=require('fs'),path=require('path');
const {nodes}=JSON.parse(fs.readFileSync(path.join(__dirname,'research_nodes_snapshot_v0_21.json'),'utf8'));
const simulate=function(nodes,opt){
 const days=opt.days, daily=opt.daily, cap=opt.cap, factor=opt.factor, vip=opt.vip, funded=opt.funded, outage=opt.outage||0;
 let lv=Object.fromEntries(nodes.map(n=>[n.id,n.start])),jobs=[],done=0,now=0,active=0,paidC=0,paidA=0,earnedC=0,earnedA=0,at368=null,market10=null,rawWork=0,workDone=0,stationCost=0,stationAstr=0,rate=0,lastSector=0,capacityMax=1,scienceLost=0;
 let completions={},atEnd,marketStarts=[],started=0,queueIdle=0;
 const stageAt=t=>Math.min(10,1+Math.floor((t+1e-8)/(days*1440/10)));
 function power(s){return cap===0?1:Array.from({length:s},(_,i)=>Math.min(i+1,cap)).reduce((a,b)=>a+b,0)}
 function setup(s){if(s===lastSector)return;lastSector=s;rate=power(s);let ls=cap===0?[1]:Array.from({length:s},(_,i)=>Math.min(i+1,cap));stationCost=ls.reduce((a,l)=>a+500*l*(l+1),0);stationAstr=stationCost/200}
 const capacity=()=>Math.min(5,Math.max(1,Math.floor((lv[62]+1)/2)));
 const duration=l=>Math.max(1,Math.floor(5*Math.round(factor*10*l**3/5)*(1-.05*lv[63])+.5));
 function fill(t,online){if(!online&&!vip)return;while(jobs.length<capacity()){
 let candidates=[];for(let n of nodes){let l=lv[n.id]+1;if(l>n.max||jobs.some(j=>j.id===n.id))continue;let st=n.steps[l-1];if(st.gate>lastSector||(n.id===25&&l>lastSector)||st.deps.some(([id,l])=>lv[id]<l))continue;let c=60*l,a=Math.ceil(c/200);if(funded&&(earnedC-paidC<c||earnedA-paidA<a))continue;let priority=n.id===25?0:n.id===62&&l<=9?1:n.id===63?2:3;candidates.push({id:n.id,l,c,a,d:duration(l),priority})}
 if(!candidates.length)break;candidates.sort((a,b)=>a.priority-b.priority||a.d-b.d||a.id-b.id);let j=candidates[0];j.left=j.d;jobs.push(j);paidC+=j.c;paidA+=j.a;rawWork+=j.d;started++;if(j.id===25)marketStarts.push([j.l,t/1440]);}}
 function advance(start,end,online){now=start;while(now<end-1e-7){setup(stageAt(now));let s=lastSector, nextSector=s<10?s*days*1440/10:Infinity;let p=rate;if(outage&&s>=4&&((now%(7*1440))<outage*60))p=Math.max(0,rate-(cap===0?1:Math.min(s,cap)));let bound=outage&&s>=4?((now%(7*1440))<outage*60?Math.floor(now/(7*1440))*7*1440+outage*60:(Math.floor(now/(7*1440))+1)*7*1440):Infinity;
 fill(now,online);let dt=Math.min(end-now,nextSector-now,bound-now,...jobs.map(j=>p>0?j.left/p:Infinity));if(dt<1e-8){now+=1e-7;continue}if(!jobs.length)queueIdle+=dt;scienceLost+=(rate-p)*dt;
 for(let j of jobs){j.left-=dt*p;workDone+=Math.min(j.left+dt*p,dt*p)}
 now+=dt;
 let finished=jobs.filter(j=>j.left<1e-6);jobs=jobs.filter(j=>j.left>=1e-6);for(let j of finished){lv[j.id]=j.l;done++;completions[j.id+"-"+j.l]=now/1440;if(done===368)at368=now/1440;if(j.id===25&&j.l===10)market10=now/1440;}capacityMax=Math.max(capacityMax,capacity());
 }}
 let prev=0;for(let day=0;day<days;day++){if(!daily&&day%6>=4)continue;for(let h of [0,6,12]){let start=day*1440+h*60,end=start+30;if(start>=days*1440)break;if(start>prev)advance(prev,Math.min(start,prev+720),false);advance(start,end,true);active+=30;earnedC=Math.floor(active/60*opt.cph);earnedA=Math.floor(active/60*opt.aph);prev=end;}}
 advance(prev,Math.min(days*1440,prev+720),false);setup(10);
 return {done,at368,market10,active:active/60,paidC,paidA,started,rate,stationCost,stationAstr,capacityMax,rawWork,workDone,scienceLost,queueIdle,lab:lv[62],accel:lv[63],market:lv[25],branchDone:Object.fromEntries([...new Set(nodes.map(n=>n.branch))].map(b=>[b,nodes.filter(n=>n.branch===b).reduce((s,n)=>s+lv[n.id]-n.start,0)]))};
};
const rows=[];for(let [days,daily] of [[150,false],[105,true]])for(let cap of [0,1,3,5,10])for(let vip of [false,true])for(let factor of [1,5,10,20,40]){let opt={days,daily,cap,vip,factor,funded:true,cph:1334,aph:6};rows.push({opt,...simulate(nodes,opt)})}
fs.writeFileSync(path.join(__dirname,'research_calendar_snapshot_v0_21.json'),JSON.stringify(rows,null,2)+'\n');
