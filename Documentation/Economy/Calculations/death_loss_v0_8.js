/* Exact equipment-loss distribution. No Unity mutations; credit prices provisional.
 * Protected cash-purchase instances are excluded before all draws (ECO-087).
 */
const fs=require('fs');const path=require('path');
const inputs=require('./death_loss_inputs_v0_8.json');
const integer=require('./integer_profile_snapshot_v0_2.json');
const source=require('./loot_source_snapshot_v0_3.json');
const garrisons=require('./level_garrisons_snapshot_v0_7.json');

function countDistribution(n,p){
    if(n===0)return {zero:1,one:0,two:0};
    const zero=(1-p)**n,one=n*p*(1-p)**(n-1);
    return {zero,one,two:Math.max(0,1-zero-one)};
}
function fitProbability(n,targetFraction=inputs.targetLossFractionOfEligibleValue){
    if(n===0)return 0;
    const expected=Math.min(targetFraction*n,inputs.maximumExpectedInstalledLostCount);
    let low=0,high=1;
    for(let i=0;i<60;i++){
        const p=(low+high)/2,d=countDistribution(n,p);
        if(d.one+2*d.two<expected)low=p;else high=p;
    }
    return (low+high)/2;
}
function enumerate(items,{lossReduction=0}={}){
    if(items.some(x=>!x.instanceId||!Number.isFinite(x.price)||x.price<0))throw new Error('Invalid item');
    if(new Set(items.map(x=>x.instanceId)).size!==items.length)throw new Error('Duplicate instance identity');
    if(lossReduction<0||lossReduction>1)throw new Error('Invalid reduction');
    const eligible=items.filter(item=>item.acquisition!=='real-money');
    const p=fitProbability(eligible.length,inputs.targetLossFractionOfEligibleValue*(1-lossReduction));
    const counts=countDistribution(eligible.length,p);
    const states=[{probability:counts.zero,lost:[],cost:0}];
    for(const item of eligible)states.push({probability:counts.one/eligible.length,
        lost:[item.instanceId],cost:item.price});
    for(let i=0;i<eligible.length;i++)for(let j=i+1;j<eligible.length;j++)states.push({
        probability:counts.two/(eligible.length*(eligible.length-1)/2),
        lost:[eligible[i].instanceId,eligible[j].instanceId],cost:eligible[i].price+eligible[j].price});
    const total=states.reduce((s,x)=>s+x.probability,0);
    if(Math.abs(total-1)>1e-10)throw new Error('Probability does not conserve');
    const protectedIds=new Set(items.filter(x=>x.acquisition==='real-money').map(x=>x.instanceId));
    if(states.some(s=>s.lost.some(id=>protectedIds.has(id))))throw new Error('Protected item lost');
    const itemById=new Map(items.map(item=>[item.instanceId,item]));
    const mobilityLoss=states.reduce((s,state)=>s+(state.lost.some(id=>
        ['engine','tank'].includes(itemById.get(id).kind))?state.probability:0),0);
    const sorted=[...states].sort((a,b)=>a.cost-b.cost);
    function quantile(q){let sum=0;for(const state of sorted){sum+=state.probability;if(sum+1e-12>=q)return state.cost;}}
    return {eligibleCount:eligible.length,protectedCount:protectedIds.size,rawProbability:p,
        countProbabilities:counts,expectedCount:counts.one+2*counts.two,
        eligibleReplacementValue:eligible.reduce((s,x)=>s+x.price,0),
        expectedReplacementCost:states.reduce((s,x)=>s+x.probability*x.cost,0),
        p90ReplacementCost:quantile(.9),maximumReplacementCost:Math.max(...states.map(x=>x.cost)),
        mobilityLossProbability:mobilityLoss,states};
}
function makeLoadout(level,priceMode='candidate'){
    const row=inputs.rows[level-1];
    const group=integer.proposedGroups.find(g=>g.id==='weapon_group_ally_ranger_L'+String(level).padStart(2,'0')+'_01');
    const actor=source.actors.find(a=>a.id==='ally_ranger_L'+String(level).padStart(2,'0')+'_01');
    const quote=(id)=>{
        const list=source.marketPrices[id]||[];
        const preferred=list.find(q=>q.source.includes('station_ranger_base'))||list[0];
        const value=preferred?.newPrice||source.equipment[id]?.basePrice;
        if(!value)throw new Error('Missing replacement quote '+id);
        return value;
    };
    const items=group.weapons.map((id,index)=>({instanceId:'weapon-'+index,configId:id,kind:'weapon',
        acquisition:'credits',price:priceMode==='current'?quote(id):
            Math.round(row.silverWeapon*(id.includes('_bronze_')?.8:id.includes('_gold_')?1.2:1))}));
    const kinds=['engine','tank','radar','scanner','droid','grabber','shield'];
    for(const slot of actor.hulls[0].slots){
        const id=slot.equipment.find(id=>id.includes('_advanced_'))||slot.equipment[0];
        items.push({instanceId:kinds[slot.slot],configId:id,kind:kinds[slot.slot],acquisition:'credits',
            price:priceMode==='current'?quote(id):row[kinds[slot.slot]]});
    }
    return items;
}
function cargoRisk(items){
    if(new Set(items.map(x=>x.instanceId)).size!==items.length||items.some(x=>
        !x.instanceId||!Number.isFinite(x.price)||x.price<0))throw new Error('Invalid cargo instances');
    const eligible=items.filter(item=>item.acquisition!=='real-money');
    const probability=inputs.cargoEquipmentLossProbability;
    return {eligibleCount:eligible.length,protectedCount:items.length-eligible.length,probabilityPerInstance:probability,
        expectedCount:eligible.length*probability,probabilityNoLoss:(1-probability)**eligible.length,
        expectedReplacementCost:eligible.reduce((s,x)=>s+x.price*probability,0),
        costVariance:eligible.reduce((s,x)=>s+x.price*x.price*probability*(1-probability),0),
        maximumReplacementCost:eligible.reduce((s,x)=>s+x.price,0),
        note:'Independent cargo rolls. Installed cap/probability is computed without cargo; junk cannot dilute equipped-item risk.'};
}
function calculate(){
    const rows=[];
    for(let level=1;level<=10;level++)for(const priceMode of['candidate','current']){
        const items=makeLoadout(level,priceMode);
        const rate=garrisons.rows[level-1].medianNetCreditsPerMinute;
        for(const protection of['none','mobility','half','all'])for(const reduction of[0,.25,.5]){
            const pool=items.map((item,index)=>({...item,acquisition:protection==='all'||
                protection==='mobility'&&['engine','tank'].includes(item.kind)||
                protection==='half'&&index%2===0?'real-money':'credits'}));
            const result=enumerate(pool,{lossReduction:reduction});
            rows.push({level,priceMode,protection,lossReduction:reduction,
                ...result,expectedCreditEarningMinutes:result.expectedReplacementCost/rate,items:pool});
        }
    }
    const cargoStress=[0,1,2,8,12,20,40].map(n=>({n,...cargoRisk(Array.from({length:n},(_,i)=>({
        instanceId:'cargo-'+i,kind:'weapon',price:1000,acquisition:'credits'})))}));
    // A legal deliberately minimal trading loadout, with zero free credits.
    // Neither part is a cash purchase; losing both removes every saleable item.
    const minimal=enumerate(makeLoadout(1).filter(item=>['engine','tank'].includes(item.kind)));
    const insolvencyExample={initialCredits:0,inventoryScope:'Only engine and tank; hull excluded',
        chanceBothLost:minimal.countProbabilities.two,replacementCredits:393+337,
        remark:'If no spares/diamonds/free recovery remain, the ship cannot jump. No rescue policy is assumed.'};
    const loanOnly=enumerate([{instanceId:'loan-engine',kind:'engine',price:0,acquisition:'emergency-loan'},
        {instanceId:'loan-tank',kind:'tank',price:0,acquisition:'emergency-loan'}]);
    return {version:'death-loss-v0.8',numericalStatus:'ASSUMPTION',requirement:'ECO-087',
        inputs,rows,cargoStress,insolvencyExample,loanOnly,
        limitations:['10% effective loss value, installed cap 2 and installed mean count cap 1.2 are provisional choices',
            'Cargo equipment has independent 10% rolls; the installed cap does not extend to cargo',
            'Current and historical candidate purchase quotes are two sensitivities, not a finished new price fit',
            'Research reductions 25%/50% are sensitivity cases, not assigned research effects',
            'Only equipment losses are included; no hull, ordinary cargo or wallet confiscation is assumed',
            'Equipment in protected purchase scenarios is hypothetical; these are not owned-item claims',
            'Campaign defeat frequency and diamond recovery prices remain separate dependencies']};
}
module.exports={enumerate,fitProbability,makeLoadout,cargoRisk,calculate};
if(require.main===module){const result=calculate();fs.writeFileSync(path.join(__dirname,
    'death_loss_snapshot_v0_8.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify({base:result.rows.filter(r=>r.priceMode==='candidate'&&
        r.protection==='none'&&r.lossReduction===0).map(({states,items,...r})=>r),
        insolvency:result.insolvencyExample})+'\n');}
