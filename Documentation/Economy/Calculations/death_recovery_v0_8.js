/* Quote all lost equipment from one death as a single diamond transaction.
 * First paid restoration is free per progress slot as a provisional FDD reading.
 */
const fs=require('fs');const path=require('path');
const {calculate:retreat}=require('./retreat_level_curve_v0_6.js');
const priceFit=require('./retreat_price_fit_v0_6.json');
const loss=require('./death_loss_snapshot_v0_8.json');
function calculate(sampleCount=5000){
    const income=retreat(sampleCount,{equipmentBudgets:priceFit.equipmentBudgets,seedOffset:300000});
    const rows=[],conversionRows=[];
    let previousConversion=0;
    for(let level=1;level<=10;level++) {
        // A no-droid player may still acquire resources. This is a conservative
        // credit alternative from the same activity, not an external cash rate.
        const basis=income.rows.find(r=>r.level===level&&!r.hasDroid);
        if(basis.meanNet<=0||basis.meanDiamonds<=0)throw new Error('Invalid conversion basis');
        const rawDiamondPerCredit=basis.meanDiamonds/basis.meanNet;
        const prices=loss.inputs.rows[level-1],before=loss.inputs.rows[level-2];
        const monotoneFloor=before?Math.max(...Object.keys(prices).filter(key=>key!=='level')
            .map(key=>previousConversion*before[key]/prices[key])):0;
        const diamondPerCredit=Math.max(rawDiamondPerCredit,monotoneFloor);
        previousConversion=diamondPerCredit;
        conversionRows.push({level,rawDiamondPerCredit,monotoneFloor,diamondPerCredit});
        const diamondsPerMinute=basis.meanDiamonds*60/basis.meanSeconds;
        const creditsPerMinute=basis.meanNet*60/basis.meanSeconds;
        for(const loadout of loss.rows.filter(r=>r.level===level&&r.priceMode==='candidate'&&r.lossReduction===0)){
            const states=loadout.states.map(state=>({...state,
                diamonds:state.cost>0?Math.max(1,Math.ceil(state.cost*diamondPerCredit-1e-10)):0}));
            const expectedDiamondCost=states.reduce((s,r)=>s+r.probability*r.diamonds,0);
            const chanceLoss=states.reduce((sum,state)=>sum+(state.cost>0?state.probability:0),0);
            const frequencySensitivity=[0,1,3,5,10,20].map(deaths=>{
                const chanceAnyLoss=1-loadout.countProbabilities.zero**deaths;
                const expectedFree=chanceLoss?expectedDiamondCost/chanceLoss*chanceAnyLoss:0;
                return {deaths,expectedDiamondsWithoutFree:deaths*expectedDiamondCost,
                    expectedDiamondsAfterOneFree:Math.max(0,deaths*expectedDiamondCost-expectedFree),
                    chanceFirstFreeUsed:chanceAnyLoss};
            });
            rows.push({level,protection:loadout.protection,creditsPerMinute,diamondsPerMinute,
                diamondPerCredit,expectedDiamondCost,maximumDiamondCost:Math.max(...states.map(s=>s.diamonds)),
                expectedDiamondEarningMinutes:expectedDiamondCost/diamondsPerMinute,
                expectedCreditEarningMinutes:loadout.expectedReplacementCost/creditsPerMinute,
                frequencySensitivity,states});
        }
    }
    return {version:'death-recovery-v0.8',numericalStatus:'ASSUMPTION',sampleCount,incomeBasis:income,rows,conversionRows,
        logicalFields:{maximumInstalledEquipmentLostPerDeath:2,targetExpectedInstalledLossFraction:.1,
            maximumExpectedInstalledLostItems:1.2,cargoEquipmentLossProbability:.1,protectRealMoneyPurchases:true,
            firstRestorationFree:true,diamondQuote:'ceil(sum(lost replacement prices) * level diamond/credit income ratio)'},
        limitations:['No real-money exchange rate or IAP package price is inferred',
            'Rates use the same two-enemy retreat benchmark; other activities may offer better currency acquisition',
            'Conversion is raised where necessary to keep every replacement-price category nondecreasing across levels',
            'Current loss prices are historical player-price candidates and must follow final purchase repricing',
            'First free restores a whole nonempty lost set and is modeled per progress slot; this detail is a provisional FDD interpretation',
            'A zero-loss death does not consume free restoration',
            'Death frequency is a sensitivity axis, not a measured or agreed failure rate',
            'No rescue equipment, emergency credit or hull restoration is silently granted']};
}
module.exports={calculate};
if(require.main===module){const result=calculate(Number(process.argv[2]||5000));
    fs.writeFileSync(path.join(__dirname,'death_recovery_snapshot_v0_8.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify(result.rows.filter(r=>r.protection==='none').map(({states,frequencySensitivity,...r})=>r))+'\n');}
