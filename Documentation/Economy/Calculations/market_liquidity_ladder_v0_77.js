const fs=require("fs"),path=require("path");
const names=["market_candidate_scarcity_v0_64.json","market_profiles_actual_v0_63.json","market_items_actual_v0_63.json","sector1_planets_solaria_v0_69.json","market_local_all_levels_v0_74.json"];
const files=Object.fromEntries(names.map(n=>[n,JSON.parse(fs.readFileSync(path.join(__dirname,n),"utf8"))]));
function calculate(files){
 const c=files["market_candidate_scarcity_v0_64.json"],p=files["market_profiles_actual_v0_63.json"].profiles,items=files["market_items_actual_v0_63.json"].rows,planets=files["sector1_planets_solaria_v0_69.json"].planets.filter(x=>x.inhabited&&x.market);
 const price=(e,q)=>e.base+Math.floor((2*(e.max-e.base)*(e.cap-Math.max(0,Math.min(e.cap,q)))+e.cap)/(2*e.cap));
 const quote=(e,q,n,buy)=>{let v=0;for(let i=1;i<=n;i++)v+=price(e,buy?q-i+1:q+i);return v};
 const floor=new Map(),assetRows=[];let checks=0,evaluations=0,previousRate=0;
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
 const source=files["market_local_all_levels_v0_74.json"];let levels=[];
 for(let l=1;l<=10;l++){let rows=source.assetRows.filter(r=>r.level===l);let tiers=[];for(let wallet of [0,20,50,100,200,500,1000,2000,5000,10000,20000]){let short=run(rows,40,wallet,4,4),medium=run(rows,40,wallet,4,20),long=run(rows,40,wallet,4,180);tiers.push({wallet,firstRate:short.rate,mediumRate:medium.rate,longRate:long.rate,firstProfit:short.profit,mediumProfit:medium.profit,longProfit:long.profit});}levels.push({level:l,tiers});}
 return {version:"v0.77",sourceRef:"00cbc6723781134629a3df44ca0531e3a49fccfc",assumptions:"v0.74 fixed prices, exact five Solaria planet market profiles; 40 free cargo, 4 min assumed per local leg, fresh initial stock and Solaria hub starting position in every sample, no reposition, no fuel, no NPC trades. 11 starting wallet tiers, three horizons per tier (4/20/180 active min), 330 deterministic sensitivity runs. Long-horizon income compounds credit reinvestment, not instantaneous guaranteed net. This is diagnostic, not approved rates.",levels};
}
fs.writeFileSync(path.join(__dirname,"market_liquidity_ladder_v0_77.json"),JSON.stringify(calculate(files))+"\n");
