const fs=require("fs"),path=require("path");
const names=["sector1_systems_source_v0_69.json","sector1_routes_source_v0_69.json","sector1_planets_solaria_v0_69.json","sector1_planets_frontier_point_v0_69.json","sector1_planets_helios_gate_v0_69.json","sector1_planets_new_horizon_v0_69.json","sector1_planets_vega_reach_v0_69.json","planet_mission_offers_source_v0_69.json","route_graph_source_snapshot_v0_31.json","market_profiles_actual_v0_63.json","market_items_actual_v0_63.json","market_candidate_scarcity_v0_64.json"];
const files=Object.fromEntries(names.map(n=>[n,JSON.parse(fs.readFileSync(path.join(__dirname,n),"utf8"))]));
function calculate(files){
 const system=files["sector1_systems_source_v0_69.json"].systems, routes=files["sector1_routes_source_v0_69.json"].routes, planets=Object.entries(files).filter(([k])=>k.startsWith("sector1_planets_")).flatMap(([,v])=>v.planets.map(p=>({...p,system:v.system}))).filter(p=>p.inhabited&&p.market);
 const old=files["route_graph_source_snapshot_v0_31.json"].edges, profiles=files["market_profiles_actual_v0_63.json"].profiles, items=files["market_items_actual_v0_63.json"].rows.filter(i=>i.unlock===1&&i.legal), candidates=files["market_candidate_scarcity_v0_64.json"].assetRows.filter(x=>x.level===1);
 const deflator=files["planet_mission_offers_source_v0_69.json"].delivery.deflator;
 if(system.length!==5||planets.length!==25||items.length!==3||routes.filter(r=>!r.locked).length!==4||deflator!==50)throw Error("coverage");
 let configs=[{"id":"spread0","tariff":3,"deflator":10,"candidate":true,"spread":0},{"id":"spread0.1","tariff":3,"deflator":10,"candidate":true,"spread":0.1},{"id":"spread0.15","tariff":3,"deflator":10,"candidate":true,"spread":0.15},{"id":"spread0.2","tariff":3,"deflator":10,"candidate":true,"spread":0.2},{"id":"spread0.25","tariff":3,"deflator":10,"candidate":true,"spread":0.25},{"id":"spread0.3","tariff":3,"deflator":10,"candidate":true,"spread":0.3},{"id":"spread0.35","tariff":3,"deflator":10,"candidate":true,"spread":0.35},{"id":"spread0.4","tariff":3,"deflator":10,"candidate":true,"spread":0.4},{"id":"spread0.5","tariff":3,"deflator":10,"candidate":true,"spread":0.5},{"id":"spread0.65","tariff":3,"deflator":10,"candidate":true,"spread":0.65},{"id":"spread0.8","tariff":3,"deflator":10,"candidate":true,"spread":0.8},{"id":"spread1","tariff":3,"deflator":10,"candidate":true,"spread":1}];
 function distances(c){
  let d={};for(let s of system){d[s.id]={};for(let t of system)d[s.id][t.id]={fuel:s===t?0:Infinity,hops:s===t?0:Infinity}}
  for(let r of routes.filter(x=>!x.locked)){let e=old.find(x=>x.id===r.id);if(!e||e.sourceFuel!==r.fuel[0])throw Error("fuel source");let f=c.candidate?e.candidateFuel:r.fuel[0];d[r.from][r.to]=d[r.to][r.from]={fuel:f,hops:1};}
  for(let k of system)for(let i of system)for(let j of system){let a=d[i.id][k.id],b=d[k.id][j.id],z=d[i.id][j.id],f=a.fuel+b.fuel,h=a.hops+b.hops;if(f<z.fuel||(f===z.fuel&&h<z.hops))d[i.id][j.id]={fuel:f,hops:h};}
  return d;
 }
 const median=a=>{a=a.slice().sort((x,y)=>x-y);return (a[Math.floor((a.length-1)/2)]+a[Math.floor(a.length/2)])/2};
 const mean=a=>a.reduce((s,x)=>s+x,0)/a.length;
 let delivery=[];for(let c of configs.filter(c=>c.spread===1)){let d=distances(c);for(let src of system){let targets=planets.filter(p=>p.system!==src.id).map(p=>{let {fuel,hops}=d[src.id][p.system],gross=Math.ceil(fuel*c.deflator);return {target:p.id,system:p.system,hops,fuel,gross,netOneWay:gross-fuel*c.tariff,netReturn:gross-2*fuel*c.tariff}});let unlock=routes.some(r=>r.locked&&(r.from===src.id||r.to===src.id));if(targets.length!==20)throw Error("delivery targets");delivery.push({config:c.id,source:src.id,targets:targets.length,offerProbabilityWithoutRecon:1/(1+Number(unlock)),offerProbabilityWithRecon:1/(2+Number(unlock)),fuelMin:Math.min(...targets.map(x=>x.fuel)),fuelMedian:median(targets.map(x=>x.fuel)),fuelMax:Math.max(...targets.map(x=>x.fuel)),grossMean:mean(targets.map(x=>x.gross)),returnNetMean:mean(targets.map(x=>x.netReturn)),oneWayNetMean:mean(targets.map(x=>x.netOneWay)),oneWayRateMean:mean(targets.map(x=>x.netOneWay/(2+1.5*x.hops))),returnRateMean:mean(targets.map(x=>x.netReturn/(4+3*x.hops))),rows:targets});}}
 function marketEntries(c,p){let prof=profiles.find(x=>x.id===p.market),level=prof.rows.find(x=>x.level===1);if(level.interval!==60)throw Error("interval");return items.map(it=>{let e=level.entries.find(x=>x.guid===it.guid),a=candidates.find(x=>x.profile===p.market&&x.item===it.id);if(!e||!a||a.quantity!==e.quantity||a.maximumStock!==e.cap||a.stockChange!==e.change)throw Error("candidate input");return {item:it.id,mass:it.mass,base:c.candidate?a.basePrice:e.basic,max:c.candidate?a.basePrice+Math.round((a.maximumPrice-a.basePrice)*c.spread):e.max,cap:e.cap,change:e.change,quantity:e.quantity};});}
 const price=(e,q)=>e.base+Math.floor((2*(e.max-e.base)*(e.cap-Math.max(0,Math.min(e.cap,q)))+e.cap)/(2*e.cap));
 const quote=(e,q,n,buy)=>{if(buy&&n>q)throw Error("stock");let v=0;for(let i=1;i<=n;i++)v+=price(e,buy?q-i+1:q+i);return v;};
 let checks=0;for(let c of configs)for(let p of planets)for(let e of marketEntries(c,p))for(let q of [1,10,e.cap,e.cap+10])for(let n of [1,Math.min(q,7)]){if(quote(e,q,n,true)!==quote(e,q-n,n,false))throw Error("reversal");checks++;}
 function run(c,policy,cargo,baseMinutes,horizon){
  let d=distances(c),markets=planets.map(p=>({...p,entries:marketEntries(c,p).map(e=>({...e,q:e.quantity,lastTick:0}))})),pos=markets.findIndex(p=>p.id==="planet_solaria_hub_01"),time=0,cash=2000,bought=0,sold=0,fuelPaid=0,moves=0,local=0,inter=0,repositions=0,idle=0,log=[];
  if(pos<0)throw Error("start");
  const stockAt=(e,t)=>{let intervals=Math.floor(t+1e-9)-e.lastTick;if(intervals<0)throw Error("time");if(e.change>0&&e.q>=e.cap)return e.q;return Math.max(0,Math.min(e.change>0?e.cap:2147483647,e.q+intervals*e.change));};
  const sync=(m,t)=>{for(let e of m.entries){e.q=stockAt(e,t);e.lastTick=Math.floor(t+1e-9);}};
  const travel=(a,b)=>{if(a===b)return {cost:0,time:0,hops:0};let z=d[markets[a].system][markets[b].system];return {cost:z.fuel*c.tariff,time:baseMinutes+1.5*z.hops,hops:z.hops};};
  function bestFrom(src,when,wallet,limit){
   let best=null,from=markets[src];
   for(let dest=0;dest<markets.length;dest++){if(dest===src)continue;let to=markets[dest],tr=travel(src,dest);if(policy==="localOnly"&&tr.hops||policy==="interOnly"&&!tr.hops||when+tr.time>limit+1e-8||tr.cost>=wallet)continue;
    for(let i=0;i<from.entries.length;i++){let e=from.entries[i],f=to.entries[i],q=stockAt(e,when),r=stockAt(f,when+tr.time);let n=Math.min(q,Math.floor(cargo/e.mass));let buy=0,sell=0;
     for(let j=1;j<=n;j++){buy+=price(e,q-j+1);if(buy+tr.cost>wallet)break;sell+=price(f,r+j);let net=sell-buy-tr.cost;if(net<=0)continue;let rate=net/tr.time;if(!best||rate>best.rate+1e-9||(Math.abs(rate-best.rate)<1e-9&&net>best.net))best={src,dest,i,qty:j,buy,sell,net,rate,...tr};}
    }
   }return best;
  }
  while(time<horizon-1e-8){
   let best=bestFrom(pos,time,cash,horizon),reposition=null;
   if(!best){let selected=null;for(let s=0;s<markets.length;s++){if(s===pos)continue;let tr=travel(pos,s);if(policy==="localOnly"&&tr.hops||time+tr.time>=horizon||cash<=tr.cost)continue;let next=bestFrom(s,time+tr.time,cash-tr.cost,horizon);if(!next||next.net<=tr.cost)continue;let rate=(next.net-tr.cost)/(tr.time+next.time);if(!selected||rate>selected.rate)selected={s,tr,next,rate};}
    if(selected){let {s,tr,next}=selected;cash-=tr.cost;fuelPaid+=tr.cost;time+=tr.time;pos=s;repositions++;best=next;}
   }
   if(!best){let dt=Math.min(1,horizon-time);time+=dt;idle+=dt;continue;}
   let from=markets[pos],to=markets[best.dest];sync(from,time);let e=from.entries[best.i];let buy=quote(e,e.q,best.qty,true);if(buy!==best.buy||cash<buy+best.cost)throw Error("purchase");cash-=buy+best.cost;bought+=buy;fuelPaid+=best.cost;e.q-=best.qty;time+=best.time;sync(to,time);let f=to.entries[best.i],sell=quote(f,f.q,best.qty,false);if(sell!==best.sell)throw Error("sale");f.q+=best.qty;cash+=sell;sold+=sell;pos=best.dest;moves++;local+=Number(best.hops===0);inter+=Number(best.hops>0);log.push({t:time,from:from.id,to:to.id,item:e.item,qty:best.qty,buy,sell,fuel:best.cost,cash});
  }
  if(cash!==2000+sold-bought-fuelPaid||cash<0)throw Error("wallet");
  return {config:c.id,policy,cargo,baseMinutes,horizon,cash,profit:cash-2000,rate:(cash-2000)/horizon,moves,local,inter,repositions,idle,bought,sold,fuelPaid,log};
 }
 let grid=[];for(let c of configs)for(let policy of ["localOnly","interOnly","mixed"]){let {log,...x}=run(c,policy,40,4,180);grid.push(x);}
 const target=12.9;
 const best=grid.filter(x=>x.policy==="localOnly").sort((a,b)=>Math.abs(a.rate-target)-Math.abs(b.rate-target))[0];
 const selected=configs.slice().sort((a,b)=>Math.abs(a.spread-configs.find(c=>c.id===best.config).spread)-Math.abs(b.spread-configs.find(c=>c.id===best.config).spread)).slice(0,3);
 let trades=[];for(let c of selected)for(let policy of ["localOnly","interOnly","mixed"])for(let cargo of [20,40,80])for(let base of [2,4])trades.push(run(c,policy,cargo,base,180));
 return {version:"v0.70",sourceRef:"fc3e964a4fe315a101c6e6f35a0f67fedc3ac71a",assumptions:"Exploratory sector 1 local price-spread sensitivity using exact v0.69 planet and route snapshots and identical dynamic market simulator. Preserve v0.64 common per-good base price and all stock dynamics, scale its integer scarcity premium by 0 to 1; round to integer. Compare optimized trading local/inter/mixed with 40 free cargo, 4-minute base leg, additional 1.5 min/hop, 180 active minutes, initial 2000 credits. Select three nearest spread scales around best local rate vs prior 12.9 cr/min reference; test cargo 20/40/80 and base 2/4 min. Reference is a calibration orientation, not a confirmed limit on skilled-player income. Actual trip duration, NPC transactions and availability not measured; no game changes.",checks,delivery,trades,grid,selected: selected.map(c=>c.spread),target};
}
fs.writeFileSync(path.join(__dirname,"sector1_market_spread_v0_70.json"),JSON.stringify(calculate(files),null,2)+"\n");
