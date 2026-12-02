/* Replay the damage-event trio after the L1 tail/L3 face-tank correction. */
const fs=require('fs');const path=require('path');
const base=require('./player_typical_profile_snapshot_v0_11.json');
const source=require('./loot_source_snapshot_v0_3.json');
const {calculate}=require('./trio_events_v0_11.js');
const healthScales={1:1.1,2:1.02,3:.92};
function healthRows(){return base.profile.levels.map(row=>({level:row.level,
    hullMin:Math.round(row.hullMin*(healthScales[row.level]??1)),
    hullMax:Math.round(row.hullMax*(healthScales[row.level]??1)),
    shieldMin:Math.round(row.shieldMin*(healthScales[row.level]??1)),
    shieldMax:Math.round(row.shieldMax*(healthScales[row.level]??1))}));}
if(require.main===module){
    const runs=Number(process.argv[2]||1000);if(!Number.isInteger(runs)||runs<1)throw new Error('Invalid run count');
    const runOffset=Number(process.argv[3]||0);
    const npcRollMode=process.argv[4]||'perAttack';
    const result=calculate(runs,row=>process.stdout.write(JSON.stringify({level:row.level,faction:row.faction,
        isolated:row.isolated.winRate,combined:row.combined.winRate,tailDeaths:row.isolated.tailDeaths})+'\n'),{healthScales,runOffset,npcRollMode});
    result.version='trio-calibration-v0.12';result.healthRows=healthRows();
    for(let i=1;i<result.healthRows.length;i++)for(const key of['hullMin','hullMax','shieldMin','shieldMax'])
        if(result.healthRows[i][key]<=result.healthRows[i-1][key])throw new Error('Health progression '+key);
    result.proposedHealthAssets=result.healthRows.flatMap(row=>[
        {assetId:'hull_ally_ranger_L'+String(row.level).padStart(2,'0')+'_01',
            path:source.hulls['hull_ally_ranger_L'+String(row.level).padStart(2,'0')+'_01'].path,
            values:{MaximumHullMin:row.hullMin,MaximumHullMax:row.hullMax}},
        ...Object.values(source.equipment).filter(item=>!item.enemyOnly&&item.kind==='component'&&item.slot===6&&item.level===row.level)
            .map(item=>({assetId:item.id,path:item.path,values:{ShieldMin:row.shieldMin,ShieldMax:row.shieldMax}}))]);
    const{examples,...summary}=result;
    const suffix=(runOffset?'_holdout_'+runOffset:'')+(npcRollMode==='perAttack'?'_per_attack':'');
    fs.writeFileSync(path.join(__dirname,'trio_calibration_snapshot_v0_12'+suffix+'.json'),JSON.stringify(summary,null,2)+'\n');
    fs.writeFileSync(path.join(__dirname,'trio_calibration_examples_v0_12'+suffix+'.json'),JSON.stringify(examples,null,2)+'\n');
    process.stdout.write(JSON.stringify({cases:result.rows.length*runs*2,
        isolatedWins:result.rows.reduce((s,r)=>s+r.isolated.wins,0),combinedWins:result.rows.reduce((s,r)=>s+r.combined.wins,0),
        healthAssets:result.proposedHealthAssets.length})+'\n');
}
