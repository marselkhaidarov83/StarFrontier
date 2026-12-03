// v0.19: deterministic calendar and conditional frontier-choice sensitivity.
// No Unity runtime, no modification of game assets.
const fs=require('fs'),path=require('path');
const read=n=>JSON.parse(fs.readFileSync(path.join(__dirname,n),'utf8'));
const d=read('campaign_inputs_snapshot_v0_13.json');
const f=read('liberation_budget_snapshot_v0_14.json');
const sum=a=>a.reduce((x,y)=>x+y,0);
const groups=[
 {name:'20-consecutive-per-30-days',days:Array.from({length:5},(_,m)=>Array.from({length:20},(_,i)=>m*30+i)).flat(),duration:.5},
 {name:'four-five-day-blocks-per-30-days',days:Array.from({length:5},(_,m)=>Array.from({length:20},(_,i)=>m*30+Math.floor(i/5)*7+i%5)).flat(),duration:.5},
 {name:'intensive-105-days',days:Array.from({length:105},(_,i)=>i),duration:.75}
];
const spawn=d.spawn.find(s=>s.path.endsWith('/ally_spawn_balanced_01.asset')).rows;
const calendar=groups.map(g=>{
 const starts=g.days.flatMap(day=>[8,14,20].map(t=>day*24+t));
 const gaps=starts.slice(1).map((v,i)=>v-starts[i]-g.duration);
 const cap=gaps.map(x=>Math.min(x,12));
 const cycles=interval=>({cappedPerGap:sum(cap.map(x=>Math.floor(x/interval))),
  uncappedPerGap:sum(gaps.map(x=>Math.floor(x/interval))),
  cappedWithRemainder:Math.floor(sum(cap)/interval),
  uncappedWithRemainder:Math.floor(sum(gaps)/interval)});
 return {name:g.name,active:starts.length*g.duration,rawOffline:sum(gaps),capOffline:sum(cap),
  totalClock:starts.length*g.duration+sum(cap),gapCount:Object.fromEntries([...new Set(cap)].map(x=>[x,cap.filter(v=>v===x).length])),
  cycles:spawn.map(r=>({level:r.level,interval:r.offlineHours,...cycles(r.offlineHours)})),
  intervalSensitivity:[12,11.25,11,10,6,5.25,5].map(interval=>({interval,...cycles(interval)}))};
});
const lookup=new Map(d.spawn.map(s=>[s.path,s])),sys=new Map(d.systems.map(s=>[s.id,s]));
function bin3(n,p){let v=0;for(let k=3;k<=n;k++){let c=1;for(let j=1;j<=k;j++)c*= (n-j+1)/j;v+=c*p**k*(1-p)**(n-k)}return v}
const frontier=[];
for(let level=2;level<=10;level++){
 const a=d.allies.find(a=>a.role===0&&a.level===level);
 const w=a.scenarios.find(s=>s.scenario===0).weights;
 const raw=w.find(x=>x.behaviorType===24).weight/sum(w.map(x=>x.weight));
 const filtered=w.filter(x=>x.behaviorType!==31);
 const p=filtered.find(x=>x.behaviorType===24).weight/sum(filtered.map(x=>x.weight));
 const edges=f.order.filter(e=>+e.to.slice(1,3)===level).map(e=>{
  const s=sys.get(e.from),r=s.population.allySpawnRules.flatMap(path=>lookup.get(path).rows.find(r=>r.level===level).entries).filter(x=>x.actorId.includes('ranger'));
  const n=sum(r.map(x=>x.max));
  return {from:e.from,to:e.to,maxSourceRangers:n,expectedChoices:n*p,threeOrMoreChoices:bin3(n,p)}
 });
 frontier.push({level,rawWeightRatio:raw,conditionalWeightRatio:p,edges,meanExpectedChoices:sum(edges.map(x=>x.expectedChoices))/edges.length,
  meanThreeOrMore:sum(edges.map(x=>x.threeOrMoreChoices))/edges.length,maxThreeOrMore:Math.max(...edges.map(x=>x.threeOrMoreChoices))});
}
if(sum(frontier.map(r=>r.edges.length))!==46)throw Error('Unexpected frontier count');
fs.writeFileSync(path.join(__dirname,'world_calendar_snapshot_v0_19.json'),JSON.stringify({version:'0.19',calendar,frontier},null,2)+'\n');
