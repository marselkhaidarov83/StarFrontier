/* Fit per-level equipment valuations so the two-kill retreat benchmark grows. */
const fs=require('fs');const path=require('path');
const {calculate}=require('./retreat_level_curve_v0_6.js');
const {createFullLootModel}=require('./full_loot_v0_3.js');
function fit(sampleCount=5000,growth=1.05) {
    const budgets=createFullLootModel().curve.map(row=>row.installedBudget);
    const original=[...budgets],rows=[],guardRows=[],search=[];
    for(let level=1;level<=10;level++) {
        const previous=rows.filter(row=>row.level===level-1);
        const previousGuard=guardRows.filter(row=>row.level===level-1);
        const lower=budgets[level-1];let attempts=0;
        for(;;) {
            const current=calculate(sampleCount,{equipmentBudgets:budgets,levels:[level]}).rows;
            const guard=calculate(sampleCount,{equipmentBudgets:budgets,levels:[level],seedOffset:100000}).rows;
            const catalog=createFullLootModel({equipmentBudgets:budgets}).curve;
            const pricesGrow=level===1 || Object.keys(catalog[level-1].components).every(key=>
                catalog[level-1].components[key]>catalog[level-2].components[key]);
            const passes=(values,prior)=>values.every(row=>{
                const before=prior.find(p=>p.hasDroid===row.hasDroid);
                return row.survivalShare===1 && row.meanNet>0 && (!before ||
                    row.meanNet>=before.meanNet*growth &&
                    row.medianNetCreditsPerMinute>=before.medianNetCreditsPerMinute*growth);
            });
            const pass=pricesGrow && passes(current,previous) && passes(guard,previousGuard);
            attempts++;
            if(pass){rows.push(...current);guardRows.push(...guard);
                search.push({level,original:lower,candidate:budgets[level-1],attempts});break;}
            budgets[level-1]+=100;
            if(attempts>1000)throw new Error('No price candidate in search envelope');
        }
        process.stdout.write(JSON.stringify(search.at(-1))+'\n');
    }
    const validation=calculate(sampleCount,{equipmentBudgets:budgets,seedOffset:200000});
    const validationGrowth=validation.rows.filter(row=>row.level>1).map(row=>{
        const before=validation.rows.find(p=>p.level===row.level-1&&p.hasDroid===row.hasDroid);
        return {level:row.level,hasDroid:row.hasDroid,meanNetRatio:row.meanNet/before.meanNet,
            medianRateRatio:row.medianNetCreditsPerMinute/before.medianNetCreditsPerMinute};
    });
    return {version:'retreat-price-fit-v0.6',numericalStatus:'ASSUMPTION',sampleCount,growth,
        originalBudgets:original,equipmentBudgets:budgets,search,rows,guardRows,validation,validationGrowth,
        curve:createFullLootModel({equipmentBudgets:budgets}).curve,
        limitations:['5% growth is a calibration assumption, not a confirmed user target',
            'Fit covers the same two equal-level kills, not all campaign activities',
            'Full-loot late campaigns must be replayed after changing level 8/9/10 prices',
            'Independent seeds check sampling sensitivity, not physical combat or game integration']};
}
module.exports={fit};
if(require.main===module){const result=fit(Number(process.argv[2]||5000));
    fs.writeFileSync(path.join(__dirname,'retreat_price_fit_v0_6.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify({budgets:result.equipmentBudgets,
        validationMinimumMeanGrowth:Math.min(...result.validationGrowth.map(r=>r.meanNetRatio)),
        validationMinimumMedianGrowth:Math.min(...result.validationGrowth.map(r=>r.medianRateRatio))})+'\n');}
