// Reprice the same cargo manifests. Slot-order collection is independent of sale prices.
const fs = require('fs');
const path = require('path');
const { frontier, makeInputs, runSystem } = require('./liberation_budget_v0_14');
const { createFullLootModel } = require('./full_loot_v0_3');
const budgets = require('./retreat_price_fit_v0_6.json').equipmentBudgets;
const previous = require('./liberation_interval_snapshot_v0_15.json');
const source = require('./loot_source_snapshot_v0_3.json');

const catalog = createFullLootModel({equipmentBudgets: budgets}).proposedCatalog;
const ranks = catalog.map(row => source.equipment[row.equipmentId].level);
const index = new Map(catalog.map((row, i) => [row.equipmentId, i]));
const locations = [{level: 1, site: 0}, ...frontier().map((edge, site) => ({level: Number(edge.to.slice(1, 3)), site}))];
const sample = [];
// Level one has only one reference system and comparatively few retreats.
const extraEarlySeeds = {fit:1000, audit:2000, holdout:3000, independent:4000};
const series = [
    {name: 'fit', seeds: Array.from({length: 24}, (_, i) => i)},
    {name: 'audit', seeds: Array.from({length: 24}, (_, i) => 41 + i)},
    {name: 'holdout', seeds: Array.from({length: 36}, (_, i) => 401 + i)},
    {name: 'independent', seeds: Array.from({length: 48}, (_, i) => 701 + i)}
];
const known = new Map(previous.outcomes.filter(r => r.policy === 'solo').map(r => [[r.level,r.site,r.seed].join('/'), r]));
function collect() {
    for (const {level, site} of locations) {
        const input = makeInputs(level);
        const resolve = input.loot.resolve;
        let manifests = [];
        input.loot.resolve = args => {
            const result = resolve(args);
            if (result.saleCredits !== result.soldItems.reduce((sum, item) => sum + item.value, 0))
                throw Error('Sales mismatch');
            const gear = result.soldItems.filter(item => index.has(item.id));
            for (const item of gear) {
                if (item.quantity !== 1 || catalog[index.get(item.id)].NewPrice !== item.value)
                    throw Error('Unexpected condition or source price: ' + item.id);
            }
            manifests.push({gear: gear.map(item => index.get(item.id)), sales: result.saleCredits,
                cash: result.rawCredits, otherSales: result.saleCredits - gear.reduce((sum, item) => sum + item.value, 0)});
            return result;
        };
        for (const {name, seeds} of series) for (const seed of level === 1
            ? seeds.concat(Array.from({length:240}, (_,i)=>extraEarlySeeds[name]+i)) : seeds) {
            manifests = [];
            const run = runSystem(level, site, seed, {count:0, delay:0, perimeter:true, adjustRange:true,
                period:previous.periods[level-1], runtimeHold:true, withdrawAtLimit:true}, input);
            if (run.events.length !== manifests.length) throw Error('Missing sortie manifest');
            const historical = known.get([level,site,seed].join('/'));
            if (historical && (run.loot !== historical.loot || run.seconds !== historical.seconds ||
                run.repair !== historical.repair || run.retreats !== historical.retreats))
                throw Error('Baseline replay differs');
            sample.push({level, site, seed, name, cleared:run.cleared, seconds:run.seconds,
                resources:run.resources, events:run.events.map((event,i) => ({...event, ...manifests[i]}))});
        }
    }
}

function summarize(rows) {
    const result = {systems:rows.length, cleared:rows.filter(r=>r.cleared).length,
        seconds:0, retreats:0, retreatCosts:0, retreatSales:0, retreatCash:0, retreatOther:0,
        retreatSeconds:0, paid:0, finalCosts:0, costs:0, loss:0, otherSales:0, cash:0, resources:0,
        gearCounts:Array(catalog.length).fill(0), retreatCounts:Array(catalog.length).fill(0)};
    for (const row of rows) {
        result.seconds += row.seconds;
        result.resources += row.resources.reduce((a,b)=>a+b,0);
        for (const e of row.events) {
            const cost = e.repair + e.cost;
            result.costs += cost;
            result.loss += e.loss;
            result.otherSales += e.otherSales;
            result.cash += e.cash;
            result.paid += e.paid;
            if (e.paid) result.finalCosts += cost;
            for (const item of e.gear) result.gearCounts[item]++;
            if (!e.retreated) continue;
            if (e.paid || e.loss || e.loot !== e.sales+e.cash) throw Error('Invalid retreat account');
            result.retreats++;
            result.retreatCosts += cost;
            result.retreatSales += e.sales;
            result.retreatCash += e.cash;
            result.retreatOther += e.otherSales;
            result.retreatSeconds += e.seconds;
            for (const item of e.gear) result.retreatCounts[item]++;
        }
    }
    return result;
}

collect();
const levels = Array.from({length:10}, (_,i)=>i+1);
const summaries = series.flatMap(({name}) => levels.map(level =>
    ({name,level,...summarize(sample.filter(row=>row.level===level && row.name===name))})));
const prices = catalog.map(r=>r.NewPrice);
const sale = (counts, quotes) => counts.reduce((sum,n,i)=>sum+n*quotes[i],0);
const valued = (s, quotes) => s.retreatOther + sale(s.retreatCounts,quotes);
for (const s of summaries) if (valued(s,prices)!==s.retreatSales) throw Error('Revaluation mismatch');
// Increase only quotes needed by the first deficient sector. Preserve each equipment
// family's progression and never discount the previous candidate. Earlier ranks remain
// fixed once their sector has been priced. Keep the blanket increase as a comparator.
const fit = summaries.filter(row=>row.name==='fit' || row.name==='audit');
if (fit.some(row=>!row.retreats || !sale(row.retreatCounts,prices))) throw Error('Empty fit stratum');
const percentByRank = [];
const quotes = prices.slice();
const lastQuote = new Map();
for (const level of levels) {
    const current = fit.filter(row=>row.level===level);
    const ids = catalog.map((_,i)=>i).filter(i=>ranks[i]===level);
    const family = i=>catalog[i].equipmentId.replace(/_L[0-9]{2}_/,'_Lxx_');
    let percent = 100;
    for (;;) {
        for (const i of ids) quotes[i] = Math.max(Math.round(prices[i]*percent/100),
            (lastQuote.get(family(i))??0)+1);
        if (current.every(row=>valued(row,quotes)>=1.12*row.retreatCosts)) break;
        if (++percent>2000) throw Error('Infeasible fit at level '+level);
    }
    percentByRank.push(percent);
    for (const i of ids) lastQuote.set(family(i),quotes[i]);
}
const results = summaries.map(s=>{
    const {gearCounts,retreatCounts,...row} = s;
    const profit = valued(s,quotes)-s.retreatCosts;
    return {...row, flat218Profit:valued(s,prices.map(v=>Math.round(v*2.18)))-s.retreatCosts, newSales:valued(s,quotes), retreatProfit:profit,
        allSales:s.otherSales+sale(gearCounts,quotes), enemyGear:sale(gearCounts,quotes)};
});
const campaign = series.flatMap(({name,seeds})=>seeds.map(seed=>{
    const rows = sample.filter(row=>row.name===name && row.seed===seed && row.level>1);
    const stop = rows.findIndex(row=>!row.cleared);
    const s = summarize(stop<0?rows:rows.slice(0,stop+1));
    const sectorLedgers=levels.slice(1).map(level=>{
        const subset=(stop<0?rows:rows.slice(0,stop+1)).filter(r=>r.level===level);
        const block=summarize(subset);
        return {level,systems:block.systems,cleared:block.cleared,seconds:block.seconds,paid:block.paid,
            resources:block.resources, fuelRepair:block.costs,loss:block.loss,cash:block.cash,
            sales:block.otherSales+sale(block.gearCounts,quotes)};
    });
    return {name,seed,sectorLedgers,cleared:s.cleared,seconds:s.seconds,resources:s.resources,costs:s.costs,loss:s.loss,
        cash:s.cash, sales:s.otherSales+sale(s.gearCounts,quotes), paid:s.paid};
}));
const output = {version:'0.16', policies:{percentByRank, calibrationMarginPercent:12, extraEarlySeeds, extraEarlyCount:240,
    seeds:series, periods:previous.periods}, results, campaign,
    catalog:catalog.map((r,i)=>({equipmentId:r.equipmentId, path:r.path, oldPrice:prices[i], NewPrice:quotes[i]}))};
fs.writeFileSync(path.join(__dirname,'retreat_sales_snapshot_v0_16.json'), JSON.stringify(output,null,2)+'\n');
