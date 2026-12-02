/*
 * Exact expected cargo allocation for a selected sortie composition.
 * Policies are alternatives chosen by the player, not automatic collection rules.
 * No game assets are modified. Currency containers and non-weapon equipment are excluded.
 */
function cargoAllocation({
    enemies,
    capacity = 156,
    carriedAstralites = 0,
    reservedForWeapons = 0,
    astralitePickup = 0.3,
    equipmentPickup = 0.5,
}) {
    if (capacity < 0 || carriedAstralites < 0 || carriedAstralites > capacity ||
        reservedForWeapons < 0 || reservedForWeapons > capacity - carriedAstralites) {
        throw new Error('Invalid cargo allocation');
    }
    const available = capacity - carriedAstralites;
    const astraliteLimit = available - reservedForWeapons;
    let states = new Map([[0, {p: 1, value: 0}]]);
    function add(next, used, p, value) {
        const previous = next.get(used) || {p: 0, value: 0};
        previous.p += p;
        previous.value += value;
        next.set(used, previous);
    }
    function advance(choices, limit, creditValue = 0) {
        const next = new Map();
        for (const [used, state] of states) {
            for (const choice of choices) {
                const accepted = used + choice.size <= limit ? choice.size : 0;
                add(next, used + accepted, state.p * choice.p,
                    (state.value + state.p * (accepted > 0 ? creditValue : 0)) * choice.p);
            }
        }
        states = next;
    }
    for (const enemy of enemies) {
        for (const pack of enemy.astralites) {
            const p = pack.chance / 100 * astralitePickup;
            advance([
                {size: 0, p: 1 - p},
                ...Array.from({length: pack.high - pack.low + 1}, (_, index) =>
                    ({size: pack.low + index, p: p / (pack.high - pack.low + 1)})),
            ], astraliteLimit);
        }
    }
    const expectedNewAstralites = [...states].reduce((sum, [used, row]) => sum + used * row.p, 0);
    for (const enemy of enemies) {
        const p = enemy.dropChance * equipmentPickup;
        for (let slot = 0; slot < enemy.weaponSlots; slot++) {
            advance([
                {size: 0, p: 1 - p},
                {size: enemy.level, p: p / 2},
                {size: enemy.level + 1, p: p / 2},
            ], available, enemy.weaponSalePrice);
        }
    }
    return {
        capacity, carriedAstralites, reservedForWeapons,
        expectedNewAstralites,
        expectedWeaponRevenue: [...states.values()].reduce((sum, row) => sum + row.value, 0),
        expectedUsedCargo: carriedAstralites + [...states].reduce(
            (sum, [used, row]) => sum + used * row.p, 0),
        probabilitySum: [...states.values()].reduce((sum, row) => sum + row.p, 0),
    };
}
module.exports = {cargoAllocation};
