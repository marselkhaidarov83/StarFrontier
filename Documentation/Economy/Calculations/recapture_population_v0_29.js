const fs=require('fs'),path=require('path');
const {profiles}=JSON.parse(fs.readFileSync(path.join(__dirname,'recapture_population_inputs_v0_29.json'),'utf8'));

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

let rows=[];for(let p of profiles)for(let mode of ["source","candidate"])for(let age of [0,3,6,12,30])for(let [retained,q] of [[false,.5],[true,.25],[true,.5],[true,.75]]){let r=distribution(p,mode,age,q,retained);rows.push({level:p.level,mode,age,retained,q,...r,...economics(profiles,p,r)});}
fs.writeFileSync(path.join(__dirname,'recapture_population_snapshot_v0_29.json'),JSON.stringify({rows},null,2)+'\n');
