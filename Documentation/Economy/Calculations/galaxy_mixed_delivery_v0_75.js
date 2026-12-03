const fs=require("fs"),path=require("path");
const names=["galaxy_market_inventory_v0_75.json","sector1_routes_source_v0_69.json","market_local_all_levels_v0_74.json","market_items_actual_v0_63.json"];
const files=Object.fromEntries(names.map(n=>[n,JSON.parse(fs.readFileSync(path.join(__dirname,n),"utf8"))]));
function calculateLevel(files,L){
 const inv=files["galaxy_market_inventory_v0_75.json"], system=inv.systems.filter(x=>x.sector<=L), ids=new Set(system.map(x=>x.id)), routes=inv.edges.filter(x=>ids.has(x.from)&&ids.has(x.to)), locked=files["sector1_routes_source_v0_69.json"].routes.filter(x=>x.locked), planets=system.flatMap(s=>s.markets.map(p=>({id:p.id,system:s.id,market:p.profile})));
 const items=files["market_items_actual_v0_63.json"].rows.filter(i=>i.unlock<=L&&i.legal), candidates=files["market_local_all_levels_v0_74.json"].assetRows.filter(x=>x.level===L);
 const configs=[{id:"v74",tariff:3,deflator:10,candidate:true}];
 if(routes.length!==system.length-1||planets.length!==system.length*5||items.length!==L+2)throw Error("coverage "+L);
 function distances(c){
  let d={};for(let s of system){d[s.id]={};for(let t of system)d[s.id][t.id]={fuel:s===t?0:Infinity,hops:s===t?0:Infinity}}
  for(let r of routes){let f=r.candidateFuel;d[r.from][r.to]=d[r.to][r.from]={fuel:f,hops:1};}
  for(let k of system)for(let i of system)for(let j of system){let a=d[i.id][k.id],b=d[k.id][j.id],z=d[i.id][j.id],f=a.fuel+b.fuel,h=a.hops+b.hops;if(f<z.fuel||(f===z.fuel&&h<z.hops))d[i.id][j.id]={fuel:f,hops:h};}
  return d;
 }
 const median=a=>{a=a.slice().sort((x,y)=>x-y);return (a[Math.floor((a.length-1)/2)]+a[Math.floor(a.length/2)])/2};
 const mean=a=>a.reduce((s,x)=>s+x,0)/a.length;
 let delivery=[];for(let c of configs){let d=distances(c);for(let src of system){let targets=planets.filter(p=>p.system!==src.id).map(p=>{let {fuel,hops}=d[src.id][p.system];if(!Number.isFinite(fuel))throw Error("disconnected");let gross=Math.ceil(fuel*c.deflator);return {hops,fuel,gross,net:gross-fuel*c.tariff,rate:(gross-fuel*c.tariff)/(5+1.5*hops)};});delivery.push({source:src.id,sector:src.sector,targets:targets.length,fuelMedian:median(targets.map(x=>x.fuel)),fuelMax:Math.max(...targets.map(x=>x.fuel)),rateMedian:median(targets.map(x=>x.rate)),rateMax:Math.max(...targets.map(x=>x.rate))});}}
 function marketEntries(c,p){return items.map(it=>{let a=candidates.find(x=>x.profile===p.market&&x.item===it.id);if(!a)throw Error("market input");return {item:it.id,mass:it.mass,base:a.basePrice,max:a.maximumPrice,cap:a.maximumStock,change:a.stockChange,quantity:a.quantity};});}
 const price=(e,q)=>e.base+Math.floor((2*(e.max-e.base)*(e.cap-Math.max(0,Math.min(e.cap,q)))+e.cap)/(2*e.cap));
 const quote=(e,q,n,buy)=>{if(buy&&n>q)throw Error("stock");let v=0;for(let i=1;i<=n;i++)v+=price(e,buy?q-i+1:q+i);return v;};
 let checks=0;for(let c of configs)for(let p of planets)for(let e of marketEntries(c,p))for(let q of [1,10,e.cap,e.cap+10])for(let n of [1,Math.min(q,7)]){if(quote(e,q,n,true)!==quote(e,q-n,n,false))throw Error("reversal");checks++;}

 function run(c,policy,cargo,baseMinutes,horizon,seed,recon,initialWallet){
  let d=distances(c),markets=planets.map(p=>({...p,entries:marketEntries(c,p).map(e=>({...e,q:e.quantity,lastTick:0}))})),pos=markets.findIndex(p=>p.id==="planet_solaria_hub_01"),time=0,cash=initialWallet,bought=0,sold=0,fuelPaid=0,moves=0,local=0,inter=0,repositions=0,idle=0,missionIncome=0,missions=0,missionTrades=0,offerDraws=0,deliveryOffers=0,log=[];
  let z=Math.imul(seed+123457,2654435761)>>>0;const rand=()=>{z=(Math.imul(z,1664525)+1013904223)>>>0;return z/4294967296};
  // All eight equally weighted cargo choices resolved at source SHA. No trade-market level restriction in cargo selector.
  const cargoOptions=[["item_electronics_01",2],["item_food_01",1],["item_fuel_cells_01",1],["item_industrial_parts_01",1],["item_luxury_goods_01",2],["item_medicine_01",1],["item_ore_01",2],["item_tech_components_01",1]];
  let offers=new Map();
  const offerAt=idx=>{if(offers.has(idx))return offers.get(idx);let p=markets[idx],n=1+Number(recon)+Number(locked.some(r=>r.from===p.system||r.to===p.system)||!p.system.startsWith("s01_"));let draw=rand();offerDraws++;let o=null;if(draw<1/n){let dests=markets.map((x,j)=>({x,j})).filter(y=>y.x.system!==p.system),target=dests[Math.floor(rand()*dests.length)].j,it=cargoOptions[Math.floor(rand()*cargoOptions.length)],qty=1+Math.floor(rand()*Math.min(999,Math.floor(cargo/it[1])));o={target,item:it[0],qty,volume:qty*it[1]};deliveryOffers++;}offers.set(idx,o);return o;};
  const stockAt=(e,t)=>{let intervals=Math.floor(t+1e-9)-e.lastTick;if(intervals<0)throw Error("time");if(e.change>0&&e.q>=e.cap)return e.q;return Math.max(0,Math.min(e.change>0?e.cap:2147483647,e.q+intervals*e.change));};
  const sync=(m,t)=>{for(let e of m.entries){e.q=stockAt(e,t);e.lastTick=Math.floor(t+1e-9);}};
  const travel=(a,b)=>{if(a===b)return {cost:0,time:0,hops:0,fuel:0};let q=d[markets[a].system][markets[b].system];return {cost:q.fuel*c.tariff,time:baseMinutes+1.5*q.hops,hops:q.hops,fuel:q.fuel};};
  function bestFrom(src,when,wallet,limit,mission){
   let best=null,from=markets[src];
   for(let dest=0;dest<markets.length;dest++){if(dest===src||mission&&dest!==mission.target||!mission&&markets[dest].system!==from.system)continue;let to=markets[dest],tr=travel(src,dest),extra=mission?1:0,dt=tr.time+extra;if(when+dt>limit+1e-8||tr.cost>wallet)continue;let reward=mission?Math.ceil(tr.fuel*c.deflator):0;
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
  if(cash!==initialWallet+sold+missionIncome-bought-fuelPaid||cash<0)throw Error("ledger");
  return {config:c.id,policy,cargo,baseMinutes,horizon,seed,recon,initialWallet,cash,profit:cash-initialWallet,rate:(cash-initialWallet)/horizon,moves,local,inter,repositions,idle,bought,sold,fuelPaid,missionIncome,missions,missionTrades,offerDraws,deliveryOffers,log};
 }
 let trades=[];for(let c of configs){for(let recon of [false,true])for(let policy of ["deliveryOnly","mixed"])for(let seed=1000;seed<1016;seed++)trades.push(run(c,policy,40,4,180,seed,recon,L===1?2000:20000));}
 let summary=[];for(let c of configs)for(let recon of [false,true])for(let policy of ["deliveryOnly","mixed"]){let a=trades.filter(x=>x.config===c.id&&x.recon===recon&&x.policy===policy);summary.push({recon,policy,n:a.length,medianRate:median(a.map(x=>x.rate)),minRate:Math.min(...a.map(x=>x.rate)),maxRate:Math.max(...a.map(x=>x.rate)),medianMissions:median(a.map(x=>x.missions)),medianMixedMissionTrades:median(a.map(x=>x.missionTrades)),medianInter:median(a.map(x=>x.inter)),medianIdle:median(a.map(x=>x.idle))});}
 return {level:L,systems:system.length,planets:planets.length,checks,delivery,summary,trades:trades.map(({log,...x})=>x)};
}
function calculate(files){return {version:"v0.75",sourceRef:"9a6120c592d5b9d16e6dd027424576eedd69daa3",assumptions:"Conservative 50-edge tree (source blobs matched); all systems through L assumed discovered, peaceful, and accessible. Exact market membership S01 only; 230 later planet profiles inferred from verified filenames, not GUID validated. Research and sector both L in this scenario, not a game rule. For outside S01 assume one competing route mission; S01 uses verified locked endpoints, recon availability 0 or 1 globally. Delivery targets uniform all other available planets, cargo shared, actual one-way travel cost at candidate tariff, perfect price forecast, ordinary trade limited to local destinations (or combined mission destination), cached offers, no reroll, no NPC trades, no offline, no measured time, no per-hop tank/refuel constraint, no war. 40 free cargo, 2000 credits at L1/20000 later, 4 min base +1.5 per hop +1 mission service, 180 minutes, 16 seeds per group, 640 histories. Later levels are conditional sensitivity, not verified actual runtime or approved economy.",levels:Array.from({length:10},(_,i)=>calculateLevel(files,i+1))};}
fs.writeFileSync(path.join(__dirname,"galaxy_mixed_delivery_v0_75.json"),JSON.stringify(calculate(files))+"\n");
