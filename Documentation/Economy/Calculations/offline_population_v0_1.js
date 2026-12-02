/*
 * Calculation model for offline replenishment, accepted on 2026-12-01.
 * All targets use the late-game stress profile. Allies are not simulated in combat.
 * This file contains no Unity integration. Monetary values are trial parameters.
 * Run with Node.js to reproduce the current trial summaries. Import simulateOfflinePopulation
 * to inspect cumulative time after each system and recalculate calendar constraints.
 */

const REFERENCE_ENEMY_DEFENSE = [257, 329, 770, 888, 1521, 1721, 2576, 2871, 3976, 4381];
const REFERENCE_ENEMY_DAMAGE = [9.55, 10.92, 12.1, 12.89, 13.61, 14.25, 14.79, 15.25, 15.66, 16.01];
const REFERENCE_PLAYER_HULL = [117.5, 137, 155.5, 175, 193.5, 213, 232.5, 251, 270.5, 289];
const REFERENCE_WEAPON_SLOTS = [1, 1, 2, 2, 3, 3, 4, 4, 5, 5];
const REFERENCE_WEAPON_POWER = [38, 43, 45, 47, 49, 51, 53, 55, 57, 59];
const ENEMY_DEFENSE = REFERENCE_ENEMY_DEFENSE.slice(7);
const ENEMY_DAMAGE = REFERENCE_ENEMY_DAMAGE.slice(7);
const ENEMY_SHIELD = [475, 525, 575];
const CAPACITY = [2, 2, 3];
const SPAWN_WEIGHT = [1, 2, 3];
const WEAPON_SLOTS = [4, 5, 5];
const DROP_CHANCE = [0.47, 0.51, 0.55];

// Numerical assumptions, not approved asset values. Keep the legacy calculation reproducible.
function createGrowthProfile({
    npcNominals = [11, 12.5, 13, 13.5, 14, 15, 15.5, 16, 16.5, 17],
    playerNominals = REFERENCE_WEAPON_POWER,
    playerSlots = REFERENCE_WEAPON_SLOTS,
    enemyDefenseCurve = REFERENCE_ENEMY_DEFENSE,
    defenseMargins = {4: 0.995},
    name = 'growth-coherent-trial-2026-12-01',
} = {}) {
    const npcCounts = [1, 1, 1, 2, 2, 3, 3, 4, 4, 5];
    const npcPower = npcNominals;
    const levels = [];
    for (let index = 0; index < 10; index++) {
        const incoming = npcCounts[index] * npcPower[index] * 0.9;
        // Level four needs a small margin before the final target dies under combined fire.
        const margin = defenseMargins[index + 1] || 1;
        const defense = Math.round(incoming * (index + 8) / 0.315 * margin * 2) / 2;
        const shieldMax = Math.round(defense * 125 / 242.5);
        const hullMin = Math.round(defense * 110 / 242.5);
        levels.push({
            level: index + 1,
            npcWeapons: npcCounts[index], npcWeaponPower: npcPower[index],
            enemyDamage: incoming, enemyDefense: enemyDefenseCurve[index],
            enemyShield: Math.round(enemyDefenseCurve[index] * 0.4),
            playerWeapons: playerSlots[index],
            playerWeaponPower: playerNominals[index],
            hullMin, hullMax: 2 * (defense - shieldMax) - hullMin,
            shieldMin: Math.round(shieldMax * 0.8), shieldMax,
            droidMin: Math.max(Math.round(5 * npcCounts[index] * npcPower[index] / 11),
                index ? levels[index - 1].droidMin + 1 : 5),
            droidMax: Math.max(Math.round(7 * npcCounts[index] * npcPower[index] / 11),
                index ? levels[index - 1].droidMax + 1 : 7),
        });
    }
    const player = levels[9];
    return {
        name, levels,
        enemyDefense: levels.slice(7).map(row => row.enemyDefense),
        enemyDamage: levels.slice(7).map(row => row.enemyDamage),
        enemyShield: levels.slice(7).map(row => row.enemyShield),
        weaponSlots: levels.slice(7).map(row => row.npcWeapons),
        enemyDroidMin: levels.slice(7).map(row => row.droidMin),
        enemyDroidMax: levels.slice(7).map(row => row.droidMax),
        playerHull: (player.hullMin + player.hullMax) / 2,
        playerShield: player.shieldMax,
        outgoing: player.playerWeapons * player.playerWeaponPower * 0.9,
        reserveFraction: 0.05,
    };
}

function selectedProfile(profile) {
    return profile || {
        enemyDefense: ENEMY_DEFENSE, enemyDamage: ENEMY_DAMAGE,
        enemyShield: ENEMY_SHIELD, weaponSlots: WEAPON_SLOTS,
        enemyDroidMin: [26, 29, 32], enemyDroidMax: [28, 31, 34],
        playerHull: 15.66 * 16 / 0.315 - 525, playerShield: 525,
        outgoing: 265.5, reserveFraction: 0.1,
    };
}

function createDroidSimulator(simulator = simulateDroidCombat) {
    const cache = new Map();
    return options => {
        const key = JSON.stringify(options);
        let result = cache.get(key);
        if (result === undefined) {
            result = simulator(options);
            cache.set(key, result);
        }
        return result;
    };
}

function simulateOfflinePopulation({
    delay = 56,
    period = 70,
    hullTariff = 25,
    shieldTariff = 1,
    window = 1740,
    offline = true,
    fullStart = true,
    systems = 80,
    sampleCount = 2500,
    cargo = 38,
    reward = 2487,
    missionBonus = 0.1,
    vip = 0,
    droidMin = 0,
    droidMax = droidMin,
    droidCycle = 10,
    travelBeforeRepair = 11,
    maxKillsPerSortie = droidMax > 0 ? Infinity : 3,
    enemyDroids = false,
    profile = null,
    weaponSalePrices = [800, 900, 1000],
    startingReserveCredits = 25664,
    fullLoot = null,
    traceRuns = [],
    recordReserveEnvelope = false,
    serviceTiming = null,
    capacity = CAPACITY,
    spawnWeights = SPAWN_WEIGHT,
    fuelCredits = 450,
} = {}) {
    const selected = selectedProfile(profile);
    const {enemyDefense: ENEMY_DEFENSE, enemyDamage: ENEMY_DAMAGE,
        weaponSlots: WEAPON_SLOTS, playerShield, reserveFraction} = selected;
    const results = [];
    const simulateDroid = createDroidSimulator();
    const simulateEnemy = createDroidSimulator(simulateEnemyDuel);
    const reserve = delay + 51;
    if (window < reserve || systems < 27 || sampleCount < 1 || period < 1) {
        throw new Error('Require a session fitting one sortie, at least 27 systems and one sample.');
    }
    if (droidMin < 0 || droidMax < droidMin || droidCycle <= 0 || travelBeforeRepair < 0) {
        throw new Error('Invalid droid range, cycle or travel time.');
    }

    if (capacity.length !== 3 || spawnWeights.length !== 3 ||
        !capacity.every(x => Number.isInteger(x) && x >= 0) || !capacity.some(x => x > 0) ||
        !spawnWeights.every((x,i) => Number.isFinite(x) && x >= 0 && (capacity[i] === 0 || x > 0)) ||
        !Number.isInteger(fuelCredits) || fuelCredits < 0) throw new Error('Invalid population/fuel inputs');
    for (let run = 0; run < sampleCount; run++) {
        const lootState = fullLoot ? fullLoot.createState(run) : null;
        const cashTrace = traceRuns.includes(run) ? [] : null;
        const sortieTrace = cashTrace ? [] : null;
        let eventActiveSeconds = 0;
        const reserveLines = recordReserveEnvelope ? new Map([[0, 0]]) : null;
        let combatSeed = 12345 + run;
        let moneySeed = 102511 + run;
        const combatRandom = () => {
            combatSeed = (Math.imul(combatSeed, 1664525) + 1013904223) >>> 0;
            return combatSeed / 4294967296;
        };
        const moneyRandom = () => {
            moneySeed = (Math.imul(moneySeed, 1664525) + 1013904223) >>> 0;
            return moneySeed / 4294967296;
        };
        let droidSeed = 231571 + run;
        const droidRandom = () => {
            droidSeed = (Math.imul(droidSeed, 1664525) + 1013904223) >>> 0;
            return droidSeed / 4294967296;
        };
        const droidAmount = droidMin + Math.floor(droidRandom() * (droidMax - droidMin + 1));
        const droidPhase = 1 + Math.floor(droidRandom() * droidCycle);
        let enemySeed = 311519 + run;
        const enemyRandom = () => {
            enemySeed = (Math.imul(enemySeed, 1664525) + 1013904223) >>> 0;
            return enemySeed / 4294967296;
        };
        function createEnemy(rank) {
            return {
                repairAmount: selected.enemyDroidMin[rank] + Math.floor(enemyRandom() *
                    (selected.enemyDroidMax[rank] - selected.enemyDroidMin[rank] + 1)),
                repairPhase: 1 + Math.floor(enemyRandom() * droidCycle),
            };
        }
        const maximumHull = selected.playerHull;
        let currentHull = maximumHull;
        let currentShield = playerShield;
        let restoredHull = 0;
        let enemyRestoredHull = 0;
        let maximumKills = 0;
        let retreatNet = 0;
        let retreatCount = 0;
        let lossRetreats = 0;
        let sessionOverruns = 0, maximumSessionOverrun = 0, serviceSecondsTotal = 0;

        let total = 0;
        let idle = 0;
        let trips = 0;
        let kills = 0;
        let cost = 0;
        let balanceWithoutReward = 0;
        let paidRewardUnits = 0;
        let cash = 0;
        let need = 0;
        let minRate = 0;
        let ledger;
        let used = (Math.imul(run + 87651, 1664525) >>> 0) % window;
        let realSeconds = used;
        let sessionIndex = 0;
        const path = [];

        function relativeDroidPhase() {
            return ((droidPhase - realSeconds - 1) % droidCycle + droidCycle) % droidCycle + 1;
        }

        function changeCash(amount, rewardUnits = 0, eventKind = 'unclassified') {
            const balanceBefore = cash;
            balanceWithoutReward += amount;
            paidRewardUnits += rewardUnits;
            cash = balanceWithoutReward + paidRewardUnits * reward;
            if (reserveLines) reserveLines.set(paidRewardUnits,
                Math.min(reserveLines.has(paidRewardUnits) ? reserveLines.get(paidRewardUnits) : Infinity,
                    balanceWithoutReward));
            need = Math.max(need, -cash);
            if (balanceWithoutReward + startingReserveCredits < 0) {
                const requiredRate = paidRewardUnits === 0
                    ? Infinity
                    : (-balanceWithoutReward - startingReserveCredits) / paidRewardUnits;
                minRate = Math.max(minRate, requiredRate);
            }
            if (cashTrace) cashTrace.push({
                index: cashTrace.length + 1, activeSeconds: eventActiveSeconds,
                kind: eventKind, credits: amount, rewardUnits,
                balanceBefore, balanceAfter: cash, A: balanceWithoutReward, B: paidRewardUnits,
            });
        }

        for (let system = 0; system < systems; system++) {
            // Consume the same initial draws as the earlier random-garrison control.
            const enemies = [
                1 + Math.floor(combatRandom() * 2),
                1 + Math.floor(combatRandom() * 2),
                2 + Math.floor(combatRandom() * 2),
            ];
            if (fullStart) {
                enemies.splice(0, 3, ...capacity);
            }
            const enemyInstances = enemies.map((count, rank) =>
                enemyDroids ? Array.from({length: count}, () => createEnemy(rank)) : [],
            );
            let seconds = 0;
            let nextSpawn = 1 + Math.floor(combatRandom() * period);

            function advance(secondsToAdd) {
                const until = seconds + secondsToAdd;
                while (nextSpawn <= until) {
                    const available = [0, 1, 2].filter(rank => enemies[rank] < capacity[rank]);
                    let choice = combatRandom() * available.reduce(
                        (sum, rank) => sum + spawnWeights[rank], 0,
                    );
                    for (const rank of available) {
                        choice -= spawnWeights[rank];
                        if (choice < 0) {
                            enemies[rank]++;
                            if (enemyDroids) {
                                enemyInstances[rank].push(createEnemy(rank));
                            }
                            break;
                        }
                    }
                    nextSpawn += period;
                }
                seconds = until;
                realSeconds += secondsToAdd;
            }

            function duel(rank) {
                if (!enemyDroids) {
                    return {seconds: Math.ceil(ENEMY_DEFENSE[rank] / selected.outgoing), restoredHull: 0};
                }
                const enemy = enemyInstances[rank][0];
                const phase = ((enemy.repairPhase - realSeconds - 1) % droidCycle + droidCycle) % droidCycle + 1;
                return simulateEnemy({defense: ENEMY_DEFENSE[rank],
                    maximumShield: selected.enemyShield[rank], damagePerSecond: selected.outgoing,
                    amount: enemy.repairAmount, cycle: droidCycle, phase});
            }

            while (enemies.some(Boolean)) {
                if (window - used < reserve) {
                    const remainder = Math.max(0, window - used);
                    idle += remainder;
                    total += remainder;
                    advance(remainder);
                    if (offline) {
                        enemies.splice(0, 3, ...capacity);
                        if (enemyDroids) {
                            for (let rank = 0; rank < 3; rank++) {
                                while (enemyInstances[rank].length < capacity[rank]) {
                                    enemyInstances[rank].push(createEnemy(rank));
                                }
                            }
                        }
                        nextSpawn = seconds + 1 + Math.floor(combatRandom() * period);
                    }
                    const hoursToNextSession = sessionIndex % 3 === 2 ? 12 : 6;
                    realSeconds += hoursToNextSession * 3600 - Math.max(window, used);
                    sessionIndex++;
                    used = 0;
                }

                eventActiveSeconds = total;
                changeCash(-fuelCredits, 0, 'fuel');
                cost += fuelCredits;
                let damage = 0;
                let destroyed = 0;
                let fireTime = 0;
                const killedByRank = [0, 0, 0];

                while (destroyed < maxKillsPerSortie) {
                    const target = [0, 1, 2].find(rank => {
                        if (enemies[rank] === 0) {
                            return false;
                        }
                        const fire = duel(rank).seconds;
                        if (fireTime + fire + delay > window - used) {
                            return false;
                        }
                        if (droidAmount > 0) {
                            const preview = simulateDroid({
                                hull: currentHull,
                                shield: currentShield,
                                maximumHull,
                                amount: droidAmount,
                                cycle: droidCycle,
                                phase: relativeDroidPhase(),
                                targets: [{seconds: fire, damagePerSecond: ENEMY_DAMAGE[rank]}],
                            });
                            return preview.survived && preview.remainingHull + preview.remainingShield >=
                                (maximumHull + playerShield) * reserveFraction;
                        }
                        const nextDamage = fire * ENEMY_DAMAGE[rank] * 1.15;
                        return enemies[rank] > 0 && damage + nextDamage <=
                            (maximumHull + playerShield) * (1 - reserveFraction);
                    });
                    if (target === undefined) {
                        break;
                    }
                    const targetFight = duel(target);
                    const fire = targetFight.seconds;
                    enemyRestoredHull += targetFight.restoredHull;
                    if (droidAmount > 0) {
                        const fight = simulateDroid({
                            hull: currentHull,
                            shield: currentShield,
                            maximumHull,
                            amount: droidAmount,
                            cycle: droidCycle,
                            phase: relativeDroidPhase(),
                            targets: [{seconds: fire, damagePerSecond: ENEMY_DAMAGE[target]}],
                        });
                        currentHull = fight.remainingHull;
                        currentShield = fight.remainingShield;
                        restoredHull += fight.restoredHull;
                    }
                    advance(fire);
                    enemies[target]--;
                    if (enemyDroids) {
                        enemyInstances[target].shift();
                    }
                    destroyed++;
                    killedByRank[target]++;
                    fireTime += fire;
                    damage += fire * ENEMY_DAMAGE[target] * 1.15;
                    if (!enemies.some(Boolean)) {
                        break;
                    }
                }
                if (destroyed === 0) {
                    throw new Error('The loadout cannot destroy a target within the damage allowance.');
                }

                const won = !enemies.some(Boolean);
                const healthTrace = cashTrace && droidAmount > 0 ? {
                    hullAfterCombat: currentHull, shieldAfterCombat: currentShield,
                    maximumHull, maximumShield: playerShield,
                    droidAmount, droidCycle, droidPhaseAfterCombat: relativeDroidPhase(),
                } : null;
                const expandedLoot = fullLoot ? fullLoot.resolve({
                    state: lootState, killedByRank, collectionChance: 0.5, cargo,
                    traceItems: !!cashTrace,
                }) : null;
                const timing = serviceTiming ? serviceTiming({loot: expandedLoot, destroyed, won,
                    plannedServiceSeconds: delay}) : null;
                const serviceDelay = timing ? timing.totalSeconds : delay;
                const beforeRepair = timing ? timing.preRepairSpaceSeconds : travelBeforeRepair;
                if (!Number.isFinite(serviceDelay) || serviceDelay < 0 || !Number.isFinite(beforeRepair) ||
                    beforeRepair < 0 || beforeRepair > serviceDelay) throw new Error('Invalid service timing');
                if (timing && (!Number.isInteger(serviceDelay) || !Number.isInteger(beforeRepair)))
                    throw new Error('Service phases require whole-second ticks in this discrete model');
                const healingSeconds = droidAmount > 0 ? Math.min(serviceDelay, beforeRepair) : 0;
                if (healingSeconds > 0) {
                    const flight = simulateDroid({
                        hull: currentHull,
                        shield: currentShield,
                        maximumHull,
                        amount: droidAmount,
                        cycle: droidCycle,
                        phase: relativeDroidPhase(),
                        targets: [],
                        afterCombatSeconds: healingSeconds,
                    });
                    currentHull = flight.remainingHull;
                    restoredHull += flight.restoredHull;
                    if (won) {
                        seconds += healingSeconds;
                        realSeconds += healingSeconds;
                    } else {
                        advance(healingSeconds);
                    }
                }
                eventActiveSeconds = total + fireTime + healingSeconds;
                if (expandedLoot) changeCash(expandedLoot.rawCredits, 0, 'credit-packages');
                const repair = droidAmount > 0
                    ? Math.ceil(shieldTariff * (playerShield - currentShield) + hullTariff * (maximumHull - currentHull))
                    : Math.ceil(shieldTariff * Math.min(damage, playerShield) + hullTariff * Math.max(0, damage - playerShield));
                if (healthTrace) Object.assign(healthTrace, {
                    hullBeforePaidRepair: currentHull, shieldBeforePaidRepair: currentShield,
                    missingHullBeforePayment: maximumHull - currentHull,
                    missingShieldBeforePayment: playerShield - currentShield,
                    preRepairSpaceSeconds: healingSeconds,
                });
                cost += repair;
                changeCash(-repair, 0, 'repair');
                currentHull = maximumHull;
                currentShield = playerShield;

                let space = cargo;
                let loot = 0;
                for (let rank = 0; rank < 3; rank++) {
                    const candidates = killedByRank[rank] * WEAPON_SLOTS[rank];
                    for (let item = 0; item < candidates; item++) {
                        if (moneyRandom() > DROP_CHANCE[rank] * 0.5) {
                            continue;
                        }
                        const size = 8 + rank + Math.floor(moneyRandom() * 2);
                        if (size <= space) {
                            space -= size;
                            loot += weaponSalePrices[rank];
                        }
                    }
                }
                if (expandedLoot) loot = expandedLoot.saleCredits;
                changeCash(loot * (1 + vip), 0, 'equipment-sale');
                if (!won) {
                    const net = loot * (1 + vip) + (expandedLoot ? expandedLoot.rawCredits : 0) - repair - fuelCredits;
                    retreatNet += net;
                    retreatCount++;
                    if (net < 0) {
                        lossRetreats++;
                    }
                }

                if (won) {
                    let personal = 0;
                    for (let target = 0; target < destroyed; target++) {
                        if (moneyRandom() < 0.3) {
                            personal++;
                        }
                    }
                    const paid = moneyRandom() >= 0.05;
                    eventActiveSeconds = total + fireTime + serviceDelay;
                    changeCash(0, paid ? personal * (1 + missionBonus) * (1 + vip) : 0, 'mission');
                    seconds += serviceDelay - healingSeconds;
                    realSeconds += serviceDelay - healingSeconds;
                } else {
                    advance(serviceDelay - healingSeconds);
                }

                const duration = fireTime + serviceDelay;
                total += duration;
                const previousUsed = used;
                used += duration;
                serviceSecondsTotal += serviceDelay;
                if (previousUsed <= window && used > window) sessionOverruns++;
                maximumSessionOverrun = Math.max(maximumSessionOverrun, used - window);
                trips++;
                kills += destroyed;
                maximumKills = Math.max(maximumKills, destroyed);
                if (sortieTrace) sortieTrace.push({
                    sortie: trips, system: system + 1, activeSeconds: total,
                    fireSeconds: fireTime, serviceSeconds: serviceDelay, serviceTiming: timing,
                    destroyed, killedByRank: [...killedByRank], won,
                    fuelCredits, repairCredits: repair, saleCredits: loot,
                    rawCredits: expandedLoot ? expandedLoot.rawCredits : 0,
                    health: healthTrace,
                    loot: expandedLoot,
                    resourcesAfter: fullLoot ? fullLoot.snapshot(lootState) : null,
                    A: balanceWithoutReward, B: paidRewardUnits,
                });
                if (trips > 10000) {
                    throw new Error('The calculation exceeded its sortie limit.');
                }
            }

            path.push(total);
            if (system === 26) {
                let minimumA = Infinity;
                const reserveEnvelope = reserveLines ? [...reserveLines].sort((a, b) => a[0] - b[0])
                    .filter(([b, a]) => {
                        if (a >= minimumA) return false;
                        minimumA = a;
                        return true;
                    }).map(([b, a]) => [a, b]) : undefined;
                ledger = {
                    total, idle, trips, kills, cost, cash, need, minRate,
                    restoredHull, enemyRestoredHull, maximumKills, droidAmount,
                    retreatNet, retreatCount, lossRetreats,
                    startingReserveCredits, sessionOverruns, maximumSessionOverrun, serviceSecondsTotal,
                    fullLoot: fullLoot ? fullLoot.snapshot(lootState) : null,
                    cashTrace: cashTrace ? cashTrace.slice() : undefined,
                    sortieTrace: sortieTrace ? sortieTrace.slice() : undefined,
                    reserveEnvelope,
                    A: balanceWithoutReward,
                    B: paidRewardUnits,
                };
            }
        }
        results.push({path, ledger});
    }
    return results;
}

function summarize(results) {
    const quantiles = (key, round = Math.round) => {
        const sorted = results.map(row => row.ledger[key]).sort((a, b) => a - b);
        return [0.1, 0.5, 0.9].map(p => round(sorted[Math.ceil(p * sorted.length) - 1]));
    };
    return {
        sampleCount: results.length,
        quantileProbabilities: [0.1, 0.5, 0.9],
        totalSeconds: quantiles('total'),
        idleSeconds: quantiles('idle'),
        sorties: quantiles('trips'),
        kills: quantiles('kills'),
        grossCostCredits: quantiles('cost'),
        netCredits: quantiles('cash'),
        requiredReserveCredits: quantiles('need'),
        requiredBaseRewardCredits: quantiles('minRate', Math.ceil),
        fractionFittingReserve: results.filter(row => row.ledger.need <=
            (row.ledger.startingReserveCredits === undefined ? 25664 : row.ledger.startingReserveCredits)).length / results.length,
        fractionUnfixableByReward: results.filter(row => !Number.isFinite(row.ledger.minRate)).length / results.length,
    };
}

function simulateDefense({
    hullTariff = 8,
    shieldTariff = 1,
    delay = 56,
    cargo = 38,
    reward = 100,
    missionBonus = 0.1,
    useCombinedSortieCapacity = false,
    sampleCount = 2500,
    droidMin = 0,
    droidMax = droidMin,
    droidCycle = 10,
    travelBeforeRepair = 11,
    enemyDroids = false,
    profile = null,
    weaponSalePrices = [800, 900, 1000],
    fullLoot = null,
} = {}) {
    const selected = selectedProfile(profile);
    const {enemyDamage: ENEMY_DAMAGE, weaponSlots: WEAPON_SLOTS,
        playerShield, reserveFraction} = selected;
    const results = [];
    const simulateDroid = createDroidSimulator();
    const simulateEnemy = createDroidSimulator(simulateEnemyDuel);
    for (let run = 0; run < sampleCount; run++) {
        const lootState = fullLoot ? fullLoot.createState(run) : null;
        let groupSeed = 91427 + run;
        let moneySeed = 102511 + run;
        const groupRandom = () => {
            groupSeed = (Math.imul(groupSeed, 1664525) + 1013904223) >>> 0;
            return groupSeed / 4294967296;
        };
        const moneyRandom = () => {
            moneySeed = (Math.imul(moneySeed, 1664525) + 1013904223) >>> 0;
            return moneySeed / 4294967296;
        };
        const counts = [
            4 + Math.floor(groupRandom() * 3),
            4 + Math.floor(groupRandom() * 4),
            4 + Math.floor(groupRandom() * 4),
        ];
        const personalByRank = [0, 0, 0];
        for (let rank = 0; rank < 3; rank++) {
            for (let target = 0; target < counts[rank]; target++) {
                if (groupRandom() < 0.3) {
                    personalByRank[rank]++;
                }
            }
        }

        let droidSeed = 231571 + run;
        const droidRandom = () => {
            droidSeed = (Math.imul(droidSeed, 1664525) + 1013904223) >>> 0;
            return droidSeed / 4294967296;
        };
        const droidAmount = droidMin + Math.floor(droidRandom() * (droidMax - droidMin + 1));
        const droidPhase = 1 + Math.floor(droidRandom() * droidCycle);
        let enemySeed = 311519 + run;
        const enemyRandom = () => {
            enemySeed = (Math.imul(enemySeed, 1664525) + 1013904223) >>> 0;
            return enemySeed / 4294967296;
        };
        const maximumHull = selected.playerHull;
        let currentHull = maximumHull;
        let currentShield = playerShield;
        let elapsed = 0;
        let restoredHull = 0;
        let enemyRestoredHull = 0;

        function phaseNow() {
            return ((droidPhase - elapsed - 1) % droidCycle + droidCycle) % droidCycle + 1;
        }

        function plannedFight(rank, fire) {
            return simulateDroid({
                hull: currentHull,
                shield: currentShield,
                maximumHull,
                amount: droidAmount,
                cycle: droidCycle,
                phase: phaseNow(),
                targets: [{seconds: fire, damagePerSecond: ENEMY_DAMAGE[rank]}],
            });
        }

        let damage = 0;
        let targets = 0;
        let fireSeconds = 0;
        let repair = 0;
        let trips = 0;
        function finishSortie(final = false) {
            if (targets === 0) {
                return;
            }
            if (droidAmount > 0) {
                const healingSeconds = final
                    ? Math.max(delay, 540 - elapsed)
                    : Math.min(delay, travelBeforeRepair);
                const flight = simulateDroid({
                    hull: currentHull,
                    shield: currentShield,
                    maximumHull,
                    amount: droidAmount,
                    cycle: droidCycle,
                    phase: phaseNow(),
                    targets: [],
                    afterCombatSeconds: healingSeconds,
                });
                restoredHull += flight.restoredHull;
                repair += Math.ceil(shieldTariff * (playerShield - currentShield) + hullTariff * (maximumHull - flight.remainingHull));
                currentHull = maximumHull;
                currentShield = playerShield;
                elapsed += Math.max(delay, healingSeconds);
            } else {
                repair += Math.ceil(shieldTariff * Math.min(damage, playerShield) + hullTariff * Math.max(0, damage - playerShield));
                elapsed += delay;
            }
            trips++;
            damage = 0;
            targets = 0;
        }
        for (let rank = 0; rank < 3; rank++) {
            for (let target = 0; target < personalByRank[rank]; target++) {
                const enemyAmount = enemyDroids ? selected.enemyDroidMin[rank] + Math.floor(enemyRandom() *
                    (selected.enemyDroidMax[rank] - selected.enemyDroidMin[rank] + 1)) : 0;
                const enemyPhase = enemyDroids ? 1 + Math.floor(enemyRandom() * droidCycle) : 1;
                function targetDuel() {
                    return simulateEnemy({
                        defense: selected.enemyDefense[rank], maximumShield: selected.enemyShield[rank],
                        damagePerSecond: selected.outgoing,
                        amount: enemyAmount,
                        cycle: droidCycle,
                        phase: ((enemyPhase - elapsed - 1) % droidCycle + droidCycle) % droidCycle + 1,
                    });
                }
                let fire = targetDuel().seconds;
                if (droidAmount > 0) {
                    let fight = plannedFight(rank, fire);
                    if (!fight.survived || fight.remainingHull + fight.remainingShield <
                        (maximumHull + playerShield) * reserveFraction) {
                        finishSortie();
                        fire = targetDuel().seconds;
                        fight = plannedFight(rank, fire);
                    }
                    if (!fight.survived) {
                        throw new Error('The loadout cannot survive its assigned defense target.');
                    }
                    currentHull = fight.remainingHull;
                    currentShield = fight.remainingShield;
                    restoredHull += fight.restoredHull;
                } else if (targets === 3 || damage + fire * ENEMY_DAMAGE[rank] * 1.15 >
                    (maximumHull + playerShield) * (1 - reserveFraction)) {
                    finishSortie();
                    fire = targetDuel().seconds;
                }
                enemyRestoredHull += targetDuel().restoredHull;
                damage += fire * ENEMY_DAMAGE[rank] * 1.15;
                fireSeconds += fire;
                elapsed += fire;
                targets++;
            }
        }
        finishSortie(true);

        // Combined capacity is an unloading bound. Loot timing is not simulated here.
        let space = useCombinedSortieCapacity ? cargo * Math.max(1, trips) : cargo;
        let loot = 0;
        for (let rank = 0; rank < 3; rank++) {
            for (let item = 0; item < counts[rank] * WEAPON_SLOTS[rank]; item++) {
                if (moneyRandom() > DROP_CHANCE[rank] * 0.2) {
                    continue;
                }
                const size = 8 + rank + Math.floor(moneyRandom() * 2);
                if (size <= space) {
                    space -= size;
                    loot += weaponSalePrices[rank];
                }
            }
        }
        const expandedLoot = fullLoot ? fullLoot.resolve({
            state: lootState, killedByRank: counts, collectionChance: 0.2,
            cargo: useCombinedSortieCapacity ? cargo * Math.max(1, trips) : cargo,
        }) : null;
        if (expandedLoot) loot = expandedLoot.saleCredits;
        const rawCredits = expandedLoot ? expandedLoot.rawCredits : 0;
        const personal = personalByRank.reduce((sum, count) => sum + count, 0);
        const paidUnits = personal * (1 + missionBonus) * (moneyRandom() < 0.05 ? 0 : 1);
        results.push({
            counts, personalByRank, personal, trips, fireSeconds, repair, loot, paidUnits,
            base: loot + rawCredits - repair,
            net: loot + rawCredits - repair + paidUnits * reward,
            seconds: Math.max(540, elapsed),
            restoredHull, enemyRestoredHull, droidAmount,
            rawCredits, fullLoot: fullLoot ? fullLoot.snapshot(lootState) : null,
        });
    }
    return results;
}

function simulateEnemyDuel({
    rank,
    amount = 0,
    cycle = 10,
    phase = 1,
    defense = ENEMY_DEFENSE[rank],
    maximumShield = ENEMY_SHIELD[rank],
    damagePerSecond = 265.5,
}) {
    if (amount === 0) {
        return {seconds: Math.ceil(defense / damagePerSecond), restoredHull: 0};
    }
    let shield = maximumShield;
    const maximumHull = defense - shield;
    let hull = maximumHull;
    let seconds = 0;
    let restoredHull = 0;
    while (hull > 0) {
        seconds++;
        const absorbed = Math.min(shield, damagePerSecond);
        shield -= absorbed;
        hull -= damagePerSecond - absorbed;
        if (hull <= 0) {
            break;
        }
        if (seconds >= phase && (seconds - phase) % cycle === 0) {
            const restored = Math.min(amount, maximumHull - hull);
            hull += restored;
            restoredHull += restored;
        }
    }
    return {seconds, restoredHull};
}

function expectedKillsForWeaponHold({
    weaponSlots = 4,
    dropChance = 0.47,
    collectionChance = 0.5,
    weaponCapacity = 4,
} = {}) {
    const probability = dropChance * collectionChance;
    if (probability === 0) {
        return Infinity;
    }
    const pickedProbabilities = [];
    let coefficient = 1;
    for (let picked = 0; picked <= weaponSlots; picked++) {
        pickedProbabilities.push(coefficient * probability ** picked *
            (1 - probability) ** (weaponSlots - picked));
        coefficient *= (weaponSlots - picked) / (picked + 1);
    }
    const expected = Array(weaponCapacity + 1).fill(0);
    for (let held = weaponCapacity - 1; held >= 0; held--) {
        let future = 1;
        for (let picked = 1; picked <= weaponSlots && held + picked < weaponCapacity; picked++) {
            future += pickedProbabilities[picked] * expected[held + picked];
        }
        expected[held] = future / (1 - pickedProbabilities[0]);
    }
    return expected[0];
}

function simulateDroidCombat({
    hull = 289,
    shield = 575,
    maximumHull = hull,
    amount = 34,
    cycle = 10,
    phase = 1,
    damageMultiplier = 1.15,
    recoverAfterCombat = false,
    afterCombatSeconds = 0,
    targets = [
        {seconds: 11, damagePerSecond: 15.25},
        {seconds: 15, damagePerSecond: 15.66},
        {seconds: 17, damagePerSecond: 16.01},
    ],
} = {}) {
    let elapsed = 0;
    let restoredHull = 0;
    let survived = true;

    function tick(incomingDamage) {
        elapsed++;
        const absorbed = Math.min(shield, incomingDamage);
        shield -= absorbed;
        hull -= incomingDamage - absorbed;
        if (hull <= 0) {
            survived = false;
            return false;
        }
        if (cycle > 0 && elapsed >= phase && (elapsed - phase) % cycle === 0) {
            const restored = Math.min(amount, maximumHull - hull);
            hull += restored;
            restoredHull += restored;
        }
        return true;
    }

    const damageSequence = targets.flatMap(target =>
        Array(target.seconds).fill(target.damagePerSecond * damageMultiplier),
    );
    for (const damage of damageSequence) {
        if (!tick(damage)) {
            break;
        }
    }
    const combatSeconds = elapsed;
    if (survived) {
        for (let second = 0; second < afterCombatSeconds; second++) {
            tick(0);
        }
    }
    if (recoverAfterCombat && cycle > 0 && amount > 0 && survived && hull < maximumHull - 1e-8) {
        const missingHull = maximumHull - hull;
        const cyclesNeeded = Math.ceil(missingHull / amount);
        const cyclesPassed = Math.max(0, Math.floor((elapsed - phase) / cycle) + 1);
        const nextRepair = phase + cyclesPassed * cycle;
        elapsed = nextRepair + (cyclesNeeded - 1) * cycle;
        restoredHull += missingHull;
        hull = maximumHull;
    }
    return {
        survived,
        remainingHull: Math.max(0, hull),
        remainingShield: shield,
        restoredHull,
        combatSeconds,
        elapsedSeconds: elapsed,
        fullHullRecoverySeconds: survived && hull >= maximumHull - 1e-8 ? elapsed : null,
    };
}

function countSameLevelWins({hull, shield, amount, cycle, phase, seconds, damage, reserveFraction}) {
    const maximumHull = hull;
    const totalDefense = hull + shield;
    const visited = new Set();
    let elapsed = 0;
    let count = 0;
    for (;;) {
        const key = JSON.stringify([hull, shield, elapsed % cycle]);
        if (visited.has(key)) {
            return {count, unbounded: true};
        }
        visited.add(key);
        const fight = simulateDroidCombat({
            hull, shield, maximumHull, amount, cycle,
            phase: ((phase - elapsed - 1) % cycle + cycle) % cycle + 1,
            damageMultiplier: 1,
            targets: [{seconds, damagePerSecond: damage}],
        });
        if (!fight.survived || fight.remainingHull + fight.remainingShield < totalDefense * reserveFraction) {
            return {count, unbounded: false};
        }
        hull = fight.remainingHull;
        shield = fight.remainingShield;
        elapsed += seconds;
        count++;
    }
}

function analyzeReferenceTrio({
    level,
    ranks,
    enemyDamage = REFERENCE_ENEMY_DAMAGE,
    cycle = 10,
    maneuverMultiplier = 1,
    combinedMultiplier = 1 / 0.9,
    reserveFraction = level === 1 ? 0.05 : 0.1,
    profile = null,
}) {
    const row = profile && profile.levels[level - 1];
    const playerHull = row ? (row.hullMin + row.hullMax) / 2 : REFERENCE_PLAYER_HULL[level - 1];
    const playerShield = row ? row.shieldMax : 125 + 50 * (level - 1);
    if (profile) {
        enemyDamage = profile.levels.map(value => value.enemyDamage);
    }
    const totalDefense = playerHull + playerShield;
    const outgoing = row ? row.playerWeapons * row.playerWeaponPower * 0.9
        : REFERENCE_WEAPON_SLOTS[level - 1] * REFERENCE_WEAPON_POWER[level - 1] * 0.9;

    function possibleDurations(enemyLevel) {
        const enemy = profile && profile.levels[enemyLevel - 1];
        const durations = new Set();
        for (let amount = enemy ? enemy.droidMin : 5 + 3 * (enemyLevel - 1);
            amount <= (enemy ? enemy.droidMax : 7 + 3 * (enemyLevel - 1)); amount++) {
            for (let phase = 1; phase <= cycle; phase++) {
                durations.add(simulateEnemyDuel({
                    defense: enemy ? enemy.enemyDefense : REFERENCE_ENEMY_DEFENSE[enemyLevel - 1],
                    maximumShield: enemy ? enemy.enemyShield : 125 + 50 * (enemyLevel - 1),
                    damagePerSecond: outgoing,
                    amount, cycle, phase,
                }).seconds);
            }
        }
        return [...durations].sort((a, b) => a - b);
    }

    const durations = ranks.map(possibleDurations);
    const combinations = durations.reduce((previous, choices) =>
        previous.flatMap(prefix => choices.map(seconds => [...prefix, seconds])), [[]],
    );
    const separatedRemaining = [];
    const combinedRemaining = [];
    const deathLeads = [];
    for (const times of combinations) {
        const fullDuration = times.reduce((sum, seconds) => sum + seconds, 0);
        for (let phase = 1; phase <= cycle; phase++) {
            const separated = simulateDroidCombat({
                hull: playerHull,
                shield: playerShield,
                amount: row ? row.droidMin : 5 + 3 * (level - 1),
                cycle, phase,
                damageMultiplier: maneuverMultiplier,
                targets: ranks.map((enemyLevel, index) => ({
                    seconds: times[index],
                    damagePerSecond: enemyDamage[enemyLevel - 1],
                })),
            });
            separatedRemaining.push(separated.survived
                ? separated.remainingHull + separated.remainingShield : 0);

            const combined = simulateDroidCombat({
                hull: playerHull,
                shield: playerShield,
                amount: row ? row.droidMax : 7 + 3 * (level - 1),
                cycle, phase,
                damageMultiplier: combinedMultiplier,
                targets: times.map((seconds, index) => ({
                    seconds,
                    damagePerSecond: ranks.slice(index).reduce(
                        (sum, enemyLevel) => sum + enemyDamage[enemyLevel - 1], 0,
                    ),
                })),
            });
            combinedRemaining.push(combined.survived
                ? combined.remainingHull + combined.remainingShield : 0);
            deathLeads.push(combined.survived ? 0 : fullDuration - combined.combatSeconds);
        }
    }
    const totalTimes = combinations.map(times => times.reduce((sum, seconds) => sum + seconds, 0));
    const sameLevelDurations = possibleDurations(level);
    const sameLevelWins = [];
    for (let amount = row ? row.droidMin : 5 + 3 * (level - 1);
        amount <= (row ? row.droidMax : 7 + 3 * (level - 1)); amount++) {
        for (let phase = 1; phase <= cycle; phase++) {
            sameLevelWins.push(countSameLevelWins({
                hull: playerHull,
                shield: playerShield,
                amount, cycle, phase,
                seconds: Math.max(...sameLevelDurations),
                damage: enemyDamage[level - 1],
                reserveFraction,
            }));
        }
    }
    const killCounts = sameLevelWins.map(result => result.unbounded ? Infinity : result.count);
    return {
        level, ranks, reserveFraction,
        sameLevelDuelSeconds: sameLevelDurations,
        sameLevelKills: [Math.min(...killCounts), Math.max(...killCounts)],
        unboundedSameLevelCases: sameLevelWins.filter(result => result.unbounded).length,
        trioSeconds: [Math.min(...totalTimes), Math.max(...totalTimes)],
        maneuverRemainingPercent: [Math.min(...separatedRemaining), Math.max(...separatedRemaining)]
            .map(value => value * 100 / totalDefense),
        allManeuverCasesMeetReserve: separatedRemaining.every(value => value >= totalDefense * reserveFraction),
        combinedSurvivors: combinedRemaining.filter(value => value > 0).length,
        combinedCases: combinedRemaining.length,
        minimumDeathLeadSeconds: Math.min(...deathLeads),
    };
}

module.exports = {
    createGrowthProfile,
    simulateOfflinePopulation,
    simulateDefense,
    simulateDroidCombat,
    simulateEnemyDuel,
    expectedKillsForWeaponHold,
    analyzeReferenceTrio,
    countSameLevelWins,
    summarize,
};

if (require.main === module) {
    for (const delay of [56, 80]) {
        for (const minutes of [29, 30]) {
            for (const missionBonus of [0, 0.1]) {
                const parameters = {
                    delay,
                    window: minutes * 60,
                    systems: 27,
                    period: 70,
                    hullTariff: 8,
                    reward: 9500,
                    missionBonus,
                    droidMin: 29,
                    droidMax: 31,
                    droidCycle: 10,
                    enemyDroids: true,
                };
                const results = simulateOfflinePopulation(parameters);
                process.stdout.write(JSON.stringify({parameters, ...summarize(results)}) + '\n');
            }
        }
    }
}
