/* Correct inverse damage fit for the actual HeavyProjectile dispatch.
 * Preserves serialized shotCount; reports when it is not the runtime hit multiplier.
 */
const fs=require('fs');const path=require('path');const crypto=require('crypto');
const {execFileSync}=require('child_process');
const input=require('./integer_profile_inputs_v0_2.json');
const old=require('./integer_profile_snapshot_v0_2.json');
const {calculateIntegerProfile}=require('./integer_profile_v0_2.js');
function calculate(){
    const combatPath='Assets/_Project/Scripts/Core/Services/Npc/SystemNpcCombatService.cs';
    const combat=fs.readFileSync(combatPath,'utf8');
    const revised={...input,sourceHead:execFileSync('git',['rev-parse','HEAD'],{encoding:'utf8'}).trim(),
        weapons:input.weapons.map(row=>({...row,effectiveHits:[3,4].includes(row.shotType)?1:row.shots}))};
    const result=calculateIntegerProfile(revised);
    const lookup=new Map(old.proposedWeapons.map(row=>[row.id,row]));
    result.version='weapon-semantics-v0.9';
    result.runtimeSource={path:combatPath,sha256:crypto.createHash('sha256').update(combat).digest('hex'),
        semantics:[{shotType:0,name:'Beam',hits:'shotCount',timing:'ApplyDueBeamDamage; damage per subhit is beam.TotalDamage'},
            {shotType:1,name:'RapidEnergyVolley',hits:'shotCount',timing:'TryCreateTimedEnergyProjectiles'},
            {shotType:2,name:'MissileSwarm',hits:'shotCount',timing:'TryCreateTimedEnergyProjectiles; arrival required'},
            {shotType:3,name:'HeavyProjectile',hits:1,timing:'TryCreateSingleProjectile; runtime ShotCount=1'},
            {shotType:4,name:'Wave',hits:'once per target',timing:'TryCreateWave; area targets, not a single-target damage multiplier'}],
        unusedHelper:'GetBeamDamagePortion is defined but not called; it must not be used to infer current beam damage.'};
    result.changes=result.proposedWeapons.filter(row=>{
        const before=lookup.get(row.id);return before.baseDamageMin!==row.baseDamageMin||before.baseDamageMax!==row.baseDamageMax;
    }).map(row=>({id:row.id,path:row.path,shotType:row.shotType,serializedShotCount:row.shotCount,
        effectiveHits:row.effectiveHits,previousDamage:[lookup.get(row.id).baseDamageMin,lookup.get(row.id).baseDamageMax],
        proposedDamage:[row.baseDamageMin,row.baseDamageMax],previousNominal:lookup.get(row.id).nominalVolley,
        proposedNominal:row.nominalVolley}));
    result.oldProfileRuntimeHeavyMismatch=input.weapons.filter(row=>row.shotType===3&&row.shots>1).map(row=>row.id);
    result.sourceWeapons=input.weapons.map(row=>({path:row.path,sha256:crypto.createHash('sha256').update(
        fs.readFileSync(row.path)).digest('hex')}));
    result.outstanding=['Per-projectile timing, area-hit geometry, accuracy and maximum/minimum rolls',
        'Conditional economy snapshots before v0.9 use intended mean damage, not verified v0.9 loadouts',
        'Source HeavyProjectile shotCount>1 is preserved but does not create that many heavy projectiles per trigger'];
    return result;
}
module.exports={calculate};
if(require.main===module){const result=calculate();fs.writeFileSync(path.join(__dirname,
    'weapon_semantics_snapshot_v0_9.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify({changed:result.changes.length,mismatched:result.oldProfileRuntimeHeavyMismatch.length,
        qualityViolations:result.qualityViolations.length,bounds:result.fittedLoadoutBounds})+'\n');}
