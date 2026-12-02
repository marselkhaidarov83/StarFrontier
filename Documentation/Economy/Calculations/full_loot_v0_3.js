/* Complete supported loot categories in one cargo allocation. Mathematical model only.
 * Collection and deposit policies describe player choices; they are not game restrictions.
 */
const source = require('./loot_source_snapshot_v0_3.json');
const integerProfile = require('./integer_profile_snapshot_v0_2.json');

const SLOT_NAMES = ['engine', 'tank', 'radar', 'scanner', 'droid', 'grabber', 'shield'];
const COMPONENT_SHARES = [0.175, 0.15, 0.025, 0.025, 0.025, 0.10, 0.1875];
const ASTRALITE_IDS = ['item_astralite_ai_01', 'item_astralite_ancients_01', 'item_astralite_infected_01'];

function priceCurve({scale = 1, equipmentBudgets = null, weaponPrices = null} = {}) {
    // Late ranks preserve the earlier total installed weapon valuation before cargo limits.
    // Early ranks are provisional; their sortie costs are recalibrated separately.
    const budgets = equipmentBudgets || [3000, 5000, 7000, 9500, 12000, 14500, 17500, 20400, 22800, 31500];
    const weapons = weaponPrices || Array.from({length: 10}, (_, index) =>
        Math.round((940 + 1060 * index / 9) / 10) * 10);
    return integerProfile.profile.levels.map((row, index) => {
        const total = Math.round(budgets[index] * scale);
        const weapon = Math.round(weapons[index] * scale);
        const componentBudget = total - weapon * row.npcWeapons;
        if (componentBudget <= 0) throw new Error('Weapon allocation exceeds installed budget');
        const components = COMPONENT_SHARES.map(share => Math.round(componentBudget * share / 0.6875));
        components[6] += total - weapon * row.npcWeapons - components.reduce((a, b) => a + b, 0);
        return {level: index + 1, installedBudget: total, weapon, components};
    });
}

function createFullLootModel({
    scale = 1,
    equipmentBudgets = null,
    weaponPrices = null,
    cargoCapacity = 156,
    gearQuota = 76,
    carriedAstralites = 28,
    resourcePickup = 0.3,
    astralitePickup = resourcePickup,
    currencyPickup = resourcePickup,
    cargoPickup = resourcePickup,
    maxObjectMass = 87,
    depositAfterSortie = true,
    proposedEnemyCredits = true,
    proposedAllyCurrencies = true,
    priceMode = 'proposed',
    priority = 'slot-order',
    enemyLevelMap = [8, 9, 10],
} = {}) {
    if (![cargoCapacity, gearQuota, carriedAstralites, maxObjectMass].every(x => x >= 0) ||
        carriedAstralites > cargoCapacity || resourcePickup < 0 || resourcePickup > 1 ||
        !['slot-order', 'value-per-mass'].includes(priority) ||
        !['current', 'proposed'].includes(priceMode)) throw new Error('Invalid loot policy');
    const curve = priceCurve({scale, equipmentBudgets, weaponPrices});
    const groups = new Map(integerProfile.proposedGroups.map(group => [group.id, group]));
    const actors = new Map(source.actors.map(actor => [actor.id, actor]));
    const enemies = Array.from({length: 10}, (_, index) => source.actors.filter(actor => actor.enemy && actor.level === index + 1));
    // Managed additions are evaluated below. Remove an existing matching row so a later
    // source refresh after asset application cannot grant the same package twice.
    function tableFor(actor) {
        const table = source.tables[actor.lootTable];
        return {...table, rules: table.rules.map(rule => ({...rule,
            generated: rule.generated.filter(entry => {
                if (rule.threshold !== 100) return true;
                if (actor.enemy && proposedEnemyCredits && entry.kind === 20) return false;
                if (!actor.enemy && proposedAllyCurrencies &&
                    (entry.kind === 30 || entry.kind === 0 && ASTRALITE_IDS.includes(entry.itemId))) return false;
                return true;
            }),
        }))};
    }
    const effectiveTables = new Map(source.actors.map(actor => [actor.id, tableFor(actor)]));

    function createState(run = 0) {
        return {
            seed: (501793 + run) >>> 0,
            carried: [carriedAstralites, 0, 0], stored: [0, 0, 0],
            initialAstralites: carriedAstralites,
            credits: 0, diamonds: 0, astralitesCollected: 0,
            equipmentCredits: 0, itemCredits: 0,
            weaponsSold: 0, componentsSold: 0, objectsPicked: 0,
            equipmentDropped: 0, equipmentSelectedBeforeCargo: 0,
            skippedMass: 0, missedValueDueToCargo: 0,
        };
    }
    function random(state) {
        state.seed = (Math.imul(state.seed, 1664525) + 1013904223) >>> 0;
        return state.seed / 4294967296;
    }
    function choose(state, list) { return list[Math.floor(random(state) * list.length)]; }
    function roll(state, low, high) { return low + Math.floor(random(state) * (high - low + 1)); }
    function salePrice(item, actor, table) {
        let price;
        if (item.enemyOnly && priceMode === 'proposed') {
            const row = curve[actor.level - 1];
            price = item.kind === 'weapon' ? row.weapon : row.components[item.slot];
        } else {
            const quotes = source.marketPrices[item.id] || [];
            const preferred = quotes.find(quote => quote.source.includes('station_ranger_base'));
            price = (preferred || quotes[0] || {}).newPrice || (actor.enemy ? 0 : item.basePrice) || 0;
        }
        const durability = table.initialEquipmentDurability < 0 ? item.maximumDurability
            : Math.min(item.maximumDurability, table.initialEquipmentDurability);
        return price > 0 ? Math.max(1, Math.floor(price * durability / Math.max(1, item.maximumDurability) + 0.5)) : 0;
    }

    function resolve({state, killedByRank, collectionChance = 0.5, cargo = cargoCapacity,
        actorIds = null, defeatedLoadouts = null, traceItems = false}) {
        const effectiveCargo = cargo === Infinity ? Infinity : Math.min(cargo, cargoCapacity);
        const quota = effectiveCargo === Infinity ? Infinity : Math.min(gearQuota,
            Math.max(0, effectiveCargo - state.carried.reduce((a, b) => a + b, 0)));
        const resourceLimit = effectiveCargo === Infinity ? Infinity : Math.max(0,
            effectiveCargo - state.carried.reduce((a, b) => a + b, 0) - quota);
        const selected = [];
        const result = {saleCredits: 0, rawCredits: 0, diamonds: 0, astralites: [0, 0, 0],
                        gearMass: 0, astraliteMass: 0, weapons: 0, components: 0,
                        itemCredits: 0, objects: 0, skippedValue: 0, skippedMass: 0};
        result.equipmentDropped = 0;
        result.equipmentSelectedBeforeCargo = 0;
        if (traceItems) result.soldItems = [];
        const killed = actorIds ? actorIds.map(id => actors.get(id)) : killedByRank.flatMap((count, index) =>
            Array.from({length: count}, () => choose(state, enemies[enemyLevelMap[index] - 1])));
        if (killed.some(actor => !actor)) throw new Error('Unknown loot actor');

        if (defeatedLoadouts && defeatedLoadouts.length !== killed.length) throw new Error('Loot/loadout count mismatch');
        for (const [actorIndex, actor] of killed.entries()) {
            const loadout = defeatedLoadouts?.[actorIndex];
            const table = effectiveTables.get(actor.id);
            const hull = choose(state, actor.hulls);
            const groupId = choose(state, actor.weaponGroups);
            const proposed = groups.get(groupId);
            const current = source.weaponGroups[groupId];
            const weaponIds = (loadout?.weapons || (proposed ? proposed.weapons : current.weapons)).slice(0, hull.weaponSlots);
            const installed = new Map(hull.slots.map(slot => [slot.slot, choose(state, slot.equipment)]));
            if (loadout?.engine) installed.set(0, loadout.engine);
            const faction = actor.id.includes('_ancients_') ? 1 : actor.id.includes('_infected_') ? 2 : 0;
            const seenBatches = new Set();
            for (const rule of table.rules) {
                for (const entry of rule.generated) {
                    if (random(state) >= entry.chance) continue;
                    const amount = roll(state, entry.low, entry.high);
                    const itemFaction = entry.kind === 0 ? ASTRALITE_IDS.indexOf(entry.itemId) : -1;
                    const isAstralite = entry.kind === 40 || itemFaction >= 0;
                    const pickup = isAstralite ? astralitePickup : entry.kind === 0 ? cargoPickup : currencyPickup;
                    if (random(state) >= pickup) continue;
                    if (entry.kind === 20) result.rawCredits += amount;
                    else if (entry.kind === 30) result.diamonds += amount;
                    else if (entry.kind === 40 && actor.enemy) selected.push({kind: 'astralite', mass: amount, amount, faction});
                    else if (entry.kind === 0 && itemFaction >= 0) selected.push({kind: 'astralite',
                        mass: amount * source.items[entry.itemId].cargoSize, amount, faction: itemFaction});
                    else if (entry.kind === 0 && source.items[entry.itemId]) {
                        const item = source.items[entry.itemId];
                        selected.push({kind: 'item', id: entry.itemId, actorId: actor.id, quantity: amount,
                            mass: amount * item.cargoSize, value: amount * item.basePrice});
                    }
                    else throw new Error('Unsupported generated loot kind ' + entry.kind);
                    if (entry.kind === 20 || entry.kind === 30) result.objects++;
                }
                for (const chance of rule.cargoBatches) {
                    const index = chance.batchNumber - 1;
                    if (seenBatches.has(index) || random(state) >= chance.chance) continue;
                    seenBatches.add(index);
                    if (random(state) >= cargoPickup) continue;
                    const batch = table.initialCargo[index];
                    if (!batch) throw new Error('Unknown initial cargo batch');
                    selected.push({kind: 'item', mass: batch.unitMass * batch.quantity,
                                   value: batch.basePrice * batch.quantity, id: batch.itemId,
                                   quantity: batch.quantity, actorId: actor.id});
                }
                for (const chance of rule.equipment) {
                    const id = chance.isComponent ? installed.get(chance.slot) : weaponIds[chance.slot];
                    if (!id || random(state) >= chance.chance) continue;
                    result.equipmentDropped++;
                    if (random(state) >= collectionChance) continue;
                    result.equipmentSelectedBeforeCargo++;
                    const item = source.equipment[id];
                    const mass = roll(state, item.cargoMin, item.cargoMax);
                    selected.push({kind: item.kind, mass, value: salePrice(item, actor, table), id,
                                   actorId: actor.id, quantity: 1});
                }
            }
            if (actor.enemy && proposedEnemyCredits && random(state) < 0.5 && random(state) < currencyPickup) {
                result.rawCredits += 200 + 40 * (actor.level - 1);
                result.objects++;
            }
            if (!actor.enemy && proposedAllyCurrencies) {
                if (random(state) < (5 + 2 * actor.level) / 100 && random(state) < currencyPickup) {
                    result.diamonds += Math.ceil(actor.level / 3);
                    result.objects++;
                }
                for (let faction = 0; faction < 3; faction++) {
                    if (random(state) < 0.05 && random(state) < astralitePickup) {
                        const amount = roll(state, actor.level, actor.level + 1);
                        selected.push({kind: 'astralite', mass: amount, amount, faction});
                    }
                }
            }
        }

        const astralites = selected.filter(item => item.kind === 'astralite');
        const saleable = selected.filter(item => item.kind !== 'astralite');
        if (priority === 'value-per-mass') saleable.sort((a, b) => b.value / b.mass - a.value / a.mass);
        // The same limits apply in both orderings. They are a chosen collection policy.
        for (const item of astralites) {
            if (item.mass > maxObjectMass || result.astraliteMass + item.mass > resourceLimit) {
                result.skippedMass += item.mass;
                continue;
            }
            result.astralites[item.faction] += item.amount;
            result.astraliteMass += item.mass;
            result.objects++;
        }
        for (const item of saleable) {
            if (item.mass > maxObjectMass || result.gearMass + item.mass > quota) {
                result.skippedMass += item.mass;
                result.skippedValue += item.value;
                continue;
            }
            result.gearMass += item.mass;
            result.saleCredits += item.value;
            if (traceItems) result.soldItems.push({...item});
            if (item.kind === 'weapon') result.weapons++;
            if (item.kind === 'component') result.components++;
            if (item.kind === 'item') result.itemCredits += item.value;
            result.objects++;
        }
        state.credits += result.rawCredits;
        state.diamonds += result.diamonds;
        state.equipmentCredits += result.saleCredits - result.itemCredits;
        state.itemCredits += result.itemCredits;
        state.weaponsSold += result.weapons;
        state.componentsSold += result.components;
        state.objectsPicked += result.objects;
        state.equipmentDropped += result.equipmentDropped;
        state.equipmentSelectedBeforeCargo += result.equipmentSelectedBeforeCargo;
        state.skippedMass += result.skippedMass;
        state.missedValueDueToCargo += result.skippedValue;
        for (let faction = 0; faction < 3; faction++) {
            const amount = result.astralites[faction];
            state.astralitesCollected += amount;
            if (depositAfterSortie) state.stored[faction] += amount;
            else state.carried[faction] += amount;
        }
        return result;
    }
    function snapshot(state) {
        return {...state, carried: [...state.carried], stored: [...state.stored]};
    }
    function expectedActorYield(actorId, equipmentPickup = 0.5) {
        const actor = actors.get(actorId);
        if (!actor) throw new Error('Unknown loot actor ' + actorId);
        const table = effectiveTables.get(actor.id);
        const result = {actorId, level: actor.level, enemy: actor.enemy,
            creditPackages: 0, diamonds: 0, astralites: 0, itemCredits: 0,
            equipmentCredits: 0, weaponCount: 0, componentCount: 0};
        for (const rule of table.rules) {
            for (const entry of rule.generated) {
                const amount = (entry.low + entry.high) / 2 * entry.chance;
                if (entry.kind === 20) result.creditPackages += amount * currencyPickup;
                else if (entry.kind === 30) result.diamonds += amount * currencyPickup;
                else if (entry.kind === 40 && actor.enemy) result.astralites += amount * astralitePickup;
                else if (entry.kind === 0 && ASTRALITE_IDS.includes(entry.itemId)) result.astralites += amount * astralitePickup;
                else if (entry.kind === 0 && source.items[entry.itemId]) result.itemCredits +=
                    amount * source.items[entry.itemId].basePrice * cargoPickup;
                else throw new Error('Unsupported expectation kind ' + entry.kind);
            }
            for (const chance of rule.cargoBatches) {
                const batch = table.initialCargo[chance.batchNumber - 1];
                result.itemCredits += batch.basePrice * batch.quantity * chance.chance * cargoPickup;
            }
            for (const hull of actor.hulls) {
                const hullWeight = 1 / actor.hulls.length;
                for (const chance of rule.equipment) {
                    if (chance.isComponent) {
                        const slot = hull.slots.find(row => row.slot === chance.slot);
                        if (!slot) continue;
                        for (const id of slot.equipment) {
                            const weight = hullWeight / slot.equipment.length * chance.chance * equipmentPickup;
                            result.equipmentCredits += salePrice(source.equipment[id], actor, table) * weight;
                            result.componentCount += weight;
                        }
                    } else {
                        for (const groupId of actor.weaponGroups) {
                            const group = groups.get(groupId) || source.weaponGroups[groupId];
                            const id = group.weapons.slice(0, hull.weaponSlots)[chance.slot];
                            if (!id) continue;
                            const weight = hullWeight / actor.weaponGroups.length * chance.chance * equipmentPickup;
                            result.equipmentCredits += salePrice(source.equipment[id], actor, table) * weight;
                            result.weaponCount += weight;
                        }
                    }
                }
            }
        }
        if (actor.enemy && proposedEnemyCredits) {
            result.creditPackages += (200 + 40 * (actor.level - 1)) * 0.5 * currencyPickup;
        }
        if (!actor.enemy && proposedAllyCurrencies) {
            result.diamonds += Math.ceil(actor.level / 3) * (5 + 2 * actor.level) / 100 * currencyPickup;
            result.astralites += (actor.level + 0.5) * 0.15 * astralitePickup;
        }
        result.totalGrossCredits = result.creditPackages + result.itemCredits + result.equipmentCredits;
        return {...result, bounds: 'Before cargo limits, physical retrieval and travel/repair costs'};
    }
    const proposedCatalog = Object.values(source.equipment).filter(item => item.enemyOnly).map(item => ({
        equipmentId: item.id, path: item.path, Allied: false,
        Weapon: item.kind === 'weapon' ? {guid: item.guid, fileID: 11400000, type: 2} : {fileID: 0},
        Component: item.kind === 'component' ? {guid: item.guid, fileID: 11400000, type: 2} : {fileID: 0},
        NewPrice: item.kind === 'weapon' ? curve[item.level - 1].weapon : curve[item.level - 1].components[item.slot],
        currentPriceSources: (source.marketPrices[item.id] || []).length,
    }));
    const proposedGeneratedRows = source.actors.map(actor => ({
        actorId: actor.id, lootTable: actor.lootTable, path: source.tables[actor.lootTable].path,
        operation: 'upsert-at-100-percent-by-kind-and-item',
        DamageThresholdPercent: 100,
        appendGenerated: actor.enemy ? (proposedEnemyCredits ? [{
            Kind: 20, MinAmount: 200 + 40 * (actor.level - 1),
            MaxAmount: 200 + 40 * (actor.level - 1), ChancePercent: 50,
        }] : []) : (proposedAllyCurrencies ? [{
            Kind: 30, MinAmount: Math.ceil(actor.level / 3), MaxAmount: Math.ceil(actor.level / 3),
            ChancePercent: 5 + 2 * actor.level,
        }, ...ASTRALITE_IDS.map(id => ({
            Kind: 0, Item: {fileID: 11400000, guid: source.items[id].guid, type: 2},
            ItemConfigId: id, MinAmount: actor.level, MaxAmount: actor.level + 1, ChancePercent: 5,
        }))] : []),
    })).filter(row => row.appendGenerated.length);
    return {createState, resolve, snapshot, expectedActorYield, curve, proposedCatalog, proposedGeneratedRows,
        parameters: {scale, cargoCapacity, gearQuota, carriedAstralites, resourcePickup,
                     astralitePickup, currencyPickup, cargoPickup, maxObjectMass,
                     depositAfterSortie, proposedEnemyCredits, proposedAllyCurrencies, priceMode, priority, enemyLevelMap}};
}
module.exports = {createFullLootModel, priceCurve, SLOT_NAMES};
