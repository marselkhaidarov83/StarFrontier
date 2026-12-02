/* Monetary opportunity cost of waiting, conditional on saved combat states. */
const fs=require('fs');
const path=require('path');
const snapshot=require('./timed_loot_campaign_snapshot_v0_5.json');
const examples=require('./timed_loot_example_trajectories_v0_5.json');
const median=values=>[...values].sort((a,b)=>a-b)[Math.ceil(values.length/2)-1];
function calculate() {
    const creditRate=Math.min(...snapshot.rewardFit.repriced.map(row=>row.medianCreditsPerMinute))/60;
    const cycle=10, maximumHeal=223, tariff=1;
    // At every possible next tick and every whole-second wait, compare the largest
    // heal to the opportunity cost. Ignoring missing-hull caps favors waiting.
    const potentiallyProfitable=[];
    for(let phase=1;phase<=cycle;phase++)for(let wait=1;wait<=600;wait++){
        const ticks=wait<phase?0:1+Math.floor((wait-phase)/cycle);
        const upperSaving=ticks*maximumHeal*tariff;
        if(upperSaving>wait*creditRate)potentiallyProfitable.push({phase,wait,upperSaving,
            upperNetBenefit:upperSaving-wait*creditRate});
    }
    // For waits >=600, saving <=223*(wait/10+1), already less than the time cost.
    const longWaitSlope=maximumHeal/cycle*tariff;
    if(longWaitSlope>=creditRate || maximumHeal*(600/cycle+1)*tariff>=600*creditRate)
        throw new Error('Analytical tail does not establish waiting domination');
    const trajectories=examples.map(example=>{
        const rows=example.ledger.sortieTrace.map(sortie=>{
            const h=sortie.health;
            const missing=h.missingHullBeforePayment;
            const nextTick=((h.droidPhaseAfterCombat-h.preRepairSpaceSeconds-1)%cycle+cycle)%cycle+1;
            const ticks=Math.ceil(missing/h.droidAmount);
            const fullWait=missing>0?nextTick+(ticks-1)*cycle:0;
            const initialBill=Math.ceil((missing+h.missingShieldBeforePayment)*tariff);
            const fullSaving=initialBill-Math.ceil(h.missingShieldBeforePayment*tariff);
            const firstSaving=initialBill-Math.ceil((missing-Math.min(missing,h.droidAmount)+
                h.missingShieldBeforePayment)*tariff);
            const shortWait=firstSaving>nextTick*creditRate?nextTick:0;
            return {sortie:sortie.sortie,missingHull:missing,droidAmount:h.droidAmount,nextTick,
                fullWaitSeconds:fullWait,fullWaitSavingCredits:fullSaving,
                fullWaitNetOpportunityCredits:fullSaving-fullWait*creditRate,
                maximumPotentialSpawnOpportunities:Math.ceil(fullWait/70),
                preferredLocalWaitSeconds:shortWait,
                preferredLocalNetOpportunityCredits:shortWait?firstSaving-shortWait*creditRate:0};
        });
        return {policy:example.policy,distanceFactor:example.distanceFactor,
            medianFullWaitSeconds:median(rows.map(r=>r.fullWaitSeconds)),
            medianFullWaitSavings:median(rows.map(r=>r.fullWaitSavingCredits)),
            fullWaitPositiveShare:rows.filter(r=>r.fullWaitNetOpportunityCredits>0).length/rows.length,
            preferredLocalWaitCount:rows.filter(r=>r.preferredLocalWaitSeconds>0).length,rows};
    });
    return {version:'free-repair-choice-v0.5',numericalStatus:'ASSUMPTION',
        inputs:{creditRatePerSecond:creditRate,hullTariff:tariff,cycle,maximumHeal,spawnPeriod:70},
        potentiallyProfitable,longWaitSlope,trajectories,
        limitations:['Conditional on four seed-0 trajectories, not a campaign replay with a waiting policy',
            'Credit-rate benchmark applies to continuously available liberation, not forced downtime',
            'No value assigned to diamond/astralite changes or combat risk',
            'Spawn opportunities are an upper count of period boundaries, not guaranteed spawns',
            'Shield is not restored by the droid; repair mechanics are target mechanics, not verified implementation']};
}
module.exports={calculate};
if(require.main===module){const result=calculate();fs.writeFileSync(path.join(__dirname,
    'free_repair_choice_v0_5.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify({...result,trajectories:result.trajectories.map(({rows,...r})=>r)})+'\n');}
