/* Verify mathematical input source files without modifying game data. */
const fs=require('fs');const crypto=require('crypto');const path=require('path');const cp=require('child_process');
function calculate(){
    const weapons=require('./weapon_semantics_snapshot_v0_9.json');
    const timing=require('./weapon_timeline_snapshot_v0_9.json');
    const engines=require('./engine_speed_snapshot_v0_10.json');
    const hash=file=>crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
    const records=[...weapons.sourceWeapons,weapons.runtimeSource,...Object.values(timing.visualSettings),
        ...engines.rows.map(x=>({path:x.path,sha256:x.sourceSha256})),
        ...engines.groupRows.map(x=>({path:x.path,sha256:x.sourceSha256}))];
    const unique=[...new Map(records.map(r=>[r.path,r])).values()];
    const checked=unique.map(x=>({path:x.path,expected:x.sha256,actual:hash(x.path)}));
    const changed=checked.filter(x=>x.expected!==x.actual);
    const additionalPaths=[
        'Assets/_Project/Scripts/Core/Services/Combat/PlayerAttackService.cs',
        'Assets/_Project/Scripts/Core/Services/Npc/SystemNpcRuntimeService.cs',
        'Assets/_Project/Scripts/Core/Services/Npc/SystemNpcBehaviorService.cs',
        'Assets/_Project/Scripts/Data/Configs/Weapon/WeaponConfig.cs',
        'Assets/_Project/Scripts/Data/Runtime/Galaxy/StationInfrastructureRules.cs',
        'Assets/_Project/Scripts/Core/Services/Station/StationInfrastructureService.cs'];
    return {version:'combat-source-guard-v0.12',sourceHead:cp.execFileSync('git',['rev-parse','HEAD'],{encoding:'utf8'}).trim(),
        previousInputHead:weapons.sourceHead,checked,changed,
        additionalSources:additionalPaths.map(file=>({path:file,sha256:hash(file)})),
        status:'STATIC_FILE_VERIFICATION_ONLY'};
}
module.exports={calculate};
if(require.main===module){const r=calculate();fs.writeFileSync(path.join(__dirname,'combat_source_guard_snapshot_v0_12.json'),
    JSON.stringify(r,null,2)+'\n');console.log(JSON.stringify({head:r.sourceHead,checked:r.checked.length,changed:r.changed}));}
