/* Player's representative silver market loadout, separate from NPC Ranger groups.
 * Wave per-target damage is reduced to account for its actual multi-target effect.
 */
const fs=require('fs');const path=require('path');
const input=require('./integer_profile_inputs_v0_2.json');
const {calculateIntegerProfile}=require('./integer_profile_v0_2.js');
const {analyzeFittedLoadouts}=require('./fitted_loadout_bounds_v0_1.js');
function calculate(){
    const revised={...input,typeFactors:[1,1,1.1,1.03,.7],weapons:input.weapons.map(w=>
        ({...w,effectiveHits:[3,4].includes(w.shotType)?1:w.shots}))};
    const result=calculateIntegerProfile(revised);
    const kinds=['laser','pulse','missile','plasma','wave_cannon'];
    const typicalGroups=Object.fromEntries(['bronze','silver','gold'].map(quality=>[quality,
        result.profile.levels.map(row=>({id:'calculation_ally_ranger_L'+String(row.level).padStart(2,'0')+'_'+quality,
            weaponCount:row.playerWeapons,weapons:kinds.slice(0,row.playerWeapons).map(kind=>
                'weapon_common_'+kind+'_'+quality+'_L'+String(row.level).padStart(2,'0')+'_01'),
            status:'CALCULATION_LOADOUT_NOT_AN_EXISTING_GROUP_ASSET'}))]));
    const enemyGroups=result.proposedGroups.filter(g=>g.id.includes('enemy_'));
    const bounds=Object.fromEntries(Object.entries(typicalGroups).map(([quality,groups])=>[quality,
        analyzeFittedLoadouts({profile:result.profile,groups:[...enemyGroups,...groups],weapons:result.proposedWeapons})]));
    return {...result,version:'player-typical-profile-v0.11',
        typeFactors:revised.typeFactors,typicalGroups,typicalBoundsByQuality:bounds,
        outstanding:['Typical silver is a numerical benchmark, not a restriction on player choices',
            'Source NPC Ranger groups remain NPC loadouts; their prefixes are no longer treated as all possible player builds',
            'Full combat must include wave multi-target hits and post-destruction projectile tails',
            'Previous income cohorts have not yet been replayed with this new candidate']};
}
module.exports={calculate};
if(require.main===module){const result=calculate();fs.writeFileSync(path.join(__dirname,
    'player_typical_profile_snapshot_v0_11.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify(result.typicalBoundsByQuality.silver)+'\n');}
