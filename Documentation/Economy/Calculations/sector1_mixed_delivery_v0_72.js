const fs=require("fs"),path=require("path");
const names=["sector1_systems_source_v0_69.json","sector1_routes_source_v0_69.json","sector1_planets_solaria_v0_69.json","sector1_planets_frontier_point_v0_69.json","sector1_planets_helios_gate_v0_69.json","sector1_planets_new_horizon_v0_69.json","sector1_planets_vega_reach_v0_69.json","planet_mission_offers_source_v0_69.json","route_graph_source_snapshot_v0_31.json","market_profiles_actual_v0_63.json","market_items_actual_v0_63.json","market_candidate_scarcity_v0_64.json"];
const files=Object.fromEntries(names.map(n=>[n,JSON.parse(fs.readFileSync(path.join(__dirname,n),"utf8"))]));
function calculate(files){
 const system=files["sector1_systems_source_v0_69.json"].systems, routes=files["sector1_routes_source_v0_69.json"].routes, planets=Object.entries(files).filter(([k])=>k.startsWith("sector1_planets_")).flatMap(([,v])=>v.planets.map(p=>({...p,system:v.system}))).filter(p=>p.inhabited&&p.market);
 const old=files["route_graph_source_snapshot_v0_31.json"].edges, profiles=files["market_profiles_actual_v0_63.json"].profiles, items=files["market_items_actual_v0_63.json"].rows.filter(i=>i.unlock===1&&i.legal), candidates=files["market_candidate_scarcity_v0_64.json"].assetRows.filter(x=>x.level===1);
 const deflator=files["planet_mission_offers_source_v0_69.json"].delivery.deflator;
 if(system.length!==5||planets.length!==25||items.length!==3||routes.filter(r=>!r.locked).length!==4||deflator!==50)throw Error("coverage");
 let configs=[{id:"candidateSpread20",tariff:3,deflator:10,candidate:true,spread:.2}];
 function distances(c){
  let d={};for(let s of system){d[s.id]={};for(let t of system)d[s.id][t.id]={fuel:s===t?0:Infinity,hops:s===t?0:Infinity}}
  for(let r of routes.filter(x=>!x.locked)){let e=old.find(x=>x.id===r.id);if(!e||e.sourceFuel!==r.fuel[0])throw Error("fuel source");let f=c.candidate?e.candidateFuel:r.fuel[0];d[r.from][r.to]=d[r.to][r.from]={fuel:f,hops:1};}
  for(let k of system)for(let i of system)for(let j of system){let a=d[i.id][k.id],b=d[k.id][j.id],z=d[i.id][j.id],f=a.fuel+b.fuel,h=a.hops+b.hops;if(f<z.fuel||(f===z.fuel&&h<z.hops))d[i.id][j.id]={fuel:f,hops:h};}
  return d;
 }
 const median=a=>{a=a.slice().sort((x,y)=>x-y);return (a[Math.floor((a.length-1)/2)]+a[Math.floor(a.length/2)])/2};
 const mean=a=>a.reduce((s,x)=>s+x,0)/a.length;
 let delivery=[];for(let c of configs){let d=distances(c);for(let src of system){let targets=planets.filter(p=>p.system!==src.id).map(p=>{let {fuel,hops}=d[src.id][p.system],gross=Math.ceil(fuel*c.deflator);return {target:p.id,system:p.system,hops,fuel,gross,netOneWay:gross-fuel*c.tariff,netReturn:gross-2*fuel*c.tariff}});let unlock=routes.some(r=>r.locked&&(r.from===src.id||r.to===src.id));if(targets.length!==20)throw Error("delivery targets");delivery.push({config:c.id,source:src.id,targets:targets.length,offerProbabilityWithoutRecon:1/(1+Number(unlock)),offerProbabilityWithRecon:1/(2+Number(unlock)),fuelMin:Math.min(...targets.map(x=>x.fuel)),fuelMedian:median(targets.map(x=>x.fuel)),fuelMax:Math.max(...targets.map(x=>x.fuel)),grossMean:mean(targets.map(x=>x.gross)),returnNetMean:mean(targets.map(x=>x.netReturn)),oneWayNetMean:mean(targets.map(x=>x.netOneWay)),oneWayRateMean:mean(targets.map(x=>x.netOneWay/(2+1.5*x.hops))),returnRateMean:mean(targets.map(x=>x.netReturn/(4+3*x.hops))),rows:targets});}}
 function marketEntries(c,p){let prof=profiles.find(x=>x.id===p.market),level=prof.rows.find(x=>x.level===1);if(level.interval!==60)throw Error("interval");return items.map(it=>{let e=level.entries.find(x=>x.guid===it.guid),a=candidates.find(x=>x.profile===p.market&&x.item===it.id);if(!e||!a||a.quantity!==e.quantity||a.maximumStock!==e.cap||a.stockChange!==e.change)throw Error("candidate input");return {item:it.id,mass:it.mass,base:c.candidate?a.basePrice:e.basic,max:c.candidate?a.basePrice+Math.round((a.maximumPrice-a.basePrice)*c.spread):e.max,cap:e.cap,change:e.change,quantity:e.quantity};});}
 const price=(e,q)=>e.base+Math.floor((2*(e.max-e.base)*(e.cap-Math.max(0,Math.min(e.cap,q)))+e.cap)/(2*e.cap));
 const quote=(e,q,n,buy)=>{if(buy&&n>q)throw Error("stock");let v=0;for(let i=1;i<=n;i++)v+=price(e,buy?q-i+1:q+i);return v;};
 let checks=0;for(let c of configs)for(let p of planets)for(let e of marketEntries(c,p))for(let q of [1,10,e.cap,e.cap+10])for(let n of [1,Math.min(q,7)]){if(quote(e,q,n,true)!==quote(e,q-n,n,false))throw Error("reversal");checks++;}

 function run(c,policy,cargo,baseMinutes,horizon,seed,recon){
  let d=distances(c),markets=planets.map(p=>({...p,entries:marketEntries(c,p).map(e=>({...e,q:e.quantity,lastTick:0}))})),pos=markets.findIndex(p=>p.id==="planet_solaria_hub_01"),time=0,cash=2000,bought=0,sold=0,fuelPaid=0,moves=0,local=0,inter=0,repositions=0,idle=0,missionIncome=0,missions=0,missionTrades=0,offerDraws=0,deliveryOffers=0,log=[];
  let z=Math.imul(seed+123457,2654435761)>>>0;const rand=()=>{z=(Math.imul(z,1664525)+1013904223)>>>0;return z/4294967296};
  // All eight equally weighted cargo choices resolved at source SHA. No trade-market level restriction in cargo selector.
  const cargoOptions=[["item_electronics_01",2],["item_food_01",1],["item_fuel_cells_01",1],["item_industrial_parts_01",1],["item_luxury_goods_01",2],["item_medicine_01",1],["item_ore_01",2],["item_tech_components_01",1]];
  let offers=new Map();
  const offerAt=idx=>{if(offers.has(idx))return offers.get(idx);let p=markets[idx],n=1+Number(recon)+Number(routes.some(r=>r.locked&&(r.from===p.system||r.to===p.system)));let draw=rand();offerDraws++;let o=null;if(draw<1/n){let dests=markets.map((x,j)=>({x,j})).filter(y=>y.x.system!==p.system),target=dests[Math.floor(rand()*dests.length)].j,it=cargoOptions[Math.floor(rand()*cargoOptions.length)],qty=1+Math.floor(rand()*Math.min(999,Math.floor(cargo/it[1])));o={target,item:it[0],qty,volume:qty*it[1]};deliveryOffers++;}offers.set(idx,o);return o;};
  const stockAt=(e,t)=>{let intervals=Math.floor(t+1e-9)-e.lastTick;if(intervals<0)throw Error("time");if(e.change>0&&e.q>=e.cap)return e.q;return Math.max(0,Math.min(e.change>0?e.cap:2147483647,e.q+intervals*e.change));};
  const sync=(m,t)=>{for(let e of m.entries){e.q=stockAt(e,t);e.lastTick=Math.floor(t+1e-9);}};
  const travel=(a,b)=>{if(a===b)return {cost:0,time:0,hops:0,fuel:0};let q=d[markets[a].system][markets[b].system];return {cost:q.fuel*c.tariff,time:baseMinutes+1.5*q.hops,hops:q.hops,fuel:q.fuel};};
  function bestFrom(src,when,wallet,limit,mission){
   let best=null,from=markets[src];
   for(let dest=0;dest<markets.length;dest++){if(dest===src||mission&&dest!==mission.target)continue;let to=markets[dest],tr=travel(src,dest),extra=mission?1:0,dt=tr.time+extra;if(when+dt>limit+1e-8||tr.cost>wallet)continue;let reward=mission?Math.ceil(tr.fuel*c.deflator):0;
    function consider(i,qty,buy,sell){let net=sell-buy-tr.cost+reward;if(net<=0)return;let rate=net/dt;if(!best||rate>best.rate+1e-9||(Math.abs(rate-best.rate)<1e-9&&net>best.net))best={src,dest,i,qty,buy,sell,net,rate,cost:tr.cost,hops:tr.hops,time:dt,reward,mission};}
    if(mission)consider(-1,0,0,0);
    if(policy==="deliveryOnly")continue;
    for(let i=0;i<from.entries.length;i++){let e=from.entries[i],f=to.entries[i],q=stockAt(e,when),r=stockAt(f,when+dt);let n=Math.min(q,Math.floor((cargo-(mission?.volume??0))/e.mass));let buy=0,sell=0;
     for(let j=1;j<=n;j++){buy+=price(e,q-j+1);if(buy+tr.cost>wallet)break;sell+=price(f,r+j);consider(i,j,buy,sell);}
    }
   }return best;
  }
  while(time<horizon-1e-8){
   let o=policy==="tradeOnly"?null:offerAt(pos);
   let best=policy==="deliveryOnly"?null:bestFrom(pos,time,cash,horizon,null),mission=o?bestFrom(pos,time,cash,horizon,o):null;
   if(mission&&(!best||mission.rate>=best.rate))best=mission;
   if(!best){
    // No remote unobserved mission inspection. First prefer a known usable delivery, then a nearby unvisited planet.
    let p=markets.map((m,i)=>({i,tr:travel(pos,i),offer:offers.get(i),seen:offers.has(i)})).filter(x=>x.i!==pos&&x.tr.cost<=cash&&time+x.tr.time<horizon);
    let known=p.filter(x=>x.offer&&bestFrom(x.i,time+x.tr.time,cash-x.tr.cost,horizon,x.offer)).sort((a,b)=>a.tr.time-b.tr.time||a.tr.cost-b.tr.cost);
    let unknown=p.filter(x=>!x.seen).sort((a,b)=>a.tr.time-b.tr.time||a.tr.cost-b.tr.cost);
    let next=policy==="tradeOnly"?null:known[0]??unknown[0];
    if(next){cash-=next.tr.cost;fuelPaid+=next.tr.cost;time+=next.tr.time;pos=next.i;repositions++;continue;}
    let dt=Math.min(1,horizon-time);time+=dt;idle+=dt;continue;
   }
   let from=markets[pos],to=markets[best.dest],e=best.qty?from.entries[best.i]:null,buy=0,sell=0;if(best.mission){if(best.mission.volume+(e?best.qty*e.mass:0)>cargo)throw Error("cargo");offers.delete(pos);}
   sync(from,time);if(e){buy=quote(e,e.q,best.qty,true);if(buy!==best.buy)throw Error("buy");e.q-=best.qty;}
   if(cash<buy+best.cost)throw Error("wallet");cash-=buy+best.cost;bought+=buy;fuelPaid+=best.cost;time+=best.time;sync(to,time);
   if(e){let f=to.entries[best.i];sell=quote(f,f.q,best.qty,false);if(sell!==best.sell)throw Error("sell");f.q+=best.qty;}
   cash+=sell+best.reward;sold+=sell;missionIncome+=best.reward;pos=best.dest;moves++;local+=Number(best.hops===0);inter+=Number(best.hops>0);missions+=Number(!!best.mission);missionTrades+=Number(!!best.mission&&best.qty>0);
   log.push({t:time,from:from.id,to:to.id,ordinary:e?.item??null,qty:best.qty,missionCargo:best.mission??null,buy,sell,fuel:best.cost,reward:best.reward,cash});
  }
  if(cash!==2000+sold+missionIncome-bought-fuelPaid||cash<0)throw Error("ledger");
  return {config:c.id,policy,cargo,baseMinutes,horizon,seed,recon,cash,profit:cash-2000,rate:(cash-2000)/horizon,moves,local,inter,repositions,idle,bought,sold,fuelPaid,missionIncome,missions,missionTrades,offerDraws,deliveryOffers,log};
 }
 let trades=[];for(let c of configs){trades.push(run(c,"tradeOnly",40,4,180,1,false));for(let recon of [false,true])for(let policy of ["deliveryOnly","mixed"])for(let seed=1000;seed<1064;seed++)trades.push(run(c,policy,40,4,180,seed,recon));}
 let summary=[];for(let c of configs)for(let recon of [false,true])for(let policy of ["deliveryOnly","mixed"]){let a=trades.filter(x=>x.config===c.id&&x.recon===recon&&x.policy===policy);summary.push({config:c.id,recon,policy,n:a.length,medianRate:median(a.map(x=>x.rate)),minRate:Math.min(...a.map(x=>x.rate)),maxRate:Math.max(...a.map(x=>x.rate)),medianMissions:median(a.map(x=>x.missions)),medianMixedMissionTrades:median(a.map(x=>x.missionTrades)),medianInter:median(a.map(x=>x.inter)),medianIdle:median(a.map(x=>x.idle))});}
 return {version:"v0.72",sourceRef:"fc3e964a4fe315a101c6e6f35a0f67fedc3ac71a",assumptions:"Conditional peaceful S01 mixed-delivery model, candidate v0.70 spread .2, 40 free cargo, 4-min base leg +1.5 min per hop +1 min for mission service, 180 active minutes, initial 2000 credits. Eight equal-weight cargo options and masses resolved from source ref (fuel cells GUID 38f03f17eab5743eaad34c18070ada8e, asset eb3c5a8d47e47b6f7b386685db3d1e50290127ff); grant tagged mission cargo at acceptance, consume at destination, ordinary trade uses remaining free cargo. Delivery target uniform over twenty other inhabited planets. Cached non-delivery offers not rerolled; accepted delivery clears source. All five systems discovered/noncaptured; recon availability absent or present everywhere is a sensitivity, not measured; route unlock eligible only at locked route endpoints, no route-upgrade candidates within tree. No war, offline effects, NPC trades, equipment purchases, cargo loss, route development or actual tank/refuel availability. Trading decisions assume perfect market forecasts but remote mission offers not inspected; only known or unvisited source chosen when no direct move profitable. 64 mixed-initial-state seeded histories per recon/policy, 256 total plus deterministic trade-only benchmark. v0.71 consecutive small seeds produced clustered first RNG draws; mixed initial states correct this sampling limitation. Full logs retained for one seed per group and trade-only benchmark, summary rows for all histories; model not actual runtime or proof of income. No Unity changes.",checks,delivery,summary,trades:trades.map(x=>{if(x.policy==="tradeOnly"||x.seed===1000)return x;const {log,...rest}=x;return rest;})};
}
fs.writeFileSync(path.join(__dirname,"sector1_mixed_delivery_v0_72.json"),JSON.stringify(calculate(files),null,2)+"\n");
