const fs=require('fs'),path=require('path');
const {nodes}=JSON.parse(fs.readFileSync(path.join(__dirname,'research_nodes_snapshot_v0_21.json'),'utf8'));
const simulate=function(nodes,opt){
 const {days,daily,cap,vip,a,p,cph,aph}=opt;
 const duration=(l,accel)=>Math.max(1,Math.round(5*Math.round((10*l**3+a*(l-1)**p)/5)*(1-.05*accel)));
 let lv=Object.fromEntries(nodes.map(n=>[n.id,n.start])),jobs=[],done=0,active=0,paidC=0,paidA=0,earnedC=0,earnedA=0,at368=null,market10=null,rawWork=0,lastSector=0,rate=0,started=0,at368Cost=null,marketDates={},lostWork=0,marketLag=0;
 const stageAt=t=>Math.min(10,1+Math.floor((t+1e-8)/(days*1440/10)));
 function power(s){return cap===0?1:Array.from({length:s},(_,i)=>Math.min(i+1,cap)).reduce((a,b)=>a+b,0)}
 const capacity=()=>Math.min(5,Math.max(1,Math.floor((lv[62]+1)/2)));
 const gateAt=l=>l===2?0:(l-1)*days/10;
 function fill(t,online){if(!online&&!vip)return;while(jobs.length<capacity()){
 let candidates=[];for(let n of nodes){let l=lv[n.id]+1;if(l>n.max||jobs.some(j=>j.id===n.id))continue;let st=n.steps[l-1];if(st.gate>Math.max(2,lastSector)||(n.id===25&&l>Math.max(2,lastSector))||st.deps.some(([id,l])=>lv[id]<l))continue;let c=opt.price*l,as=Math.ceil(c/200);if(earnedC-paidC<c||earnedA-paidA<as){if(n.id===25)return;continue;}let priority=n.id===25?0:n.id===62&&l<=9?1:n.id===63?2:3;candidates.push({id:n.id,l,c,as,d:duration(l,lv[63]),priority})}
 if(!candidates.length)break;candidates.sort((a,b)=>a.priority-b.priority||a.d-b.d||a.id-b.id);let j=candidates[0];j.left=j.d;jobs.push(j);paidC+=j.c;paidA+=j.as;rawWork+=j.d;started++}}
 function advance(start,end,online){let now=start;while(now<end-1e-7){lastSector=stageAt(now);rate=power(lastSector);let nextSector=lastSector<10?lastSector*days*1440/10:Infinity;
 let q=opt.outage||0;let phase=now%(7*1440),out=q>0&&lastSector>=4&&phase<q*60;let eff=out?Math.max(0,rate-(cap===0?1:Math.min(lastSector,cap))):rate;let bound=q>0&&lastSector>=4?(out?now-phase+q*60:now-phase+7*1440):Infinity;
 fill(now,online);let dt=Math.min(end-now,nextSector-now,bound-now,...jobs.map(j=>eff>0?j.left/eff:Infinity));if(dt<1e-8){now+=1e-7;continue}lostWork+=(rate-eff)*dt;
 for(let j of jobs)j.left-=dt*eff;now+=dt;
 let finished=jobs.filter(j=>j.left<1e-6);jobs=jobs.filter(j=>j.left>=1e-6);for(let j of finished){lv[j.id]=j.l;done++;if(done===368){at368=now/1440;at368Cost=[paidC,paidA]}if(j.id===25){marketDates[j.l]=now/1440;marketLag=Math.max(marketLag,now/1440-gateAt(j.l));if(j.l===10)market10=now/1440}}
 }}
 let prev=0;for(let day=0;day<days;day++){if(!daily&&day%6>=4)continue;for(let h of [0,6,12]){let start=day*1440+h*60,end=start+30;if(start>=days*1440)break;if(start>prev)advance(prev,Math.min(start,prev+720),false);advance(start,end,true);active+=30;earnedC=Math.floor(active/60*cph);earnedA=Math.floor(active/60*aph);prev=end;}}
 advance(prev,Math.min(days*1440,prev+720),false);
 return {done,at368,at368Cost,market10,marketDates,marketLag,active:active/60,paidC,paidA,started,rate,lab:lv[62],accel:lv[63],market:lv[25],rawWork,lostWork,branchDone:Object.fromEntries([...new Set(nodes.map(n=>n.branch))].map(b=>[b,nodes.filter(n=>n.branch===b).reduce((s,n)=>s+lv[n.id]-n.start,0)]))};
};
const rows=[];for(let a of [0,.5,1,2,4,8])for(let price of [60,70,80,90,100,110,120])for(let cap of [1,3,5,10])for(let [days,daily] of [[150,false],[105,true]]){let opt={days,daily,cap,a,p:5,price,vip:true,cph:1334,aph:6};rows.push({opt,...simulate(nodes,opt)})}
const rank=[];for(let a of [0,.5,1,2,4,8])for(let price of [60,70,80,90,100,110,120]){let arr=rows.filter(r=>r.opt.a===a&&r.opt.price===price);let loss=arr.reduce((s,r)=>s+Math.abs(r.done-368)+(r.market10===null?150:Math.max(0,r.market10-r.opt.days+3)*5),0);rank.push({a,price,loss})}rank.sort((a,b)=>a.loss-b.loss);
const best=rank[0],checks=[];for(let cap of [0,1,3,5,10])for(let [days,daily] of [[150,false],[105,true]])for(let [vip,cph,aph,outage] of [[false,1334,6,0],[true,1334,6,24],[true,1334,4,0],[true,1000,6,0],[true,1334,8,0]]){let opt={days,daily,cap,a:best.a,p:5,price:best.price,vip,cph,aph,outage};checks.push({opt,...simulate(nodes,opt)})}
fs.writeFileSync(path.join(__dirname,'research_joint_snapshot_v0_22.json'),JSON.stringify({rows,rank,checks},null,2)+'\n');
