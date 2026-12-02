/* Joint replay after the all-level retreat price fit; preserves v0.5 defaults. */
const fs=require('fs');const path=require('path');
const fit=require('./retreat_price_fit_v0_6.json');
const {calculate}=require('./timed_loot_campaign_v0_5.js');
const {exportProposals}=require('./export_loot_and_cargo_v0_4.js');
if(require.main===module) {
    const sampleCount=Number(process.argv[2]||2500);
    if(!Number.isInteger(sampleCount)||sampleCount<1)throw new Error('Invalid sample count');
    const result=calculate(sampleCount,row=>process.stdout.write(JSON.stringify(row)+'\n'),
        {equipmentBudgets:fit.equipmentBudgets});
    result.version='timed-loot-v0.6';
    const {cohorts,examples,...summary}=result;
    const proposals=exportProposals({equipmentBudgets:fit.equipmentBudgets});
    proposals.version='loot-and-cargo-proposals-v0.6';
    proposals.equipmentBudgets=fit.equipmentBudgets;
    proposals.interaction={path:'Assets/_Project/Content/Configs/Game/interactionConfig_01.asset',
        values:{lootPullSpeedPerTick:600},numericalStatus:'ASSUMPTION',
        basis:'Explicit action timing; affects NPC collectors too'};
    proposals.logicalMissionReward={liberationPerPaidKill:result.rewardFit.candidateBaseReward,
        liberationWithMaximumRewardResearch:result.rewardFit.candidateRewardAtMaximumResearch,
        defensePerPaidKill:8000,defenseWithMaximumRewardResearch:8800,
        numericalStatus:'ASSUMPTION',
        integration:'Logical unit reward; exact mission config field mapping remains to be finalized'};
    for(const [name,value]of[['timed_loot_campaign_snapshot_v0_6',summary],
        ['timed_loot_repricing_cohorts_v0_6',cohorts],['timed_loot_example_trajectories_v0_6',examples],
        ['proposed_loot_and_cargo_rows_v0_6',proposals]])
        fs.writeFileSync(path.join(__dirname,name+'.json'),JSON.stringify(value)+'\n');
    process.stdout.write(JSON.stringify({reward:result.rewardFit.candidateBaseReward,
        reserve:result.rewardFit.reserveBoundCredits,catalog:proposals.catalog.length})+'\n');
}
