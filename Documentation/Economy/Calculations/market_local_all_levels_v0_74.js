const fs=require("fs"),path=require("path");
const names=["market_candidate_scarcity_v0_64.json","market_profiles_actual_v0_63.json","market_items_actual_v0_63.json","sector1_planets_solaria_v0_69.json"];
const files=Object.fromEntries(names.map(n=>[n,JSON.parse(fs.readFileSync(path.join(__dirname,n),"utf8"))]));
function calculate(files){
 const c=files["market_candidate_scarcity_v0_64.json"],p=files["market_profiles_actual_v0_63.json"].profiles,items=files["market_items_actual_v0_63.json"].rows,planets=files["sector1_planets_solaria_v0_69.json"].planets.filter(x=>x.inhabited&&x.market);
 const price=(e,q)=>e.base+Math.floor((2*(e.max-e.base)*(e.cap-Math.max(0,Math.min(e.cap,q)))+e.cap)/(2*e.cap));
 const quote=(e,q,n,buy)=>{let v=0;for(let i=1;i<=n;i++)v+=price(e,buy?q-i+1:q+i);return v};
 const floor=new Map(),assetRows=[],levels=[];let checks=0,evaluations=0,previousRate=0;
 function build(l,scale){return c.assetRows.filter(r=>r.level===l).map(r=>{let it=items.find(i=>i.id===r.item),pr=p.find(x=>x.id===r.profile).rows.find(x=>x.level===l),e=pr.entries.find(e=>e.guid===it.guid);if(pr.interval!==60||e.quantity!==r.quantity||e.change!==r.stockChange||e.cap!==r.maximumStock)throw Error("source mismatch");let max=Math.max(floor.get(r.item)||0,r.basePrice+Math.round((r.maximumPrice-r.basePrice)*scale));return {...r,maximumPrice:max,scale,mass:it.mass,legal:it.legal};})}
 function run(rows,cargo,wallet,dt=4,horizon=180){
  let markets=planets.map(p=>({id:p.id,entries:rows.filter(r=>r.profile===p.market&&r.unlock<=r.level&&r.legal).map(r=>({item:r.item,mass:r.mass,base:r.basePrice,max:r.maximumPrice,cap:r.maximumStock,change:r.stockChange,q:r.quantity,tick:0}))})),pos=markets.findIndex(p=>p.id==="planet_solaria_hub_01"),time=0,cash=wallet,buyTotal=0,sellTotal=0,moves=0,idle=0,byItem={};
  const stock=(e,t)=>{let d=Math.floor(t+1e-9)-e.tick;if(d<0)throw Error("time");return e.change>0&&e.q>=e.cap?e.q:Math.max(0,Math.min(e.change>0?e.cap:2147483647,e.q+d*e.change))};
  const sync=(m,t)=>{for(let e of m.entries){e.q=stock(e,t);e.tick=Math.floor(t+1e-9)}};
  while(time+dt<=horizon+1e-9){
   let best=null,from=markets[pos];
   for(let j=0;j<markets.length;j++){if(j===pos)continue;let to=markets[j];for(let i=0;i<from.entries.length;i++){let e=from.entries[i],f=to.entries[i],q=stock(e,time),r=stock(f,time+dt),limit=Math.min(q,Math.floor(cargo/e.mass));let buy=0,sell=0;for(let n=1;n<=limit;n++){buy+=price(e,q-n+1);if(buy>cash)break;sell+=price(f,r+n);let net=sell-buy;if(net>0&&(!best||net>best.net))best={j,i,n,buy,sell,net}}}}
   if(!best){time+=Math.min(1,horizon-time);idle++;continue}
   sync(from,time);let e=from.entries[best.i];if(quote(e,e.q,best.n,true)!==best.buy||cash<best.buy)throw Error("buy");e.q-=best.n;cash-=best.buy;buyTotal+=best.buy;time+=dt;let to=markets[best.j];sync(to,time);let f=to.entries[best.i];if(quote(f,f.q,best.n,false)!==best.sell)throw Error("sell");f.q+=best.n;cash+=best.sell;sellTotal+=best.sell;pos=best.j;moves++;byItem[e.item]=(byItem[e.item]||0)+best.net;
  }
  if(cash!==wallet+sellTotal-buyTotal||cash<0)throw Error("wallet");
  return {cargo,wallet,dt,horizon,rate:(cash-wallet)/horizon,profit:cash-wallet,moves,idle,byItem};
 }
 for(let l=1;l<=10;l++){
  let target=c.byLevel[l-1].target,grid=[];
  for(let i=0;i<=20;i++){let scale=i/20,rows=build(l,scale),r=run(rows,40,20000);grid.push({scale,rate:r.rate,moves:r.moves});evaluations++}
  // L1 keep v0.72 exact candidate, later use nearest reference under monotone integer price floor.
  let selected=l===1?grid.find(x=>x.scale===.2):grid.slice().sort((a,b)=>Math.abs(a.rate-target)-Math.abs(b.rate-target)||a.scale-b.scale)[0],rows=build(l,selected.scale);
  const initial=selected.rate;
  const score=rate=>Math.abs(rate-target)+4*Math.max(0,previousRate-rate);
  let bestRate=selected.rate,history=[];
  if(l>1)for(let pass=0;pass<4;pass++){
    let best=null;
    for(let it of items.filter(x=>x.unlock<=l)){
      const old=rows.find(x=>x.item===it.id).maximumPrice,lo=Math.max(floor.get(it.id)||0,rows.find(x=>x.item===it.id).basePrice),hi=c.assetRows.find(x=>x.item===it.id&&x.level===l).maximumPrice;
      for(let delta of [-2,-1,1,2]){let value=old+delta;if(value<lo||value>hi)continue;let rr=rows.map(x=>x.item===it.id?{...x,maximumPrice:value}:x);let r=run(rr,40,20000);evaluations++;if(score(r.rate)+1e-8<score(bestRate)&&(!best||score(r.rate)<score(best.rate)))best={rr,rate:r.rate,item:it.id,from:old,to:value};}
    }
    if(!best)break;rows=best.rr;bestRate=best.rate;history.push({item:best.item,from:best.from,to:best.to,rate:best.rate});
  }
  selected={...selected,gridRate:initial,rate:bestRate,adjustments:history};previousRate=bestRate;
  for(let r of rows){let e={base:r.basePrice,max:r.maximumPrice,cap:r.maximumStock};if(e.max<e.base||e.max<(floor.get(r.item)||0))throw Error("price floor");for(let q of [1,10,e.cap,e.cap+10])for(let n of [1,Math.min(7,q)]){if(quote(e,q,n,true)!==quote(e,q-n,n,false))throw Error("roundtrip");checks++}}
  for(let it of items){let rr=rows.filter(x=>x.item===it.id);if(new Set(rr.map(x=>x.basePrice)).size!==1||new Set(rr.map(x=>x.maximumPrice)).size!==1)throw Error("common prices");floor.set(it.id,rr[0].maximumPrice)}
  let sensitivity=[];for(let cargo of [20,40,80])for(let wallet of [2000,20000])for(let dt of [2,4])sensitivity.push(run(rows,cargo,wallet,dt));
  assetRows.push(...rows);levels.push({level:l,target,selected,grid,sensitivity});evaluations+=sensitivity.length;
 }
 return {version:"v0.74",sourceRef:"bda7d3bf4f924e745d24a05d5db9cb38e4f9bc8f",assumptions:"All ten market levels on the same five verified Solaria planet markets; MarketLevel is global research TradeNewGoods, not physical sector. Fresh configured stock per level, not a transition of a saved market; no NPC trades or offline progression. Optimistic local trade policy with perfect price prediction, no empty reposition, no fuel, assumed 2/4 min per leg. 180 active minutes; grid reference 40 free cargo and 20000 credits; L1 preserves .20 v0.72, L2-L10 nearest existing target with common integer monotone maximum-price floor, followed by up to four greedy per-item integer adjustments (1 or 2 credits) respecting source v0.64 upper bound and previous level floor; penalize decreasing calibrated local income. This is a fitted benchmark, not independent validation. No actual player income claims or approved changes.",checks,evaluations,levels,assetRows};
}
fs.writeFileSync(path.join(__dirname,"market_local_all_levels_v0_74.json"),JSON.stringify(calculate(files),null,2)+"\n");
