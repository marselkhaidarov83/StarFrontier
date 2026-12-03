const fs=require("fs"),path=require("path");
const names=["campaign_kit_resale_v0_80.json","post_death_repair_snapshot_v0_8.json"];
const files=Object.fromEntries(names.map(n=>[n,JSON.parse(fs.readFileSync(path.join(__dirname,n),"utf8"))]));
function calculate(files,currentTariff){
 const plans=files["campaign_kit_resale_v0_80.json"].kitPlans,health=files["post_death_repair_snapshot_v0_8.json"].rows;
 const prices=plans.bulk0.levels.map(x=>x.transactions.find(t=>t.kind==="hull").buy);
 let rows=[];
 for(let i=0;i<10;i++){let p=prices[i],max=health[i].representativeHull;
  for(let condition of [.25,.5,.75])for(let tariff of [1,currentTariff]){
   const durability=Math.round(max*condition),sale=Math.max(1,Math.round(p*durability/max)),repair=(max-durability)*tariff,netAfterRepair=p-repair,optimal=Math.max(sale,netAfterRepair);
   rows.push({level:i+1,price:p,capacity:max,condition,durability,tariff,sale,repair,netAfterRepair,optimal,increment:optimal-sale,breakEvenUnit:(p-sale)/(max-durability)});
  }
 }
 let totals=[];for(let condition of [.25,.5,.75])for(let tariff of [1,currentTariff]){
  let selected=rows.filter(x=>x.level>=2&&x.level<=9&&x.condition===condition&&x.tariff===tariff);
  let increment=selected.reduce((a,b)=>a+b.increment,0),plan=plans["sequence"+Math.round(condition*100)];
  // Replace only hull resale estimate; exact old condition is rounded to integer durability.
  let correction=selected.reduce((a,b)=>a+b.optimal-Math.round(b.price*condition),0);
  totals.push({condition,tariff,increment,priorKitNet:plan.netKit,kitNetWithOptimalHullRepair:plan.netKit-correction});
 }
 return {version:"v0.81",sourceRef:"134c4fa9ba95b935926611d5269b3da4b0b73b6e",currentTariff,assumptions:"Candidate hull prices v0.80 and representative hull capacity v0.8; not current hull prices or measured instances. HangarService.Repair.cs supports active and stored hull repair; MarketEconomyRules rounds sale to integer from condition. Compare direct sale versus paid full repair then sale, no partial repair, no repair droid, no duration or liquidity guarantee, no module repair extrapolation. For L2-9 only, estimate net kit expenditure after optimal hull decision, retaining v0.80 module resale. Tariff 1 is previous candidate, 25 current item asset. This is a sensitivity, not new price rule.",rows,totals};
}
const currentTariff=Number(fs.readFileSync(path.join(__dirname,"../../../Assets/_Project/Content/Configs/Market/Items/item_repair_01.asset"),"utf8").match(/^  basePrice: (\d+)$/m)[1]);
fs.writeFileSync(path.join(__dirname,"hull_repair_resale_v0_81.json"),JSON.stringify(calculate(files,currentTariff),null,2)+"\n");
