"""Credit and astralite checkpoints for the initial 46 clearances, with explicit purchase timing."""
from pathlib import Path
from statistics import median
import json
import math

directory = Path(__file__).parent
data = json.loads((directory / 'retreat_sales_snapshot_v0_16.json').read_text())
# SF_PROGRESSION_ECONOMY_V0_1: gross silver budgets and ordinary map payments.
equipment = [2810, 7060, 15115, 25195, 39550, 55180, 75220, 96575, 122145, 149180]
map_credits = [0, 0, 2600, 2900, 3300, 3800, 4200, 4700, 5000, 5500]
map_astralites = [0, 0, 13, 15, 17, 19, 21, 24, 25, 28]

# Existing non-combat benchmark in credits per active minute.
peaceful_rate = [215, 226, 407, 428, 510, 535, 562, 590, 620, 657]

def rounded_rates():
    rates = []
    for level in range(1, 11):
        fit = [r for r in data['results'] if r['level']==level and r['name'] in ('fit', 'audit')]
        # One ordinary reward unit per eligible final-sortie kill. Earlier retreats
        # are evaluated against their own proceeds. No double reimbursement.
        required = max(r['finalCosts']/r['paid'] for r in fit)
        rates.append(max(rates[-1] if rates else 0, math.ceil(required/50)*50))
    return rates

def wallet(run, rates):
    credits, resources = 2000, 0
    needed, needed_resources = 0, 0
    rows = []
    rewards = 0
    extra_minutes = 0.0
    for block in run['sectorLedgers']:
        if not block['systems']:
            break
        level = block['level']
        credits -= equipment[level-1] + map_credits[level-1]
        resources -= map_astralites[level-1]
        additional = max(0, -credits-needed)
        # Earn a shortfall before entering the destination, at the preceding sector rate.
        extra_minutes += additional / peaceful_rate[level-2]
        needed += additional
        needed_resources = max(needed_resources, -resources)
        before = credits
        reward = block['paid'] * rates[level-1]
        rewards += reward
        credits += reward + block['sales'] + block['cash'] - block['fuelRepair'] - block['loss']
        resources += block['resources']
        rows.append(dict(level=level, before=before, after=credits, additional=additional, astralites=resources))
    return dict(seed=run['seed'], cleared=run['cleared'], rewards=rewards, seconds=run['seconds'],
                netBeforePurchases=run['sales']+run['cash']+rewards-run['costs']-run['loss'],
                withoutMission=run['sales']+run['cash']-run['costs']-run['loss'],
                minimumOutsideIncome=needed, bridgeMinutes=extra_minutes,
                initialSweepHours=(run['seconds']/60+extra_minutes)/60, minimumOutsideAstralites=needed_resources,
                finalCash=credits, finalAstralites=resources, sectors=rows)

rates = rounded_rates()
series = []
for split in ('holdout', 'independent'):
    runs = [wallet(r,rates) for r in data['campaign'] if r['name']==split]
    completed = [r for r in runs if r['cleared']==46]
    fields = ['seconds','rewards','netBeforePurchases','withoutMission','minimumOutsideIncome',
              'minimumOutsideAstralites','bridgeMinutes','initialSweepHours','finalCash','finalAstralites']
    series.append(dict(split=split, starts=len(runs), finished=len(completed),
        completedMedian={k:median(r[k] for r in completed) for k in fields},
        completedRange={k:[min(r[k] for r in completed),max(r[k] for r in completed)] for k in fields},
        perRun=runs))
coverage = [dict(series=r['name'],level=r['level'], paid=r['paid'],successfulCosts=r['finalCosts'],
                 awards=r['paid']*rates[r['level']-1])
            for r in data['results'] if r['name'] in ('holdout','independent')]
(directory/'liberation_wallet_snapshot_v0_16.json').write_text(json.dumps(
    dict(ordinaryRewardPerPersonalKill=rates, equipment=equipment, mapCredits=map_credits,
         mapAstralites=map_astralites, otherIncomeRates=peaceful_rate, coverage=coverage, series=series), indent=2)+'\n')
