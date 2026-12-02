/* Ordinary paid hull/shield repair after respawn (ECO-089).
 * One HP is an explicit numerical respawn assumption, not free full healing.
 */
const fs=require('fs');const path=require('path');
const integer=require('./integer_profile_snapshot_v0_2.json');
const loss=require('./death_loss_snapshot_v0_8.json');
const recovery=require('./death_recovery_snapshot_v0_8.json');
function calculate(){
    const rows=integer.profile.levels.map(stats=>{
        const hull=Math.round((stats.hullMin+stats.hullMax)/2),shield=stats.shieldMax;
        const paidRepair=hull-1+shield;
        const gear=loss.rows.find(r=>r.level===stats.level&&r.priceMode==='candidate'&&r.protection==='none'&&r.lossReduction===0);
        const diamonds=recovery.rows.find(r=>r.level===stats.level&&r.protection==='none');
        const expectedImmediateRepairBeforeReplacements=gear.states.reduce((sum,state)=>
            sum+state.probability*(hull-1+(state.lost.includes('shield')?0:shield)),0);
        const cyclesSlow=Math.ceil((hull-1)/stats.droidMin);
        const cyclesFast=Math.ceil((hull-1)/stats.droidMax);
        return {level:stats.level,representativeHull:hull,shieldCapacity:shield,
            respawnHull:1,respawnShield:0,fullOrdinaryRepairCredits:paidRepair,
            expectedImmediateRepairBeforeReplacements,
            maximumRepairPlusEquipmentCredits:paidRepair+gear.maximumReplacementCost,
            expectedRepairPlusEquipmentCredits:paidRepair+gear.expectedReplacementCost,
            separateDiamondRecoveryMaximum:diamonds.maximumDiamondCost,
            freeDroidFullHullWaitSecondsRange:[1+(cyclesFast-1)*10,10+(cyclesSlow-1)*10],
            fullyCashPurchasedEquipmentRepairCredits:paidRepair};
    });
    const teleportSensitivity=[];
    const last=rows.at(-1),minuteRate=10429.195437262357;
    for(const seconds of[0,10,20,30,60]){
        const normalReturn=18,returnFuel=225;
        // Conditional limiting case: one hull point, no shield and no droid,
        // all equipment protected. Both choices require the same final repair.
        const netAdvantage=returnFuel+(normalReturn-seconds)*minuteRate/60;
        teleportSensitivity.push({respawnSeconds:seconds,normalReturnSeconds:normalReturn,
            returnFuelCreditsSaved:returnFuel,conditionalCreditTimeAdvantage:netAdvantage});
    }
    return {version:'post-death-repair-v0.8',numericalStatus:'ASSUMPTION',requirements:['ECO-087','ECO-088','ECO-089'],
        inputs:{hullTariff:1,shieldTariff:1,respawnHull:1,respawnShield:0,
            hullRepresentative:'rounded midpoint; shield uses the prior maximal reference'},rows,teleportSensitivity,
        logicalFields:{firstFreeEquipmentRestorationDoesNotWaiveHullShieldRepair:true,
            repairAfterShieldReplacementUsesRestoredShieldCapacity:true,
            emergencyEquipmentDoesNotFillHullOrShield:true},
        limitations:['No ordinary cargo, hull ownership or wallet confiscation is added',
            'Respawn hull 1 and shield 0 are numerical assumptions; user confirmed paid repair, not these values',
            'Full repair assumes the lost shield module is restored/replaced; do not charge shield capacity before it exists',
            'Free droid wait requires an installed working droid and being in space; it does not restore shields',
            'No defeat-frequency, extra failed-flight fuel or market-search time is included',
            'Teleport sensitivity is a conditional edge case, not a proven available game strategy or an approved extra waiting rule']};
}
module.exports={calculate};
if(require.main===module){const result=calculate();fs.writeFileSync(path.join(__dirname,
    'post_death_repair_snapshot_v0_8.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify({repairRows:result.rows.map(r=>({level:r.level,repair:r.fullOrdinaryRepairCredits,
        repairAndMaximumGear:r.maximumRepairPlusEquipmentCredits})),teleport:result.teleportSensitivity})+'\n');}
